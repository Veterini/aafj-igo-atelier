using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Core.Rating;
using AafjIgoAtelier.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AafjIgoAtelier.Web.Services;

public record RechercheEleves(
    string? Texte = null,
    Niveau? Niveau = null,
    int? NumeroClasse = null,
    bool InclureInactifs = false);

public record DossierEleve(
    Eleve Eleve,
    int NombrePresences,
    int NombreSeances,
    int Victoires,
    int Defaites,
    int Nulles,
    int RangClassement,
    IReadOnlyList<Partie> DernieresParties,
    IReadOnlyList<Seance> DernieresPresences);

public class EleveService(IDbContextFactory<AtelierDbContext> factory)
{
    /// <summary>Année scolaire courante (année de la rentrée de septembre).</summary>
    public static int AnneeScolaire(DateTime date) => date.Month >= 9 ? date.Year : date.Year - 1;

    public async Task<List<Eleve>> RechercherAsync(RechercheEleves r)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.Eleves.AsNoTracking().AsQueryable();

        if (!r.InclureInactifs) q = q.Where(e => e.Actif);
        if (r.Niveau is { } n) q = q.Where(e => e.Niveau == n);
        if (r.NumeroClasse is { } c) q = q.Where(e => e.NumeroClasse == c);

        if (!string.IsNullOrWhiteSpace(r.Texte))
        {
            var t = r.Texte.Trim();
            if (Eleve.TryParseIdentifiant(t, out var annee, out var rang))
            {
                q = q.Where(e => e.AnneeInscription == annee && e.RangInscription == rang);
            }
            else
            {
                var motif = $"%{t.ToLower()}%";
                q = q.Where(e => EF.Functions.Like(e.Nom.ToLower(), motif)
                                 || EF.Functions.Like(e.Prenom.ToLower(), motif)
                                 || EF.Functions.Like((e.Prenom + " " + e.Nom).ToLower(), motif)
                                 || EF.Functions.Like((e.Nom + " " + e.Prenom).ToLower(), motif));
            }
        }

        return await q.OrderBy(e => e.Nom).ThenBy(e => e.Prenom).ToListAsync();
    }

    /// <summary>Classement : élèves actifs triés par ELO décroissant.</summary>
    public async Task<List<Eleve>> ClassementAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var eleves = await db.Eleves.AsNoTracking().Where(e => e.Actif).ToListAsync();
        return eleves.OrderByDescending(e => e.Elo).ThenBy(e => e.Nom).ToList();
    }

    public async Task<Eleve?> ObtenirAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Eleves.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id);
    }

    public async Task<DossierEleve?> FicheAsync(string identifiant)
    {
        if (!Eleve.TryParseIdentifiant(identifiant, out var annee, out var rang)) return null;
        await using var db = await factory.CreateDbContextAsync();
        var eleve = await db.Eleves.AsNoTracking()
            .FirstOrDefaultAsync(e => e.AnneeInscription == annee && e.RangInscription == rang);
        if (eleve is null) return null;

        var parties = await db.Parties.AsNoTracking()
            .Include(p => p.Noir).Include(p => p.Blanc)
            .Where(p => p.NoirId == eleve.Id || p.BlancId == eleve.Id)
            .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id)
            .ToListAsync();

        int v = 0, d = 0, n = 0;
        foreach (var p in parties)
        {
            var score = p.NoirId == eleve.Id ? p.ScoreNoir : 1 - p.ScoreNoir;
            if (score > 0.75) v++; else if (score < 0.25) d++; else n++;
        }

        var presences = await db.Presences.AsNoTracking()
            .Where(p => p.EleveId == eleve.Id)
            .Select(p => p.Seance!)
            .OrderByDescending(s => s.Date)
            .ToListAsync();

        var debut = new DateOnly(eleve.AnneeInscription, 9, 1);
        var nbSeances = await db.Seances.CountAsync(s => s.Date >= debut);

        var plusForts = eleve.Actif
            ? await db.Eleves.CountAsync(e => e.Actif && e.Elo > eleve.Elo)
            : -1;

        return new DossierEleve(eleve, presences.Count, nbSeances, v, d, n, plusForts + 1,
            parties.Take(30).ToList(), presences.Take(30).ToList());
    }

    public async Task<int> ProchainRangAsync(int annee)
    {
        await using var db = await factory.CreateDbContextAsync();
        var max = await db.Eleves.Where(e => e.AnneeInscription == annee)
            .MaxAsync(e => (int?)e.RangInscription);
        return (max ?? 0) + 1;
    }

    /// <summary>Inscrit un nouvel élève ; l'identifiant {année}-{rang} est attribué automatiquement.</summary>
    public async Task<Eleve> CreerAsync(string nom, string prenom, Niveau niveau, int numeroClasse,
        Grade gradeInitial, int? anneeInscription = null, string? notes = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var annee = anneeInscription ?? AnneeScolaire(DateTime.Now);

        // Quelques tentatives en cas d'inscriptions simultanées (index unique année+rang).
        for (var essai = 0; ; essai++)
        {
            var max = await db.Eleves.Where(e => e.AnneeInscription == annee)
                .MaxAsync(e => (int?)e.RangInscription);
            var eleve = new Eleve
            {
                Nom = nom.Trim(),
                Prenom = prenom.Trim(),
                Niveau = niveau,
                NumeroClasse = numeroClasse,
                AnneeInscription = annee,
                RangInscription = (max ?? 0) + 1,
                EloInitial = gradeInitial.EloInitial,
                Elo = gradeInitial.EloInitial,
                Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            };
            db.Eleves.Add(eleve);
            try
            {
                await db.SaveChangesAsync();
                return eleve;
            }
            catch (DbUpdateException) when (essai < 3)
            {
                db.Entry(eleve).State = EntityState.Detached;
            }
        }
    }

    public async Task ModifierAsync(int id, string nom, string prenom, Niveau niveau, int numeroClasse,
        bool actif, string? notes)
    {
        await using var db = await factory.CreateDbContextAsync();
        var e = await db.Eleves.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new InvalidOperationException("Élève introuvable.");
        e.Nom = nom.Trim();
        e.Prenom = prenom.Trim();
        e.Niveau = niveau;
        e.NumeroClasse = numeroClasse;
        e.Actif = actif;
        e.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Corrige le grade de départ d'un élève (ex. erreur à l'inscription) puis rejoue tout l'historique.
    /// </summary>
    public async Task CorrigerGradeInitialAsync(int id, Grade grade, EloCalculateur calculateur)
    {
        await using var db = await factory.CreateDbContextAsync();
        var e = await db.Eleves.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new InvalidOperationException("Élève introuvable.");
        e.EloInitial = grade.EloInitial;
        var eleves = await db.Eleves.ToListAsync();
        var parties = await db.Parties.ToListAsync();
        calculateur.Rejouer(eleves, parties);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Passage à l'année scolaire suivante : chaque élève actif monte d'un niveau ;
    /// les élèves de Terminale sont désactivés (l'historique est conservé).
    /// </summary>
    public async Task<(int Promus, int Sortants)> PasserAnneeSuivanteAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var actifs = await db.Eleves.Where(e => e.Actif).ToListAsync();
        int promus = 0, sortants = 0;
        foreach (var e in actifs)
        {
            if (e.Niveau.Suivant() is { } suivant) { e.Niveau = suivant; promus++; }
            else { e.Actif = false; sortants++; }
        }
        await db.SaveChangesAsync();
        return (promus, sortants);
    }
}
