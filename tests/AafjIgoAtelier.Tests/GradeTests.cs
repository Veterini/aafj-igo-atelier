using AafjIgoAtelier.Core.Rating;

namespace AafjIgoAtelier.Tests;

public class GradeTests
{
    [Theory]
    [InlineData(2000, "1k")]
    [InlineData(2099.9, "1k")]
    [InlineData(2100, "1d")]
    [InlineData(2250, "2d")]
    [InlineData(1999, "2k")]
    [InlineData(150, "20k")]
    [InlineData(100, "20k")]
    [InlineData(99, "21k")]
    [InlineData(-850, "30k")]
    [InlineData(-5000, "30k")]
    [InlineData(9999, "9d")]
    public void DepuisElo_donne_le_bon_grade(double elo, string attendu) =>
        Assert.Equal(attendu, Grade.DepuisElo(elo).ToString());

    [Fact]
    public void EloInitial_retombe_sur_le_meme_grade()
    {
        foreach (var g in Grade.Tous())
            Assert.Equal(g, Grade.DepuisElo(g.EloInitial));
    }

    [Fact]
    public void Tous_va_de_30k_a_9d()
    {
        var tous = Grade.Tous().ToList();
        Assert.Equal(39, tous.Count);
        Assert.Equal("30k", tous[0].ToString());
        Assert.Equal("1k", tous[29].ToString());
        Assert.Equal("1d", tous[30].ToString());
        Assert.Equal("9d", tous[^1].ToString());
    }

    [Theory]
    [InlineData("15k", "15k")]
    [InlineData("15 kyu", "15k")]
    [InlineData("2D", "2d")]
    [InlineData("3 dan", "3d")]
    public void TryParse_accepte_les_formats_usuels(string texte, string attendu)
    {
        Assert.True(Grade.TryParse(texte, out var g));
        Assert.Equal(attendu, g.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("31k")]
    [InlineData("10d")]
    [InlineData("abc")]
    public void TryParse_refuse_les_grades_invalides(string texte) =>
        Assert.False(Grade.TryParse(texte, out _));

    [Fact]
    public void Les_grades_sont_ordonnes() =>
        Assert.True(Grade.Kyu(10) < Grade.Kyu(5) && Grade.Kyu(1) < Grade.Dan(1));
}
