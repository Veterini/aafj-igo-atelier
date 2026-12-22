using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AafjIgoAtelier.Donnees.Google;

namespace AafjIgoAtelier.Tests;

/// <summary>
/// Faux serveur Google Sheets en mémoire, qui reproduit le sous-ensemble de l'API REST v4 utilisé par l'application
/// (lecture de plages, ajout, écriture, effacement, ajout d'onglets, suppression de lignes).
/// </summary>
public class FauxGoogleSheets : HttpMessageHandler, IFournisseurJeton
{
    public Dictionary<string, List<List<string>>> Onglets { get; } = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _ids = new(StringComparer.OrdinalIgnoreCase);
    private int _prochainId = 100;

    /// <summary>Appelé juste avant un ajout de lignes : permet de simuler un autre utilisateur.</summary>
    public Action<string>? AvantAjout { get; set; }

    public int NombreRequetes { get; private set; }

    public ValueTask<string> ObtenirJetonAsync() => ValueTask.FromResult("jeton-test");

    public void AjouterOnglet(string nom, params string[][] lignes)
    {
        Onglets[nom] = lignes.Select(l => l.ToList()).ToList();
        _ids[nom] = _prochainId++;
    }

    public HttpClient Client() => new(this);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        NombreRequetes++;
        Assert.Equal("Bearer jeton-test", req.Headers.Authorization?.ToString());
        var url = req.RequestUri!;
        var chemin = Uri.UnescapeDataString(url.AbsolutePath);
        var corps = req.Content is null ? null : JsonNode.Parse(await req.Content.ReadAsStringAsync(ct));
        var qs = url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).Select(p => (Cle: p[0], Valeur: Uri.UnescapeDataString(p.Length > 1 ? p[1] : "")))
            .ToList();

        // /v4/spreadsheets/{id}[...]
        var reste = chemin[(chemin.IndexOf("/spreadsheets/", StringComparison.Ordinal) + "/spreadsheets/".Length)..];
        var slash = reste.IndexOf('/');
        var deuxPoints = reste.IndexOf(':');
        var suite = slash >= 0 ? reste[slash..] : deuxPoints >= 0 ? reste[deuxPoints..] : "";

        object? reponse = (req.Method.Method, suite) switch
        {
            ("GET", "") => new
            {
                sheets = Onglets.Keys.Select(k => new { properties = new { sheetId = _ids[k], title = k } }),
            },
            ("GET", "/values:batchGet") => new
            {
                valueRanges = qs.Where(q => q.Cle == "ranges").Select(q => Lire(q.Valeur)),
            },
            ("POST", "/values:batchUpdate") => EcrirePlusieurs(corps!),
            ("POST", ":batchUpdate") => MettreAJourStructure(corps!),
            ("POST", var s) when s.StartsWith("/values/") && s.EndsWith(":append") =>
                Ajouter(s["/values/".Length..^":append".Length], corps!),
            ("POST", var s) when s.StartsWith("/values/") && s.EndsWith(":clear") =>
                Effacer(s["/values/".Length..^":clear".Length]),
            ("PUT", var s) when s.StartsWith("/values/") => Ecrire(s["/values/".Length..], corps!["values"]!.AsArray()),
            _ => throw new InvalidOperationException($"Requête non simulée : {req.Method} {chemin}"),
        };

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(reponse), Encoding.UTF8, "application/json"),
        };
    }

    private static (string Onglet, string Cellule) Decouper(string plage)
    {
        var i = plage.IndexOf('!');
        return i < 0 ? (plage, "A1") : (plage[..i].Trim('\''), plage[(i + 1)..]);
    }

    private static (int Col, int Ligne) Cellule(string cellule)
    {
        var debut = cellule.Split(':')[0];
        var lettres = new string(debut.TakeWhile(char.IsLetter).ToArray());
        var chiffres = new string(debut.SkipWhile(char.IsLetter).ToArray());
        var col = lettres.Aggregate(0, (acc, c) => acc * 26 + (char.ToUpperInvariant(c) - 'A' + 1)) - 1;
        return (Math.Max(col, 0), int.TryParse(chiffres, out var l) ? l : 1);
    }

    private object Lire(string plage)
    {
        var (onglet, cellule) = Decouper(plage);
        if (!Onglets.TryGetValue(onglet, out var lignes)) throw new InvalidOperationException($"Onglet inconnu : {onglet}");
        IEnumerable<List<string>> q = lignes;
        if (cellule == "1:1") q = lignes.Take(1);
        // Comme Google : cellules vides de fin de ligne et lignes vides de fin omises.
        var valeurs = q.Select(l => l.Take(DerniereNonVide(l) + 1).ToList()).ToList();
        while (valeurs.Count > 0 && valeurs[^1].Count == 0) valeurs.RemoveAt(valeurs.Count - 1);
        return valeurs.Count == 0 ? new { range = plage } : new { range = plage, values = valeurs };
    }

    private static int DerniereNonVide(List<string> l)
    {
        for (var i = l.Count - 1; i >= 0; i--) if (!string.IsNullOrEmpty(l[i])) return i;
        return -1;
    }

    private object Ajouter(string plage, JsonNode corps)
    {
        var (onglet, _) = Decouper(plage);
        AvantAjout?.Invoke(onglet);
        var lignes = Onglets[onglet];
        while (lignes.Count > 0 && lignes[^1].All(string.IsNullOrEmpty)) lignes.RemoveAt(lignes.Count - 1);
        var premiere = lignes.Count + 1;
        foreach (var v in corps["values"]!.AsArray()) lignes.Add(Texte(v!.AsArray()));
        return new { updates = new { updatedRange = $"{onglet}!A{premiere}:Z{lignes.Count}" } };
    }

    private object Ecrire(string plage, JsonArray valeurs)
    {
        var (onglet, cellule) = Decouper(plage);
        var (col, ligne) = Cellule(cellule);
        var lignes = Onglets[onglet];
        for (var i = 0; i < valeurs.Count; i++)
        {
            while (lignes.Count < ligne + i) lignes.Add([]);
            var cible = lignes[ligne + i - 1];
            var source = Texte(valeurs[i]!.AsArray());
            for (var j = 0; j < source.Count; j++)
            {
                while (cible.Count <= col + j) cible.Add("");
                cible[col + j] = source[j];
            }
        }
        return new { };
    }

    private object EcrirePlusieurs(JsonNode corps)
    {
        foreach (var d in corps["data"]!.AsArray())
            Ecrire(d!["range"]!.GetValue<string>(), d["values"]!.AsArray());
        return new { };
    }

    private object Effacer(string plage)
    {
        var (onglet, _) = Decouper(plage);
        Onglets[onglet].Clear();
        return new { };
    }

    private object MettreAJourStructure(JsonNode corps)
    {
        foreach (var r in corps["requests"]!.AsArray())
        {
            if (r!["addSheet"] is { } add)
                AjouterOnglet(add["properties"]!["title"]!.GetValue<string>());
            else if (r["deleteDimension"] is { } del)
            {
                var range = del["range"]!;
                var onglet = _ids.First(kv => kv.Value == range["sheetId"]!.GetValue<int>()).Key;
                var debut = range["startIndex"]!.GetValue<int>();
                var fin = range["endIndex"]!.GetValue<int>();
                Onglets[onglet].RemoveRange(debut, fin - debut);
            }
        }
        return new { };
    }

    private static List<string> Texte(JsonArray ligne) =>
        ligne.Select(c => c is null ? "" : c.GetValueKind() == JsonValueKind.String ? c.GetValue<string>() : c.ToJsonString()).ToList();
}
