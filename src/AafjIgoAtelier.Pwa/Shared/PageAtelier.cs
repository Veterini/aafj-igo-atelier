using static AafjIgoAtelier.Core.Langues.Textes;
using AafjIgoAtelier.Donnees;
using AafjIgoAtelier.Donnees.Google;
using AafjIgoAtelier.Pwa.Services;
using Microsoft.AspNetCore.Components;

namespace AafjIgoAtelier.Pwa.Shared;

/// <summary>
/// Base des pages : accès aux données en mémoire, rechargement automatique quand elles changent,
/// et exécution des écritures avec message de succès / d'erreur en français.
/// </summary>
public abstract class PageAtelier : ComponentBase, IDisposable
{
    [Inject] protected ClasseurAtelier Atelier { get; set; } = default!;
    [Inject] protected AccesAtelier Acces { get; set; } = default!;
    [Inject] protected SessionGoogle Session { get; set; } = default!;
    [Inject] protected NavigationManager Nav { get; set; } = default!;

    protected string? Message { get; set; }
    protected bool Erreur { get; set; }
    protected bool EnCours { get; set; }

    protected override async Task OnInitializedAsync()
    {
        Atelier.Change += SurChangement;
        Rafraichir();
        // Données de plus de 45 s : on relit la feuille (modifications faites par d'autres responsables).
        await Executer(() => Atelier.AssurerFraisAsync());
    }

    /// <summary>Recalcule ce que la page affiche à partir des données en mémoire.</summary>
    protected virtual void Rafraichir() { }

    private void SurChangement()
    {
        Rafraichir();
        _ = InvokeAsync(StateHasChanged);
    }

    protected void Succes(string m) { Message = m; Erreur = false; }
    protected void Echec(string m) { Message = m; Erreur = true; }

    protected async Task<bool> Executer(Func<Task> action, string? succes = null)
    {
        EnCours = true;
        try
        {
            await action();
            if (succes is not null) Succes(succes);
            return true;
        }
        catch (SessionExpireeException ex) { Echec(ex.Message); }
        catch (ErreurGoogleException ex) { Echec(ex.Message); }
        catch (InvalidOperationException ex) { Echec(ex.Message); }
        catch (HttpRequestException) { Echec(T("Impossible de joindre Google : vérifiez la connexion internet.")); }
        catch (Exception ex) { Echec(T("Erreur inattendue : {0}", ex.Message)); }
        finally { EnCours = false; }
        return false;
    }

    public virtual void Dispose()
    {
        Atelier.Change -= SurChangement;
        GC.SuppressFinalize(this);
    }
}
