using static AafjIgoAtelier.Core.Langues.Textes;
using System.Net;
using AafjIgoAtelier.Donnees;
using AafjIgoAtelier.Donnees.Google;
using Microsoft.JSInterop;

namespace AafjIgoAtelier.Pwa.Services;

public enum EtatAcces
{
    /// <summary>Pas encore vérifié.</summary>
    Inconnu,

    /// <summary>Vérification en cours.</summary>
    Verification,

    /// <summary>Mode drive.file : l'utilisateur doit sélectionner la feuille une première fois.</summary>
    AAutoriser,

    /// <summary>Le compte n'a pas accès à la feuille (non partagée avec lui).</summary>
    Refuse,

    /// <summary>Feuille lue, application utilisable.</summary>
    Pret,

    /// <summary>Erreur technique (réseau, quota…).</summary>
    Erreur,
}

/// <summary>
/// Droits de l'utilisateur connecté, déterminés par le partage Google Drive de la feuille :
/// propriétaire ou administrateur configuré → administrateur ; « Éditeur » → responsable ; « Lecteur » → consultation.
/// </summary>
public class AccesAtelier(SessionGoogle session, ConfigAtelier config, ClientDrive drive, ClasseurAtelier classeur, IJSRuntime js)
{
    public EtatAcces Etat { get; private set; } = EtatAcces.Inconnu;
    public string? Erreur { get; private set; }
    public ClientDrive.InfosFichier? Fichier { get; private set; }

    public bool PeutModifier => Fichier?.PeutModifier == true;
    public bool PeutPartager => Fichier?.PeutPartager == true;

    public bool EstAdministrateur =>
        session.Email is { } e
        && (config.Administrateurs.Any(a => string.Equals(a.Trim(), e, StringComparison.OrdinalIgnoreCase))
            || Fichier?.Proprietaires.Any(p => string.Equals(p, e, StringComparison.OrdinalIgnoreCase)) == true);

    public string Role => EstAdministrateur ? T("Administrateur") : PeutModifier ? T("Responsable") : T("Consultation");

    public event Action? Change;

    public async Task VerifierAsync(bool apresSelection = false)
    {
        Etat = EtatAcces.Verification;
        Erreur = null;
        Change?.Invoke();
        try
        {
            Fichier = await drive.InfosAsync(config.SpreadsheetId);
            await classeur.ChargerAsync();
            Etat = EtatAcces.Pret;
        }
        catch (ErreurGoogleException ex) when (ex.Statut is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
        {
            Fichier = null;
            Etat = config.ModeDriveFile && !apresSelection ? EtatAcces.AAutoriser : EtatAcces.Refuse;
        }
        catch (SessionExpireeException)
        {
            Etat = EtatAcces.Inconnu;
        }
        catch (Exception ex)
        {
            Etat = EtatAcces.Erreur;
            Erreur = ex.Message;
        }
        Change?.Invoke();
    }

    /// <summary>Ouvre le sélecteur Google Drive pour autoriser l'accès à la feuille (mode drive.file).</summary>
    public async Task SelectionnerFeuilleAsync()
    {
        Erreur = null;
        string? choisie;
        try
        {
            choisie = await js.InvokeAsync<string?>("igoGoogle.choisirFeuille",
                session.JetonActuel, config.ApiKey, config.NumeroProjet, config.SpreadsheetId);
        }
        catch (JSException)
        {
            Erreur = T("Le sélecteur Google n'a pas pu s'ouvrir (connexion internet ?).");
            Change?.Invoke();
            return;
        }

        if (choisie is null) return; // annulé
        if (choisie != config.SpreadsheetId)
        {
            Erreur = T("Ce n'est pas la feuille de l'atelier : sélectionnez la feuille partagée par l'association.");
            Change?.Invoke();
            return;
        }
        await VerifierAsync(apresSelection: true);
    }

    public void Reinitialiser()
    {
        Etat = EtatAcces.Inconnu;
        Fichier = null;
        Erreur = null;
        Change?.Invoke();
    }
}
