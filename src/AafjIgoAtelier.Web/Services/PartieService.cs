using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Core.Rating;
using AafjIgoAtelier.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AafjIgoAtelier.Web.Services;

public record NouvellePartie(
    int NoirId,
    int BlancId,
    ResultatPartie Resultat,
    int TailleGoban,
    int Handicap,
    DateTime Date,
    int? SeanceId,
    string? Commentaire);

public class PartieService(IDbContextFactory<AtelierDbContext> factory, EloCalculateur calculateur)
{
    private static readonly SemaphoreSlim Verrou = new(1, 1);

    public EloCalculateur Calculateur => calculateur;

    public async Task<List<Partie>> DernieresAsync(int nombre = 50)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Parties.AsNoTracking()
            .Include(p => p.Noir).Include(p => p.Blanc).Include(p => p.Seance)
            .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id)
            .Take(nombre).ToListAsync();
    }

    /// <summary>Aperçu de la variation d'ELO avant validation.</summary>
    public ResultatElo Simuler(Eleve noir, Eleve blanc, ResultatPartie resultat, int handicap, int taille) =>
        calculateur.Calculer(noir.Elo, noir.NombreParties, blanc.Elo, blanc.NombreParties, resultat, handicap, taille);

    /// <summary>Enregistre une partie et met à jour l'ELO des deux élèves.</summary>
    public async Task<Partie> EnregistrerAsync(NouvellePartie n, string? enregistrePar)
    {
        if (n.NoirId == n.BlancId) throw new InvalidOperationException("Choisissez deux élèves différents.");
        if (n.TailleGoban is not (9 or 13 or 19)) throw new InvalidOperationException("Taille de goban invalide.");
        if (n.Handicap is < 0 or > 9) throw new InvalidOperationException("Le handicap doit être compris entre 0 et 9.");

        await Verrou.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await using var tx = await db.Database.BeginTransactionAsync();

            var noir = await db.Eleves.FirstAsync(e => e.Id == n.NoirId);
            var blanc = await db.Eleves.FirstAsync(e => e.Id == n.BlancId);

            var partie = new Partie
            {
                NoirId = noir.Id,
                BlancId = blanc.Id,
                Resultat = n.Resultat,
                TailleGoban = n.TailleGoban,
                Handicap = n.Handicap,
                Date = n.Date,
                SeanceId = n.SeanceId,
                Commentaire = string.IsNullOrWhiteSpace(n.Commentaire) ? null : n.Commentaire.Trim(),
                EnregistrePar = enregistrePar,
            };

            // Une partie antidatée (avant la dernière partie d'un des joueurs) impose de rejouer l'historique.
            var derniere = await db.Parties
                .Where(p => p.NoirId == noir.Id || p.BlancId == noir.Id || p.NoirId == blanc.Id || p.BlancId == blanc.Id)
                .MaxAsync(p => (DateTime?)p.Date);

            db.Parties.Add(partie);
            if (derniere is { } d && n.Date < d)
            {
                await db.SaveChangesAsync();
                await RejouerDansAsync(db);
            }
            else
            {
                calculateur.Appliquer(partie, noir, blanc);
            }

            // Les deux joueurs sont forcément présents à la séance.
            if (n.SeanceId is { } sid)
            {
                foreach (var id in new[] { noir.Id, blanc.Id })
                    if (await db.Presences.FindAsync(sid, id) is null)
                        db.Presences.Add(new Presence { SeanceId = sid, EleveId = id });
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return partie;
        }
        finally
        {
            Verrou.Release();
        }
    }

    /// <summary>Supprime une partie (erreur de saisie) puis recalcule tous les ELO.</summary>
    public async Task SupprimerAsync(int partieId)
    {
        await Verrou.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var p = await db.Parties.FindAsync(partieId);
            if (p is null) return;
            db.Parties.Remove(p);
            await db.SaveChangesAsync();
            await RejouerDansAsync(db);
            await db.SaveChangesAsync();
        }
        finally
        {
            Verrou.Release();
        }
    }

    /// <summary>Recalcule intégralement les ELO à partir de l'historique des parties.</summary>
    public async Task RecalculerToutAsync()
    {
        await Verrou.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await RejouerDansAsync(db);
            await db.SaveChangesAsync();
        }
        finally
        {
            Verrou.Release();
        }
    }

    private async Task RejouerDansAsync(AtelierDbContext db)
    {
        var eleves = await db.Eleves.ToListAsync();
        var parties = await db.Parties.ToListAsync();
        calculateur.Rejouer(eleves, parties);
    }
}
