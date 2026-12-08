namespace AafjIgoAtelier.Core.Domain;

public enum ResultatPartie
{
    VictoireNoir = 1,
    VictoireBlanc = 2,
    Nulle = 3, // jigo
}

/// <summary>Une partie (match) entre deux élèves.</summary>
public class Partie
{
    public int Id { get; set; }

    public DateTime Date { get; set; } = DateTime.UtcNow;

    public int? SeanceId { get; set; }
    public Seance? Seance { get; set; }

    public int NoirId { get; set; }
    public Eleve? Noir { get; set; }

    public int BlancId { get; set; }
    public Eleve? Blanc { get; set; }

    /// <summary>Taille du goban : 9, 13 ou 19.</summary>
    public int TailleGoban { get; set; } = 19;

    /// <summary>Nombre de pierres de handicap données à Noir (0 = partie à égalité).</summary>
    public int Handicap { get; set; }

    public ResultatPartie Resultat { get; set; }

    // Instantané du calcul ELO (rejoué intégralement en cas de suppression).
    public double EloNoirAvant { get; set; }
    public double EloBlancAvant { get; set; }
    public double VariationNoir { get; set; }
    public double VariationBlanc { get; set; }

    public string? Commentaire { get; set; }
    public string? EnregistrePar { get; set; }
    public DateTime EnregistreLe { get; set; } = DateTime.UtcNow;

    public double ScoreNoir => Resultat switch
    {
        ResultatPartie.VictoireNoir => 1.0,
        ResultatPartie.VictoireBlanc => 0.0,
        _ => 0.5,
    };
}
