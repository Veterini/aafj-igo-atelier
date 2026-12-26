using static AafjIgoAtelier.Core.Langues.Textes;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace AafjIgoAtelier.Donnees.Google;

/// <summary>Fournit le jeton d'accès OAuth de l'utilisateur connecté.</summary>
public interface IFournisseurJeton
{
    /// <summary>Jeton valide, ou <see cref="SessionExpireeException"/> si l'utilisateur doit se reconnecter.</summary>
    ValueTask<string> ObtenirJetonAsync();
}

public class SessionExpireeException() : Exception(T("Votre session Google a expiré : reconnectez-vous."));

/// <summary>Erreur renvoyée par une API Google.</summary>
public class ErreurGoogleException(HttpStatusCode statut, string message) : Exception(message)
{
    public HttpStatusCode Statut { get; } = statut;
    public bool AccesRefuse => Statut is HttpStatusCode.Forbidden or HttpStatusCode.NotFound;
}

/// <summary>Base commune : authentification, sérialisation et messages d'erreur en français.</summary>
public abstract class ClientGoogleBase(HttpClient http, IFournisseurJeton jetons)
{
    // Les corps de requête sont construits avec JsonNode (pas de sérialisation par réflexion) :
    // c'est sûr avec l'élagage du code de Blazor WebAssembly.
    protected async Task<JsonNode?> EnvoyerAsync(HttpMethod methode, string url, JsonNode? corps = null)
    {
        using var req = new HttpRequestMessage(methode, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await jetons.ObtenirJetonAsync());
        if (corps is not null)
            req.Content = new StringContent(corps.ToJsonString(), Encoding.UTF8, "application/json");

        using var rep = await http.SendAsync(req);
        var texte = await rep.Content.ReadAsStringAsync();
        if (!rep.IsSuccessStatusCode)
        {
            if (rep.StatusCode == HttpStatusCode.Unauthorized) throw new SessionExpireeException();
            throw new ErreurGoogleException(rep.StatusCode, Traduire(rep.StatusCode, texte));
        }
        return string.IsNullOrWhiteSpace(texte) ? null : JsonNode.Parse(texte);
    }

    private static string Traduire(HttpStatusCode statut, string texte)
    {
        string? detail = null;
        try { detail = JsonNode.Parse(texte)?["error"]?["message"]?.GetValue<string>(); } catch { /* corps non JSON */ }
        return statut switch
        {
            HttpStatusCode.Forbidden => T("Accès refusé par Google : votre compte n'a pas les droits nécessaires sur la feuille de l'atelier.")
                                        + (detail is null ? "" : $" ({detail})"),
            HttpStatusCode.NotFound => T("Feuille introuvable, ou pas encore autorisée pour cette application."),
            HttpStatusCode.TooManyRequests => T("Trop de requêtes envoyées à Google : réessayez dans une minute."),
            _ => T("Erreur Google ({0}) : {1}", (int)statut, detail ?? texte),
        };
    }

    protected static string E(string s) => Uri.EscapeDataString(s);

    protected static JsonObject Obj(params (string Cle, JsonNode? Valeur)[] champs)
    {
        var o = new JsonObject();
        foreach (var (k, v) in champs) o[k] = v;
        return o;
    }

    protected static JsonArray Tableau(IEnumerable<JsonNode?> elements) => new(elements.ToArray());
}

/// <summary>Accès minimal à l'API Google Sheets v4 (REST).</summary>
public class ClientSheets(HttpClient http, IFournisseurJeton jetons) : ClientGoogleBase(http, jetons)
{
    public const string Base = "https://sheets.googleapis.com/v4/spreadsheets/";

    public record Onglet(int SheetId, string Titre);

    public async Task<List<Onglet>> OngletsAsync(string id)
    {
        var n = await EnvoyerAsync(HttpMethod.Get, $"{Base}{id}?fields=sheets.properties(sheetId,title)");
        return (n?["sheets"]?.AsArray() ?? [])
            .Select(s => new Onglet(s!["properties"]!["sheetId"]!.GetValue<int>(), s["properties"]!["title"]!.GetValue<string>()))
            .ToList();
    }

    /// <summary>Lit plusieurs plages en une requête. Les cellules sont renvoyées sous forme de texte.</summary>
    public async Task<List<List<List<string>>>> LirePlagesAsync(string id, IEnumerable<string> plages)
    {
        var qs = string.Join("&", plages.Select(p => "ranges=" + E(p)));
        var n = await EnvoyerAsync(HttpMethod.Get, $"{Base}{id}/values:batchGet?{qs}&majorDimension=ROWS&valueRenderOption=FORMATTED_VALUE");
        return (n?["valueRanges"]?.AsArray() ?? [])
            .Select(vr => (vr?["values"]?.AsArray() ?? [])
                .Select(ligne => (ligne?.AsArray() ?? []).Select(c => c?.ToString() ?? "").ToList())
                .ToList())
            .ToList();
    }

    /// <summary>Ajoute des lignes à la fin d'un onglet ; renvoie le numéro (1-based) de la première ligne écrite.</summary>
    public async Task<int> AjouterLignesAsync(string id, string onglet, IEnumerable<IEnumerable<object?>> lignes)
    {
        var n = await EnvoyerAsync(HttpMethod.Post,
            $"{Base}{id}/values/{E(onglet + "!A1")}:append?valueInputOption=RAW&insertDataOption=INSERT_ROWS",
            Obj(("values", Valeurs(lignes))));
        var plage = n?["updates"]?["updatedRange"]?.GetValue<string>() ?? "";
        return PremiereLigne(plage);
    }

    /// <summary>Écrit des valeurs à partir d'une cellule (ex. « Eleves!C5 »).</summary>
    public Task EcrireAsync(string id, string plage, IEnumerable<IEnumerable<object?>> lignes) =>
        EnvoyerAsync(HttpMethod.Put, $"{Base}{id}/values/{E(plage)}?valueInputOption=RAW",
            Obj(("values", Valeurs(lignes))));

    /// <summary>Écrit plusieurs plages en une requête.</summary>
    public Task EcrirePlusieursAsync(string id, IEnumerable<(string Plage, IEnumerable<IEnumerable<object?>> Lignes)> donnees) =>
        EnvoyerAsync(HttpMethod.Post, $"{Base}{id}/values:batchUpdate", Obj(
            ("valueInputOption", "RAW"),
            ("data", Tableau(donnees.Select(d => (JsonNode?)Obj(("range", d.Plage), ("values", Valeurs(d.Lignes))))))));

    public Task EffacerAsync(string id, string plage) =>
        EnvoyerAsync(HttpMethod.Post, $"{Base}{id}/values/{E(plage)}:clear", new JsonObject());

    public Task AjouterOngletsAsync(string id, IEnumerable<string> titres) =>
        EnvoyerAsync(HttpMethod.Post, $"{Base}{id}:batchUpdate", Obj(
            ("requests", Tableau(titres.Select(t => (JsonNode?)Obj(("addSheet", Obj(("properties", Obj(("title", t))))))))))); 

    /// <summary>Supprime des lignes (numéros 1-based), éventuellement dans plusieurs onglets, en une requête.</summary>
    public Task SupprimerLignesAsync(string id, IEnumerable<(int SheetId, int Ligne)> lignes)
    {
        // Ordre décroissant : supprimer une ligne ne décale pas les suivantes à traiter.
        var requetes = lignes.Distinct().OrderBy(l => l.SheetId).ThenByDescending(l => l.Ligne).Select(l =>
        {
            var plage = Obj(("sheetId", l.SheetId), ("dimension", "ROWS"), ("startIndex", l.Ligne - 1), ("endIndex", l.Ligne));
            return (JsonNode?)Obj(("deleteDimension", Obj(("range", plage))));
        });
        return EnvoyerAsync(HttpMethod.Post, $"{Base}{id}:batchUpdate", Obj(("requests", Tableau(requetes))));
    }

    private static JsonArray Valeurs(IEnumerable<IEnumerable<object?>> lignes) =>
        Tableau(lignes.Select(l => (JsonNode?)Tableau(l.Select(v => Cellule(v) switch
        {
            int i => (JsonNode?)JsonValue.Create(i),
            var x => JsonValue.Create(x?.ToString() ?? ""),
        }))));

    private static object? Cellule(object? v) => v switch
    {
        null => "",
        bool b => b ? "oui" : "non",
        DateOnly d => d.ToString("yyyy-MM-dd"),
        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm"),
        int i => i,                                  // nombre dans la feuille
        double d => (int)Math.Round(d),              // ELO arrondis (onglet Classement)
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => v.ToString(),
    };

    /// <summary>« Eleves!A15:I15 » → 15.</summary>
    public static int PremiereLigne(string plage)
    {
        var cellule = plage.Split('!').Last().Split(':')[0];
        var chiffres = new string(cellule.SkipWhile(char.IsLetter).TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(chiffres, out var r) ? r : 0;
    }

    /// <summary>0 → A, 25 → Z, 26 → AA.</summary>
    public static string Colonne(int index)
    {
        var s = "";
        for (index++; index > 0; index = (index - 1) / 26)
            s = (char)('A' + (index - 1) % 26) + s;
        return s;
    }
}

/// <summary>Accès à l'API Google Drive v3 : droits sur la feuille et partage.</summary>
public class ClientDrive(HttpClient http, IFournisseurJeton jetons) : ClientGoogleBase(http, jetons)
{
    public const string Base = "https://www.googleapis.com/drive/v3/files/";

    public record InfosFichier(string Nom, bool PeutModifier, bool PeutPartager, IReadOnlyList<string> Proprietaires);

    public record Autorisation(string Id, string? Email, string? Nom, string Role, string Type);

    public async Task<InfosFichier> InfosAsync(string fichierId)
    {
        var n = await EnvoyerAsync(HttpMethod.Get,
            $"{Base}{fichierId}?fields=name,capabilities(canEdit,canShare),owners(emailAddress)&supportsAllDrives=true");
        return new InfosFichier(
            n?["name"]?.GetValue<string>() ?? "",
            n?["capabilities"]?["canEdit"]?.GetValue<bool>() ?? false,
            n?["capabilities"]?["canShare"]?.GetValue<bool>() ?? false,
            (n?["owners"]?.AsArray() ?? []).Select(o => o?["emailAddress"]?.GetValue<string>() ?? "").Where(e => e != "").ToList());
    }

    public async Task<List<Autorisation>> AutorisationsAsync(string fichierId)
    {
        var n = await EnvoyerAsync(HttpMethod.Get,
            $"{Base}{fichierId}/permissions?fields=permissions(id,emailAddress,displayName,role,type)&supportsAllDrives=true");
        return (n?["permissions"]?.AsArray() ?? [])
            .Select(p => new Autorisation(
                p!["id"]!.GetValue<string>(),
                p["emailAddress"]?.GetValue<string>(),
                p["displayName"]?.GetValue<string>(),
                p["role"]?.GetValue<string>() ?? "",
                p["type"]?.GetValue<string>() ?? ""))
            .ToList();
    }

    /// <summary>Partage la feuille avec un compte Google (rôle « writer » ou « reader »).</summary>
    public Task PartagerAsync(string fichierId, string email, string role, string? message) =>
        EnvoyerAsync(HttpMethod.Post,
            $"{Base}{fichierId}/permissions?sendNotificationEmail=true&supportsAllDrives=true"
            + (string.IsNullOrWhiteSpace(message) ? "" : "&emailMessage=" + E(message)),
            Obj(("type", "user"), ("role", role), ("emailAddress", email)));

    public Task ChangerRoleAsync(string fichierId, string autorisationId, string role) =>
        EnvoyerAsync(HttpMethod.Patch, $"{Base}{fichierId}/permissions/{autorisationId}?supportsAllDrives=true", Obj(("role", role)));

    public Task RetirerAsync(string fichierId, string autorisationId) =>
        EnvoyerAsync(HttpMethod.Delete, $"{Base}{fichierId}/permissions/{autorisationId}?supportsAllDrives=true");
}
