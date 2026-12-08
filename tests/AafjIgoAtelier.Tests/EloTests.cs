using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Core.Rating;

namespace AafjIgoAtelier.Tests;

public class EloTests
{
    private readonly EloCalculateur _calc = new();

    private static Eleve Eleve(int id, double elo, int parties = 0) =>
        new() { Id = id, EloInitial = elo, Elo = elo, NombreParties = parties };

    [Fact]
    public void Victoire_entre_egaux_debutants_rapporte_K_sur_2()
    {
        var r = _calc.Calculer(1000, 0, 1000, 0, ResultatPartie.VictoireNoir);
        Assert.Equal(20, r.VariationNoir, 2);
        Assert.Equal(-20, r.VariationBlanc, 2);
    }

    [Fact]
    public void Partie_nulle_entre_egaux_ne_change_rien()
    {
        var r = _calc.Calculer(1000, 20, 1000, 20, ResultatPartie.Nulle);
        Assert.Equal(0, r.VariationNoir, 2);
        Assert.Equal(0, r.VariationBlanc, 2);
    }

    [Fact]
    public void Battre_plus_fort_rapporte_plus_que_battre_plus_faible()
    {
        var contreFort = _calc.Calculer(1000, 20, 1300, 20, ResultatPartie.VictoireNoir);
        var contreFaible = _calc.Calculer(1000, 20, 700, 20, ResultatPartie.VictoireNoir);
        Assert.True(contreFort.VariationNoir > contreFaible.VariationNoir);
    }

    [Fact]
    public void Le_handicap_rend_la_partie_equilibree()
    {
        // Blanc a 3 grades de plus ; 3 pierres de handicap ≈ 2,5 grades d'avantage.
        var sans = _calc.Calculer(1000, 20, 1300, 20, ResultatPartie.VictoireNoir);
        var avec = _calc.Calculer(1000, 20, 1300, 20, ResultatPartie.VictoireNoir, handicap: 3);
        Assert.True(avec.EsperanceNoir > sans.EsperanceNoir);
        Assert.True(avec.VariationNoir < sans.VariationNoir);
    }

    [Fact]
    public void Petit_goban_compte_moins()
    {
        var g19 = _calc.Calculer(1000, 20, 1000, 20, ResultatPartie.VictoireNoir, tailleGoban: 19);
        var g9 = _calc.Calculer(1000, 20, 1000, 20, ResultatPartie.VictoireNoir, tailleGoban: 9);
        Assert.Equal(g19.VariationNoir / 2, g9.VariationNoir, 2);
    }

    [Fact]
    public void Le_plancher_30k_est_respecte()
    {
        var r = _calc.Calculer(-895, 0, -800, 0, ResultatPartie.VictoireBlanc);
        Assert.True(r.EloNoirApres >= -900);
    }

    [Fact]
    public void Appliquer_met_a_jour_les_eleves_et_la_partie()
    {
        var noir = Eleve(1, 1000);
        var blanc = Eleve(2, 1000);
        var partie = new Partie { NoirId = 1, BlancId = 2, Resultat = ResultatPartie.VictoireBlanc };

        _calc.Appliquer(partie, noir, blanc);

        Assert.Equal(980, noir.Elo, 2);
        Assert.Equal(1020, blanc.Elo, 2);
        Assert.Equal(1, noir.NombreParties);
        Assert.Equal(1000, partie.EloBlancAvant);
        Assert.Equal(20, partie.VariationBlanc, 2);
    }

    [Fact]
    public void Rejouer_redonne_le_meme_resultat_et_gere_la_suppression()
    {
        var a = Eleve(1, 1050);
        var b = Eleve(2, 1150);
        var parties = new List<Partie>
        {
            new() { Id = 1, Date = new DateTime(2026, 9, 1), NoirId = 1, BlancId = 2, Resultat = ResultatPartie.VictoireNoir },
            new() { Id = 2, Date = new DateTime(2026, 9, 8), NoirId = 2, BlancId = 1, Resultat = ResultatPartie.VictoireNoir },
            new() { Id = 3, Date = new DateTime(2026, 9, 15), NoirId = 1, BlancId = 2, Resultat = ResultatPartie.VictoireNoir },
        };
        foreach (var p in parties) _calc.Appliquer(p, p.NoirId == 1 ? a : b, p.NoirId == 1 ? b : a);
        var (eloA, eloB) = (a.Elo, b.Elo);

        _calc.Rejouer([a, b], parties);
        Assert.Equal(eloA, a.Elo, 6);
        Assert.Equal(eloB, b.Elo, 6);
        Assert.Equal(3, a.NombreParties);

        // Suppression de la 2e partie.
        parties.RemoveAt(1);
        _calc.Rejouer([a, b], parties);
        Assert.Equal(2, a.NombreParties);
        Assert.True(a.Elo > eloA);
    }

    [Fact]
    public void Un_eleve_ne_joue_pas_contre_lui_meme()
    {
        var a = Eleve(1, 1000);
        Assert.Throws<InvalidOperationException>(() =>
            _calc.Appliquer(new Partie { NoirId = 1, BlancId = 1 }, a, a));
    }
}
