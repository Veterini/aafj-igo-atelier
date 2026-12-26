using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Core.Rating;
using AafjIgoAtelier.Donnees;
using AafjIgoAtelier.Donnees.Google;

namespace AafjIgoAtelier.Tests;

[Collection("Langue")] // messages d'erreur vérifiés en français : pas en parallèle avec les tests de langue
public class ClasseurTests
{
    private const string Id = "feuille-test";

    private static (ClasseurAtelier Classeur, FauxGoogleSheets Google) Creer(Action<FauxGoogleSheets>? preparer = null)
    {
        var faux = new FauxGoogleSheets();
        faux.AjouterOnglet("Feuille 1");
        preparer?.Invoke(faux);
        var classeur = new ClasseurAtelier(new ClientSheets(faux.Client(), faux), Id, new EloCalculateur());
        return (classeur, faux);
    }

    private static async Task<ClasseurAtelier> InitialiseAsync(FauxGoogleSheets? faux = null)
    {
        var (c, _) = faux is null ? Creer() : (new ClasseurAtelier(new ClientSheets(faux.Client(), faux), Id, new EloCalculateur()), faux);
        await c.ChargerAsync();
        await c.InitialiserStructureAsync();
        return c;
    }

    [Fact]
    public async Task Une_feuille_vide_est_initialisee_avec_onglets_et_en_tetes()
    {
        var (c, faux) = Creer();
        await c.ChargerAsync();
        Assert.Contains(c.StructureManquante, m => m.Contains("Eleves"));

        await c.InitialiserStructureAsync();

        Assert.Empty(c.StructureManquante);
        Assert.Equal(Schema.EnTetes[Schema.OngletEleves], faux.Onglets["Eleves"][0]);
        Assert.Equal(Schema.EnTetes[Schema.OngletParties], faux.Onglets["Parties"][0]);
        Assert.True(faux.Onglets.ContainsKey("Classement"));
        Assert.True(faux.Onglets.ContainsKey("Feuille 1")); // l'existant n'est pas touché
    }

    [Fact]
    public async Task Les_colonnes_manquantes_sont_ajoutees_sans_toucher_aux_donnees()
    {
        var (c, faux) = Creer(f => f.AjouterOnglet("Eleves",
            ["Identifiant", "Nom", "Prénom"],
            ["2026-001", "Martin", "Léa"]));
        await c.ChargerAsync();
        await c.InitialiserStructureAsync();

        var entete = faux.Onglets["Eleves"][0];
        Assert.Equal(new[] { "Identifiant", "Nom", "Prénom" }, entete.Take(3));
        Assert.Contains("Grade de départ", entete);
        Assert.Equal("Martin", faux.Onglets["Eleves"][1][1]);
        Assert.Equal("Léa", Assert.Single(c.Eleves).Prenom);
    }

    [Fact]
    public async Task Inscription_attribue_des_identifiants_successifs()
    {
        var c = await InitialiseAsync();
        var a = await c.CreerEleveAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026, null);
        var b = await c.CreerEleveAsync("Bernard", "Hugo", Niveau.Seconde, 3, Grade.Kyu(18), 2026, "gaucher");
        var autreAnnee = await c.CreerEleveAsync("Petit", "Jade", Niveau.Sixieme, 1, Grade.Kyu(25), 2027, null);

        Assert.Equal("2026-001", a.Identifiant);
        Assert.Equal("2026-002", b.Identifiant);
        Assert.Equal("2027-001", autreAnnee.Identifiant);
        Assert.Equal("5e2", a.Classe);
        Assert.Equal(Grade.Kyu(18).EloInitial, b.Elo);
        Assert.Equal("gaucher", b.Notes);
        Assert.Equal(b.Id, Assert.Single(c.RechercherEleves(new RechercheEleves("hugo"))).Id);
        Assert.Equal(b.Id, Assert.Single(c.RechercherEleves(new RechercheEleves("2026-2"))).Id);
        Assert.Equal(a.Id, Assert.Single(c.RechercherEleves(new RechercheEleves("lea"))).Id); // sans accent
    }

    [Fact]
    public async Task Inscriptions_simultanees_ne_creent_pas_de_doublon()
    {
        var faux = new FauxGoogleSheets();
        faux.AjouterOnglet("Feuille 1");
        var c = await InitialiseAsync(faux);
        await c.CreerEleveAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026, null);

        // Un autre responsable inscrit « 2026-002 » juste avant notre écriture.
        var fait = false;
        faux.AvantAjout = onglet =>
        {
            if (onglet != "Eleves" || fait) return;
            fait = true;
            faux.Onglets["Eleves"].Add(["2026-002", "Autre", "Élève", "6e", "1", "20k", "oui", "", ""]);
        };
        var e = await c.CreerEleveAsync("Bernard", "Hugo", Niveau.Seconde, 3, Grade.Kyu(18), 2026, null);

        Assert.Equal("2026-003", e.Identifiant);
        Assert.Equal(3, c.Eleves.Count);
        Assert.Empty(c.Avertissements);
    }

    [Fact]
    public async Task Une_partie_met_a_jour_l_elo_les_presences_et_le_classement()
    {
        var (c, faux) = Creer();
        await c.ChargerAsync();
        await c.InitialiserStructureAsync();
        var a = await c.CreerEleveAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026, null);
        var b = await c.CreerEleveAsync("Bernard", "Hugo", Niveau.Seconde, 3, Grade.Kyu(20), 2026, null);
        var s = await c.CreerSeanceAsync(new DateOnly(2026, 12, 16), "Les shichō", "CDI", null, "aafj.igo@gmail.com");

        var p = await c.EnregistrerPartieAsync(new SaisiePartie(a.Id, b.Id, ResultatPartie.VictoireNoir, 19, 0,
            new DateTime(2026, 12, 16, 14, 0, 0), s, "belle partie"), "aafj.igo@gmail.com");

        Assert.Equal(1, p.Id);
        Assert.Equal(20, p.VariationNoir, 2);
        var a2 = c.TrouverEleve(a.Id)!;
        Assert.Equal(a.EloInitial + 20, a2.Elo, 2);
        Assert.Equal(1, a2.NombreParties);

        var seance = c.TrouverSeance(s)!;
        Assert.Equal(2, seance.Presences.Count);
        Assert.Single(seance.Parties);

        // Ligne lisible dans la feuille.
        var ligne = faux.Onglets["Parties"][1];
        Assert.Equal(new[] { "1", "2026-12-16 14:00", "2026-001", "2026-002", "Noir", "19", "0", "1", "belle partie", "aafj.igo@gmail.com" }, ligne);

        // Onglet Classement réécrit.
        Assert.Equal("Léa Martin", faux.Onglets["Classement"][1][2]);
        Assert.Equal("1", faux.Onglets["Classement"][1][0]);
    }

    [Fact]
    public async Task Supprimer_une_partie_rejoue_l_historique()
    {
        var c = await InitialiseAsync();
        var a = await c.CreerEleveAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026, null);
        var b = await c.CreerEleveAsync("Bernard", "Hugo", Niveau.Seconde, 3, Grade.Kyu(20), 2026, null);
        var p1 = await c.EnregistrerPartieAsync(new SaisiePartie(a.Id, b.Id, ResultatPartie.VictoireNoir, 9, 0, new DateTime(2026, 12, 1), null, null), "x");
        await c.EnregistrerPartieAsync(new SaisiePartie(b.Id, a.Id, ResultatPartie.VictoireNoir, 9, 0, new DateTime(2026, 12, 2), null, null), "x");

        await c.SupprimerPartieAsync(p1.Id);

        Assert.Single(c.Parties);
        var a2 = c.TrouverEleve(a.Id)!;
        Assert.Equal(1, a2.NombreParties);
        Assert.True(a2.Elo < a.EloInitial); // il ne reste que sa défaite
    }

    [Fact]
    public async Task Presences_et_suppression_de_seance()
    {
        var (c, faux) = Creer();
        await c.ChargerAsync();
        await c.InitialiserStructureAsync();
        var a = await c.CreerEleveAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026, null);
        var b = await c.CreerEleveAsync("Bernard", "Hugo", Niveau.Seconde, 3, Grade.Kyu(20), 2026, null);
        var s1 = await c.CreerSeanceAsync(new DateOnly(2026, 12, 9), null, null, null, null);
        var s2 = await c.CreerSeanceAsync(new DateOnly(2026, 12, 16), "Tsumego", null, null, null);
        Assert.Equal(2, s2);

        await c.DefinirPresenceAsync(s1, a.Id, true);
        await c.DefinirPresenceAsync(s1, a.Id, true); // pas de doublon
        await c.DefinirPresenceAsync(s1, b.Id, true);
        await c.DefinirPresenceAsync(s1, b.Id, false);
        await c.DefinirPresenceAsync(s2, a.Id, true);
        Assert.Equal(new[] { a.Id }, c.TrouverSeance(s1)!.Presences.Select(p => p.EleveId));

        var stats = c.Assiduite(new DateOnly(2026, 9, 1), new DateOnly(2027, 6, 30));
        Assert.Equal(2, stats.Single(x => x.Eleve.Id == a.Id).Presences);
        Assert.Equal(0, stats.Single(x => x.Eleve.Id == b.Id).Presences);

        await c.EnregistrerPartieAsync(new SaisiePartie(a.Id, b.Id, ResultatPartie.Nulle, 13, 0, new DateTime(2026, 12, 9), s1, null), "x");
        await c.SupprimerSeanceAsync(s1);

        Assert.Null(c.TrouverSeance(s1));
        Assert.Single(c.Seances);
        Assert.Single(faux.Onglets["Presences"].Skip(1)); // reste la présence de la séance 2
        Assert.Null(Assert.Single(c.Parties).SeanceId);  // la partie est conservée
        Assert.Single(c.RechercherSeances(new RechercheSeances(Texte: "tsumego")));
    }

    [Fact]
    public async Task Les_saisies_manuelles_dans_la_feuille_sont_comprises()
    {
        var (c, _) = Creer(f =>
        {
            // Colonnes dans un autre ordre, dates à la française, niveaux écrits à la main.
            f.AjouterOnglet("Eleves",
                ["Nom", "Prénom", "Identifiant", "Niveau", "N° classe", "Grade de départ", "Actif"],
                ["Martin", "Léa", "2026-1", "5ème", "2", "15 kyu", "TRUE"],
                ["Bernard", "Hugo", "2026-002", "Terminale", "1", "1d", "non"],
                ["Sans", "Identifiant", "", "6e", "1", "", ""],
                [],
                ["Petit", "Jade", "2026-003", "", "", "", ""]);
            f.AjouterOnglet("Seances", ["Id", "Date", "Thème"], ["1", "09/12/2026", "Ouvertures"]);
            f.AjouterOnglet("Presences", ["Séance", "Élève"], ["1", "2026-001"], ["1", "2099-001"]);
            f.AjouterOnglet("Parties",
                ["Id", "Date", "Noir", "Blanc", "Résultat", "Goban", "Handicap", "Séance"],
                ["1", "09/12/2026 15:30", "2026-001", "2026-003", "blanc", "9", "", "1"]);
        });
        await c.ChargerAsync();

        Assert.Equal(3, c.Eleves.Count);
        var lea = c.TrouverEleve(Schema.IdEleve(2026, 1))!;
        Assert.Equal(Niveau.Cinquieme, lea.Niveau);
        // Défaite en 9×9 contre une adversaire bien plus faible (25 kyu par défaut).
        var attendu = new EloCalculateur().Calculer(Grade.Kyu(15).EloInitial, 0, Grade.Kyu(25).EloInitial, 0,
            ResultatPartie.VictoireBlanc, 0, 9);
        Assert.Equal(attendu.EloNoirApres, lea.Elo, 2);
        Assert.True(lea.Elo < Grade.Kyu(15).EloInitial);
        var hugo = c.TrouverEleve(Schema.IdEleve(2026, 2))!;
        Assert.False(hugo.Actif);
        Assert.Equal("1d", Grade.DepuisElo(hugo.EloInitial).ToString());
        var jade = c.TrouverEleve(Schema.IdEleve(2026, 3))!;
        Assert.Equal(Niveau.Sixieme, jade.Niveau);
        Assert.Equal(Grade.Kyu(25).EloInitial, jade.EloInitial);

        Assert.Equal(new DateOnly(2026, 12, 9), Assert.Single(c.Seances).Date);
        Assert.Single(c.Seances[0].Presences);
        Assert.Equal(new DateTime(2026, 12, 9, 15, 30, 0), Assert.Single(c.Parties).Date);
        Assert.Equal(2, c.Avertissements.Count); // identifiant manquant + présence d'un élève inconnu
    }

    [Fact]
    public async Task Passage_a_l_annee_suivante()
    {
        var c = await InitialiseAsync();
        await c.CreerEleveAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026, null);
        var t = await c.CreerEleveAsync("Bernard", "Hugo", Niveau.Terminale, 3, Grade.Kyu(20), 2026, null);

        var (promus, sortants) = await c.PasserAnneeSuivanteAsync();

        Assert.Equal((1, 1), (promus, sortants));
        Assert.Equal(Niveau.Quatrieme, c.Eleves.Single(e => e.Prenom == "Léa").Niveau);
        Assert.False(c.TrouverEleve(t.Id)!.Actif);
    }

    [Fact]
    public async Task Modifier_un_eleve_et_corriger_son_grade()
    {
        var c = await InitialiseAsync();
        var a = await c.CreerEleveAsync("Martin", "Lea", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026, null);
        await c.ModifierEleveAsync(a.Id, "Martin", "Léa", Niveau.Quatrieme, 1, true, "progresse vite");
        await c.CorrigerGradeInitialAsync(a.Id, Grade.Kyu(12));

        var e = c.TrouverEleve(a.Id)!;
        Assert.Equal("Léa", e.Prenom);
        Assert.Equal("4e1", e.Classe);
        Assert.Equal("progresse vite", e.Notes);
        Assert.Equal(Grade.Kyu(12), e.Grade);
    }

    [Fact]
    public async Task Ecrire_sans_structure_donne_un_message_clair()
    {
        var (c, _) = Creer();
        await c.ChargerAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            c.CreerSeanceAsync(new DateOnly(2026, 12, 9), null, null, null, null));
        Assert.Contains("initialisez", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Identifiant_impose_a_l_inscription()
    {
        var c = await InitialiseAsync();
        var a = await c.CreerEleveAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026, null, " 2024-15 ");
        Assert.Equal("2024-015", a.Identifiant);
        Assert.Equal(2024, a.AnneeInscription);

        // L'attribution automatique continue après l'identifiant imposé.
        var b = await c.CreerEleveAsync("Bernard", "Hugo", Niveau.Seconde, 3, Grade.Kyu(20), 2024, null);
        Assert.Equal("2024-016", b.Identifiant);

        var doublon = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            c.CreerEleveAsync("Petit", "Jade", Niveau.Sixieme, 1, Grade.Kyu(25), 2026, null, "2024-015"));
        Assert.Contains("déjà attribué", doublon.Message);

        var invalide = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            c.CreerEleveAsync("Petit", "Jade", Niveau.Sixieme, 1, Grade.Kyu(25), 2026, null, "Jade-1"));
        Assert.Contains("invalide", invalide.Message);
        Assert.Equal(2, c.Eleves.Count);
    }

    [Fact]
    public async Task Identifiant_impose_pris_au_meme_moment_par_un_autre()
    {
        var faux = new FauxGoogleSheets();
        faux.AjouterOnglet("Feuille 1");
        var c = await InitialiseAsync(faux);
        faux.AvantAjout = onglet =>
        {
            if (onglet == "Eleves") faux.Onglets["Eleves"].Add(["2025-007", "Autre", "Élève", "6e", "1", "20k", "oui", "", ""]);
            faux.AvantAjout = null;
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            c.CreerEleveAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2025, null, "2025-007"));

        Assert.Equal("Autre", Assert.Single(c.Eleves).Nom); // notre ligne a été retirée
        Assert.Empty(c.Avertissements);
    }

    [Fact]
    public async Task Supprimer_un_eleve_retire_ses_presences_et_ses_parties()
    {
        var (c, faux) = Creer();
        await c.ChargerAsync();
        await c.InitialiserStructureAsync();
        var a = await c.CreerEleveAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026, null);
        var b = await c.CreerEleveAsync("Bernard", "Hugo", Niveau.Seconde, 3, Grade.Kyu(20), 2026, null);
        var d = await c.CreerEleveAsync("Petit", "Jade", Niveau.Sixieme, 1, Grade.Kyu(20), 2026, null);
        var s = await c.CreerSeanceAsync(new DateOnly(2026, 12, 16), null, null, null, null);
        await c.EnregistrerPartieAsync(new SaisiePartie(a.Id, b.Id, ResultatPartie.VictoireNoir, 19, 0, new DateTime(2026, 12, 16, 14, 0, 0), s, null), "x");
        await c.EnregistrerPartieAsync(new SaisiePartie(b.Id, d.Id, ResultatPartie.VictoireNoir, 19, 0, new DateTime(2026, 12, 16, 15, 0, 0), s, null), "x");
        Assert.True(c.TrouverEleve(b.Id)!.Elo != b.EloInitial);

        Assert.Equal((1, 1), c.ImpactSuppression(a.Id));
        var (parties, presences) = await c.SupprimerEleveAsync(a.Id);

        Assert.Equal((1, 1), (parties, presences));
        Assert.Null(c.TrouverEleve(a.Id));
        Assert.Equal(2, c.Eleves.Count);
        Assert.Single(c.Parties);
        Assert.Equal(2, c.TrouverSeance(s)!.Presences.Count);       // Hugo et Jade
        Assert.DoesNotContain(faux.Onglets["Classement"].Skip(1), l => l[1] == "2026-001");
        Assert.Empty(c.Avertissements);
        // L'ELO de Hugo ne tient plus compte de sa défaite contre Léa.
        var attendu = new EloCalculateur().Calculer(b.EloInitial, 0, d.EloInitial, 0, ResultatPartie.VictoireNoir).EloNoirApres;
        Assert.Equal(attendu, c.TrouverEleve(b.Id)!.Elo, 2);

        await Assert.ThrowsAsync<InvalidOperationException>(() => c.SupprimerEleveAsync(a.Id));
    }

    [Theory]
    [InlineData("Eleves!A15:I15", 15)]
    [InlineData("'Parties'!A3:J7", 3)]
    public void PremiereLigne(string plage, int attendu) => Assert.Equal(attendu, ClientSheets.PremiereLigne(plage));

    [Theory]
    [InlineData(0, "A")]
    [InlineData(25, "Z")]
    [InlineData(26, "AA")]
    [InlineData(27, "AB")]
    public void Colonne(int index, string attendu) => Assert.Equal(attendu, ClientSheets.Colonne(index));
}
