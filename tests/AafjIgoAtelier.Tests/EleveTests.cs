using AafjIgoAtelier.Core.Domain;

namespace AafjIgoAtelier.Tests;

public class EleveTests
{
    [Fact]
    public void Identifiant_suit_le_format_annee_rang() =>
        Assert.Equal("2026-007", new Eleve { AnneeInscription = 2026, RangInscription = 7 }.Identifiant);

    [Theory]
    [InlineData("2026-7", 2026, 7)]
    [InlineData(" 2026-007 ", 2026, 7)]
    public void TryParseIdentifiant_accepte_avec_ou_sans_zeros(string texte, int annee, int rang)
    {
        Assert.True(Eleve.TryParseIdentifiant(texte, out var a, out var r));
        Assert.Equal((annee, rang), (a, r));
    }

    [Theory]
    [InlineData("Dupont")]
    [InlineData("2026")]
    [InlineData("2026-0")]
    public void TryParseIdentifiant_refuse_le_reste(string texte) =>
        Assert.False(Eleve.TryParseIdentifiant(texte, out _, out _));

    [Theory]
    [InlineData(Niveau.Cinquieme, 2, "5e2")]
    [InlineData(Niveau.Terminale, 3, "Tle 3")]
    [InlineData(Niveau.Seconde, 1, "2de 1")]
    public void Classe_est_lisible(Niveau niveau, int numero, string attendu) =>
        Assert.Equal(attendu, niveau.Classe(numero));

    [Fact]
    public void Passage_de_classe()
    {
        Assert.Equal(Niveau.Cinquieme, Niveau.Sixieme.Suivant());
        Assert.Equal(Niveau.Seconde, Niveau.Troisieme.Suivant());
        Assert.Null(Niveau.Terminale.Suivant());
    }
}
