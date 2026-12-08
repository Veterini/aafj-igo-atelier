using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AafjIgoAtelier.Web.Services;

public record RechercheSeances(DateOnly? Du = null, DateOnly? Au = null, string? Texte = null);

public record ResumeSeance(int Id, DateOnly Date, string? Theme, string? Lieu, int NombrePresents, int NombreParties);

public record StatPresence(Eleve Eleve, int Presences, int Seances)
{
    public double Taux => Seances == 0 ? 0 : (double)Presences / Seances;
}

public class SeanceService(IDbContextFactory<AtelierDbContext> factory)
{
    public async Task<List<ResumeSeance>> RechercherAsync(RechercheSeances r)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.Seances.AsNoTracking().AsQueryable();
        if (r.Du is { } du) q = q.Where(s => s.Date >= du);
        if (r.Au is { } au) q = q.Where(s => s.Date <= au);
        if (!string.IsNullOrWhiteSpace(r.Texte))
        {
            var motif = $"%{r.Texte.Trim().ToLower()}%";
            q = q.Where(s => EF.Functions.Like((s.Theme ?? "").ToLower(), motif)
                             || EF.Functions.Like((s.Lieu ?? "").ToLower(), motif)
                             || EF.Functions.Like((s.Notes ?? "").ToLower(), motif));
        }

        return await q.OrderByDescending(s => s.Date).ThenByDescending(s => s.Id)
            .Select(s => new ResumeSeance(s.Id, s.Date, s.Theme, s.Lieu, s.Presences.Count, s.Parties.Count))
            .ToListAsync();
    }

    public async Task<Seance?> ObtenirAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Seances.AsNoTracking()
            .Include(s => s.Presences).ThenInclude(p => p.Eleve)
            .Include(s => s.Parties).ThenInclude(p => p.Noir)
            .Include(s => s.Parties).ThenInclude(p => p.Blanc)
            .AsSplitQuery()
            .FirstOrDefaultAsync(s => s.Id == id);
    }

    /// <summary>Séance du jour si elle existe (pour pré-sélection lors de l'enregistrement d'une partie).</summary>
    public async Task<Seance?> SeanceDuJourAsync()
    {
        var aujourdhui = DateOnly.FromDateTime(DateTime.Now);
        await using var db = await factory.CreateDbContextAsync();
        return await db.Seances.AsNoTracking()
            .Where(s => s.Date == aujourdhui).OrderByDescending(s => s.Id).FirstOrDefaultAsync();
    }

    public async Task<Seance> CreerAsync(DateOnly date, string? theme, string? lieu, string? notes, string? creePar)
    {
        await using var db = await factory.CreateDbContextAsync();
        var s = new Seance
        {
            Date = date,
            Theme = Nettoyer(theme),
            Lieu = Nettoyer(lieu),
            Notes = Nettoyer(notes),
            CreePar = creePar,
        };
        db.Seances.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    public async Task ModifierAsync(int id, DateOnly date, string? theme, string? lieu, string? notes)
    {
        await using var db = await factory.CreateDbContextAsync();
        var s = await db.Seances.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new InvalidOperationException("Séance introuvable.");
        s.Date = date;
        s.Theme = Nettoyer(theme);
        s.Lieu = Nettoyer(lieu);
        s.Notes = Nettoyer(notes);
        await db.SaveChangesAsync();
    }

    /// <summary>Supprime une séance et ses présences. Les parties sont conservées (détachées de la séance).</summary>
    public async Task SupprimerAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var s = await db.Seances.Include(x => x.Parties).FirstOrDefaultAsync(x => x.Id == id);
        if (s is null) return;
        foreach (var p in s.Parties) p.SeanceId = null;
        db.Seances.Remove(s);
        await db.SaveChangesAsync();
    }

    public async Task DefinirPresenceAsync(int seanceId, int eleveId, bool present)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existante = await db.Presences.FindAsync(seanceId, eleveId);
        if (present && existante is null)
            db.Presences.Add(new Presence { SeanceId = seanceId, EleveId = eleveId });
        else if (!present && existante is not null)
            db.Presences.Remove(existante);
        await db.SaveChangesAsync();
    }

    public async Task MarquerPresentsAsync(int seanceId, IEnumerable<int> eleveIds)
    {
        await using var db = await factory.CreateDbContextAsync();
        var deja = await db.Presences.Where(p => p.SeanceId == seanceId).Select(p => p.EleveId).ToListAsync();
        foreach (var id in eleveIds.Except(deja).Distinct())
            db.Presences.Add(new Presence { SeanceId = seanceId, EleveId = id });
        await db.SaveChangesAsync();
    }

    /// <summary>Assiduité des élèves actifs sur une période.</summary>
    public async Task<List<StatPresence>> AssiduiteAsync(DateOnly du, DateOnly au)
    {
        await using var db = await factory.CreateDbContextAsync();
        var nbSeances = await db.Seances.CountAsync(s => s.Date >= du && s.Date <= au);
        var compte = await db.Presences
            .Where(p => p.Seance!.Date >= du && p.Seance.Date <= au)
            .GroupBy(p => p.EleveId)
            .Select(g => new { EleveId = g.Key, N = g.Count() })
            .ToDictionaryAsync(x => x.EleveId, x => x.N);
        var eleves = await db.Eleves.AsNoTracking().Where(e => e.Actif).ToListAsync();

        return eleves
            .Select(e => new StatPresence(e, compte.GetValueOrDefault(e.Id), nbSeances))
            .OrderByDescending(s => s.Presences).ThenBy(s => s.Eleve.Nom).ThenBy(s => s.Eleve.Prenom)
            .ToList();
    }

    private static string? Nettoyer(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
