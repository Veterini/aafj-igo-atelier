using System.Text.RegularExpressions;
using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Core.Langues;
using AafjIgoAtelier.Core.Rating;

namespace AafjIgoAtelier.Tests;

/// <summary>Traductions français / japonais. Les tests remettent toujours le français à la fin.</summary>
[Collection("Langue")] // la langue est globale : pas d'exécution en parallèle avec d'autres tests de langue
public class LanguesTests
{
    private static string RacineDepot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "AafjIgoAtelier.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Racine du dépôt introuvable.");
    }

    /// <summary>Toutes les clés T("…") utilisées dans le code.</summary>
    private static List<string> ClesUtilisees()
    {
        var src = Path.Combine(RacineDepot(), "src");
        var motif = new Regex("(?<![\\w.])T\\(\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        return Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".razor") || f.EndsWith(".cs"))
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.EndsWith("Textes.cs") && !f.EndsWith("TextesJaponais.cs"))
            .SelectMany(f => motif.Matches(File.ReadAllText(f)).Select(m => Regex.Unescape(m.Groups[1].Value)))
            .Distinct()
            .ToList();
    }

    [Fact]
    public void Chaque_texte_de_l_interface_a_une_traduction_japonaise()
    {
        var cles = ClesUtilisees();
        Assert.True(cles.Count > 250, $"Seulement {cles.Count} textes trouvés : le motif de recherche est-il cassé ?");
        var manquantes = cles.Where(c => !Textes.ClesTraduites.Contains(c)).ToList();
        Assert.True(manquantes.Count == 0, "Textes sans traduction japonaise :\n" + string.Join("\n", manquantes));
    }

    [Fact]
    public void Les_traductions_gardent_les_memes_parametres()
    {
        try
        {
            Textes.Definir(Langue.Japonais);
            var motif = new Regex(@"\{\d+\}");
            foreach (var cle in Textes.ClesTraduites)
            {
                var fr = motif.Matches(cle).Select(m => m.Value).Order();
                var ja = motif.Matches(Textes.T(cle)).Select(m => m.Value).Order();
                Assert.True(fr.SequenceEqual(ja), $"Paramètres différents pour « {cle} »");
            }
        }
        finally { Textes.Definir(Langue.Francais); }
    }

    [Fact]
    public void Changer_de_langue()
    {
        try
        {
            Textes.Definir(Langue.Japonais);
            Assert.Equal("生徒", Textes.T("Élèves"));
            Assert.Equal("出席 3人", Textes.T("{0} présents", 3));
            Assert.Equal("15級", Grade.Kyu(15).Libelle);
            Assert.Equal("2段", Grade.Dan(2).Court);
            Assert.Equal("15k", Grade.Kyu(15).ToString()); // forme enregistrée dans la feuille : inchangée
            Assert.Equal("コレージュ2年（5e）", Niveau.Cinquieme.Libelle());
            Assert.Equal("ja-JP", System.Globalization.CultureInfo.CurrentCulture.Name);

            Textes.Definir(Langue.Francais);
            Assert.Equal("Élèves", Textes.T("Élèves"));
            Assert.Equal("15 kyu", Grade.Kyu(15).Libelle);
            Assert.Equal("15k", Grade.Kyu(15).Court);
            Assert.Equal("Cinquième", Niveau.Cinquieme.Libelle());
        }
        finally { Textes.Definir(Langue.Francais); }
    }

    [Theory]
    [InlineData("ja", Langue.Japonais)]
    [InlineData("ja-JP", Langue.Japonais)]
    [InlineData("fr-FR", Langue.Francais)]
    [InlineData("en-US", Langue.Francais)]
    [InlineData(null, Langue.Francais)]
    public void Langue_depuis_le_navigateur(string? code, Langue attendue) => Assert.Equal(attendue, Textes.Depuis(code));

    [Fact]
    public void Un_texte_inconnu_reste_en_francais()
    {
        try
        {
            Textes.Definir(Langue.Japonais);
            Assert.Equal("Texte sans traduction", Textes.T("Texte sans traduction"));
        }
        finally { Textes.Definir(Langue.Francais); }
    }
}
