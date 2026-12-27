using static AafjIgoAtelier.Core.Langues.Textes;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using AafjIgoAtelier.Donnees.Google;
using Microsoft.JSInterop;

namespace AafjIgoAtelier.Pwa.Services;

/// <summary>Paramètres lus dans wwwroot/appsettings.json.</summary>
public class ConfigAtelier
{
    public string ClientId { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string NumeroProjet { get; set; } = "";
    public string SpreadsheetId { get; set; } = "";

    /// <summary>
    /// « drive.file » (recommandé, portée non sensible : chaque responsable sélectionne une fois la feuille)
    /// ou « spreadsheets » (accès direct, mais portée « sensible » soumise à la validation de Google).
    /// </summary>
    public string ModeAcces { get; set; } = "drive.file";

    public string[] Administrateurs { get; set; } = [];

    public bool ModeDriveFile => !ModeAcces.Equals("spreadsheets", StringComparison.OrdinalIgnoreCase);

    public string Portees => "openid email profile " + (ModeDriveFile
        ? "https://www.googleapis.com/auth/drive.file"
        : "https://www.googleapis.com/auth/spreadsheets https://www.googleapis.com/auth/drive.metadata.readonly");

    public bool EstConfiguree => !ClientId.StartsWith("A-RENSEIGNER") && ClientId.Length > 10;

    public string LienFeuille => $"https://docs.google.com/spreadsheets/d/{SpreadsheetId}/edit";
}

/// <summary>
/// Connexion Google de l'utilisateur dans le navigateur : jeton OAuth (valable une heure), e-mail et nom.
/// Le jeton est gardé en sessionStorage pour survivre à un rechargement de page.
/// </summary>
public class SessionGoogle(IJSRuntime js, ConfigAtelier config, HttpClient http) : IFournisseurJeton
{
    private const string CleSession = "igo.session";
    private const string CleDernierEmail = "igo.email";
    private const string CleResultat = "igo.oauth.resultat";

    private string? _jeton;
    private DateTime _expireLe;
    private bool _initialise;

    public string? Email { get; private set; }
    public string? Nom { get; private set; }
    public string? Prenom { get; private set; }
    public bool Connecte => _jeton is not null;
    public bool Expiree => _jeton is not null && DateTime.UtcNow >= _expireLe;

    public event Action? Change;

    /// <summary>Message à afficher si le retour de Google signale une erreur (annulation, état invalide…).</summary>
    public string? ErreurConnexion { get; private set; }

    /// <summary>
    /// Au démarrage : récupère le jeton renvoyé par Google après une redirection
    /// (mis de côté par le script de index.html), sinon la session de l'onglet en cours.
    /// </summary>
    public async Task InitialiserAsync()
    {
        if (_initialise || !config.EstConfiguree) return;
        _initialise = true;

        var retour = await js.InvokeAsync<string?>("igoGoogle.lire", CleResultat, false);
        if (retour is not null)
        {
            await js.InvokeVoidAsync("igoGoogle.stocker", CleResultat, null, false);
            try
            {
                var r = JsonNode.Parse(retour)!;
                if (r["erreur"]?.GetValue<string>() is { } erreur)
                    ErreurConnexion = erreur switch
                    {
                        "etat" => T("Réponse de connexion Google invalide ou expirée : réessayez."),
                        "access_denied" => T("Connexion annulée."),
                        _ => T("Erreur de connexion Google : {0}", erreur),
                    };
                else if (r["jeton"]?.GetValue<string>() is { Length: > 0 } jeton)
                {
                    await OuvrirSessionAsync(jeton, r["expireDans"]?.GetValue<double>() ?? 3600);
                    return;
                }
            }
            catch (Exception) { ErreurConnexion = T("Réponse de connexion Google illisible : réessayez."); }
        }

        var brut = await js.InvokeAsync<string?>("igoGoogle.lire", CleSession, false);
        if (brut is null) return;
        try
        {
            // Lecture « à la main » (JsonNode) : sûre avec l'élagage du code WebAssembly.
            var etat = JsonNode.Parse(brut);
            var expire = DateTime.Parse(etat!["expireLe"]!.GetValue<string>(), null, System.Globalization.DateTimeStyles.RoundtripKind);
            if (expire > DateTime.UtcNow.AddMinutes(2))
            {
                _jeton = etat["jeton"]!.GetValue<string>();
                _expireLe = expire;
                Email = etat["email"]?.GetValue<string>();
                Nom = etat["nom"]?.GetValue<string>();
                Prenom = etat["prenom"]?.GetValue<string>();
            }
        }
        catch (Exception) { /* état corrompu : on l'ignore */ }
    }

    /// <summary>
    /// Quitte l'application pour les écrans de connexion Google (redirection pleine page).
    /// Google revient ensuite sur la même page de l'application, avec le jeton.
    /// </summary>
    public async Task ConnecterAsync(bool forcerChoixCompte = false)
    {
        ErreurConnexion = null;
        var indice = Email ?? await js.InvokeAsync<string?>("igoGoogle.lire", CleDernierEmail, true);
        await js.InvokeVoidAsync("igoGoogle.redirigerVersGoogle", config.ClientId, config.Portees,
            forcerChoixCompte ? null : indice, forcerChoixCompte ? "select_account" : null);
    }

    private async Task OuvrirSessionAsync(string jeton, double expireDans)
    {
        _jeton = jeton;
        _expireLe = DateTime.UtcNow.AddSeconds(Math.Max(60, expireDans - 120));

        using var req = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v3/userinfo");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _jeton);
        using var rep = await http.SendAsync(req);
        if (rep.IsSuccessStatusCode)
        {
            var infos = JsonNode.Parse(await rep.Content.ReadAsStringAsync());
            Email = infos?["email"]?.GetValue<string>().Trim().ToLowerInvariant();
            Nom = infos?["name"]?.GetValue<string>();
            Prenom = infos?["given_name"]?.GetValue<string>();
        }

        await js.InvokeVoidAsync("igoGoogle.stocker", CleSession,
            new JsonObject
            {
                ["jeton"] = _jeton,
                ["expireLe"] = _expireLe.ToString("O"),
                ["email"] = Email,
                ["nom"] = Nom,
                ["prenom"] = Prenom,
            }.ToJsonString(), false);
        if (Email is not null) await js.InvokeVoidAsync("igoGoogle.stocker", CleDernierEmail, Email, true);
        Change?.Invoke();
    }

    public async Task DeconnecterAsync()
    {
        if (_jeton is not null) await js.InvokeVoidAsync("igoGoogle.revoquer", _jeton);
        _jeton = null;
        Email = Nom = Prenom = null;
        await js.InvokeVoidAsync("igoGoogle.stocker", CleSession, null, false);
        Change?.Invoke();
    }

    public ValueTask<string> ObtenirJetonAsync()
    {
        if (_jeton is null || Expiree)
        {
            Change?.Invoke(); // la mise en page affiche alors le bandeau « Reconnecter »
            throw new SessionExpireeException();
        }
        return ValueTask.FromResult(_jeton);
    }

    /// <summary>Jeton brut pour le sélecteur Google (sans contrôle d'expiration).</summary>
    public string? JetonActuel => _jeton;

    public string NomAffiche => Prenom ?? Nom ?? Email ?? "?";
}
