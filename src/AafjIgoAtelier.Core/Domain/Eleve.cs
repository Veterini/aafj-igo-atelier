using AafjIgoAtelier.Core.Rating;

namespace AafjIgoAtelier.Core.Domain;

public class Eleve
{
    public int Id { get; set; }

    public string Nom { get; set; } = "";
    public string Prenom { get; set; } = "";

    /// <summary>Année (scolaire, de début) d'inscription à l'atelier.</summary>
    public int AnneeInscription { get; set; }

    /// <summary>Rang d'inscription dans l'année (1, 2, 3…).</summary>
    public int RangInscription { get; set; }

    /// <summary>Identifiant unique lisible, ex. « 2026-007 ».</summary>
    public string Identifiant => FormatIdentifiant(AnneeInscription, RangInscription);

    public Niveau Niveau { get; set; } = Niveau.Sixieme;
    public int NumeroClasse { get; set; } = 1;
    public string Classe => Niveau.Classe(NumeroClasse);

    /// <summary>ELO de départ, déduit du grade déclaré à l'inscription.</summary>
    public double EloInitial { get; set; }

    /// <summary>ELO courant (recalculé à chaque partie).</summary>
    public double Elo { get; set; }

    public int NombreParties { get; set; }

    public Grade Grade => Grade.DepuisElo(Elo);

    public bool Actif { get; set; } = true;
    public DateTime DateInscription { get; set; } = DateTime.UtcNow;
    public string? Notes { get; set; }

    public List<Presence> Presences { get; set; } = [];

    public string NomComplet => $"{Prenom} {Nom}";

    public static string FormatIdentifiant(int annee, int rang) => $"{annee}-{rang:000}";

    /// <summary>Analyse « 2026-7 » ou « 2026-007 ».</summary>
    public static bool TryParseIdentifiant(string? texte, out int annee, out int rang)
    {
        annee = rang = 0;
        if (string.IsNullOrWhiteSpace(texte)) return false;
        var parts = texte.Trim().Split('-');
        return parts.Length == 2
               && int.TryParse(parts[0], out annee) && annee is > 1900 and < 3000
               && int.TryParse(parts[1], out rang) && rang > 0;
    }
}
