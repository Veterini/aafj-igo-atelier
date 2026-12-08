namespace AafjIgoAtelier.Core.Domain;

/// <summary>Une séance de l'atelier Igo.</summary>
public class Seance
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string? Theme { get; set; }
    public string? Lieu { get; set; }
    public string? Notes { get; set; }
    public string? CreePar { get; set; }

    public List<Presence> Presences { get; set; } = [];
    public List<Partie> Parties { get; set; } = [];
}

/// <summary>Présence d'un élève à une séance.</summary>
public class Presence
{
    public int SeanceId { get; set; }
    public Seance? Seance { get; set; }

    public int EleveId { get; set; }
    public Eleve? Eleve { get; set; }

    public DateTime EnregistreeLe { get; set; } = DateTime.UtcNow;
}
