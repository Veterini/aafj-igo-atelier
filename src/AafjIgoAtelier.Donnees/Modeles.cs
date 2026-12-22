using AafjIgoAtelier.Core.Domain;

namespace AafjIgoAtelier.Donnees;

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

public record RechercheSeances(DateOnly? Du = null, DateOnly? Au = null, string? Texte = null);

public record ResumeSeance(int Id, DateOnly Date, string? Theme, string? Lieu, int NombrePresents, int NombreParties);

public record StatPresence(Eleve Eleve, int Presences, int Seances)
{
    public double Taux => Seances == 0 ? 0 : (double)Presences / Seances;
}

public record SaisiePartie(
    int NoirId,
    int BlancId,
    ResultatPartie Resultat,
    int TailleGoban,
    int Handicap,
    DateTime Date,
    int? SeanceId,
    string? Commentaire);
