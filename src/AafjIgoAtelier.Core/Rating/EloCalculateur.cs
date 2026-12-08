using AafjIgoAtelier.Core.Domain;

namespace AafjIgoAtelier.Core.Rating;

/// <summary>Paramètres du calcul ELO (surchargeables dans appsettings.json, section « Elo »).</summary>
public class EloOptions
{
    /// <summary>Coefficient K pour les élèves ayant joué moins de <see cref="SeuilParties"/> parties.</summary>
    public double KDebutant { get; set; } = 40;

    /// <summary>Coefficient K une fois le seuil atteint.</summary>
    public double KConfirme { get; set; } = 24;

    public int SeuilParties { get; set; } = 10;

    /// <summary>Échelle de la formule ELO (400 = ELO classique).</summary>
    public double Echelle { get; set; } = 400;

    /// <summary>Valeur ELO d'une pierre de handicap (≈ un grade).</summary>
    public double PointsParPierre { get; set; } = 100;

    /// <summary>Poids des parties selon la taille du goban.</summary>
    public double PoidsGoban9 { get; set; } = 0.5;
    public double PoidsGoban13 { get; set; } = 0.75;
    public double PoidsGoban19 { get; set; } = 1.0;

    /// <summary>ELO plancher (30 kyu).</summary>
    public double EloMinimum { get; set; } = -900;
}

public readonly record struct ResultatElo(
    double EloNoirAvant, double EloBlancAvant,
    double VariationNoir, double VariationBlanc,
    double EsperanceNoir)
{
    public double EloNoirApres => EloNoirAvant + VariationNoir;
    public double EloBlancApres => EloBlancAvant + VariationBlanc;
}

public class EloCalculateur(EloOptions options)
{
    public EloOptions Options { get; } = options;

    public EloCalculateur() : this(new EloOptions()) { }

    /// <summary>Bonus ELO accordé à Noir pour le handicap (h=1 ≈ partie sans komi ≈ ½ pierre).</summary>
    public double BonusHandicap(int handicap) =>
        handicap <= 0 ? 0 : (handicap - 0.5) * Options.PointsParPierre;

    /// <summary>Probabilité de victoire de A contre B.</summary>
    public double Esperance(double eloA, double eloB) =>
        1.0 / (1.0 + Math.Pow(10, (eloB - eloA) / Options.Echelle));

    public double CoefficientK(int nombreParties) =>
        nombreParties < Options.SeuilParties ? Options.KDebutant : Options.KConfirme;

    public double PoidsGoban(int taille) => taille switch
    {
        <= 9 => Options.PoidsGoban9,
        <= 13 => Options.PoidsGoban13,
        _ => Options.PoidsGoban19,
    };

    /// <summary>Calcule les variations d'ELO d'une partie.</summary>
    public ResultatElo Calculer(
        double eloNoir, int partiesNoir,
        double eloBlanc, int partiesBlanc,
        ResultatPartie resultat, int handicap = 0, int tailleGoban = 19)
    {
        var esperanceNoir = Esperance(eloNoir + BonusHandicap(handicap), eloBlanc);
        var scoreNoir = resultat switch
        {
            ResultatPartie.VictoireNoir => 1.0,
            ResultatPartie.VictoireBlanc => 0.0,
            _ => 0.5,
        };
        var poids = PoidsGoban(tailleGoban);

        var dNoir = CoefficientK(partiesNoir) * poids * (scoreNoir - esperanceNoir);
        var dBlanc = CoefficientK(partiesBlanc) * poids * ((1 - scoreNoir) - (1 - esperanceNoir));

        // Plancher : on n'autorise pas à descendre sous 30 kyu.
        dNoir = Math.Max(dNoir, Options.EloMinimum - eloNoir);
        dBlanc = Math.Max(dBlanc, Options.EloMinimum - eloBlanc);

        return new ResultatElo(eloNoir, eloBlanc, Math.Round(dNoir, 2), Math.Round(dBlanc, 2), esperanceNoir);
    }

    /// <summary>
    /// Applique une partie aux deux élèves et renseigne l'instantané ELO de la partie.
    /// </summary>
    public void Appliquer(Partie partie, Eleve noir, Eleve blanc)
    {
        if (noir.Id != 0 && noir.Id == blanc.Id)
            throw new InvalidOperationException("Un élève ne peut pas jouer contre lui-même.");

        var r = Calculer(noir.Elo, noir.NombreParties, blanc.Elo, blanc.NombreParties,
            partie.Resultat, partie.Handicap, partie.TailleGoban);

        partie.EloNoirAvant = r.EloNoirAvant;
        partie.EloBlancAvant = r.EloBlancAvant;
        partie.VariationNoir = r.VariationNoir;
        partie.VariationBlanc = r.VariationBlanc;

        noir.Elo = r.EloNoirApres;
        blanc.Elo = r.EloBlancApres;
        noir.NombreParties++;
        blanc.NombreParties++;
    }

    /// <summary>
    /// Rejoue tout l'historique (après suppression ou modification d'une partie) :
    /// remet chaque élève à son ELO initial puis applique les parties par ordre chronologique.
    /// </summary>
    public void Rejouer(IEnumerable<Eleve> eleves, IEnumerable<Partie> parties)
    {
        var parId = eleves.ToDictionary(e => e.Id);
        foreach (var e in parId.Values)
        {
            e.Elo = e.EloInitial;
            e.NombreParties = 0;
        }

        foreach (var p in parties.OrderBy(p => p.Date).ThenBy(p => p.Id))
        {
            if (parId.TryGetValue(p.NoirId, out var noir) && parId.TryGetValue(p.BlancId, out var blanc))
                Appliquer(p, noir, blanc);
        }
    }
}
