using System.Net;
using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Core.Rating;
using AafjIgoAtelier.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AafjIgoAtelier.Web.Tests;

public class ApplicationTests(AtelierFactory app) : IClassFixture<AtelierFactory>
{
    private async Task<(Eleve A, Eleve B, Seance S)> JeuDeDonneesAsync()
    {
        using var scope = app.Services.CreateScope();
        var eleves = app.Service<EleveService>(scope);
        var seances = app.Service<SeanceService>(scope);
        var parties = app.Service<PartieService>(scope);

        var a = await eleves.CreerAsync("Martin", "Léa", Niveau.Cinquieme, 2, Grade.Kyu(20), 2026);
        var b = await eleves.CreerAsync("Bernard", "Hugo", Niveau.Seconde, 3, Grade.Kyu(18), 2026);
        var s = await seances.CreerAsync(new DateOnly(2026, 12, 2), "Les shichō", "CDI", null, AtelierFactory.EmailAdmin);
        await seances.DefinirPresenceAsync(s.Id, a.Id, true);
        await parties.EnregistrerAsync(new SaisiePartie(a.Id, b.Id, ResultatPartie.VictoireNoir, 9, 0,
            new DateTime(2026, 12, 2, 14, 0, 0), s.Id, null), AtelierFactory.EmailAdmin);
        return (a, b, s);
    }

    [Fact]
    public async Task Les_pages_principales_s_affichent()
    {
        var (a, _, s) = await JeuDeDonneesAsync();
        var client = app.Client();

        var attendus = new Dictionary<string, string>
        {
            ["/"] = "Les élèves de l'atelier",
            [$"/eleves/{a.Identifiant}"] = "Léa Martin",
            ["/seances"] = "Nouvelle séance",
            [$"/seances/{s.Id}"] = "Les shichō",
            ["/parties"] = "Historique des parties",
            ["/parties/nouvelle"] = "Enregistrer une partie",
            ["/admin"] = "Inscrire un élève",
        };

        foreach (var (url, texte) in attendus)
        {
            var r = await client.GetAsync(url);
            var html = await r.Content.ReadAsStringAsync();
            Assert.True(r.StatusCode == HttpStatusCode.OK, $"{url} → {(int)r.StatusCode}\n{html[..Math.Min(html.Length, 2000)]}");
            Assert.Contains(texte, WebUtility.HtmlDecode(html));
        }
    }

    [Fact]
    public async Task Sans_connexion_on_est_redirige_vers_la_page_de_connexion()
    {
        var client = app.Client("anonyme");
        var r = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/connexion", r.Headers.Location!.OriginalString);

        var connexion = await client.GetStringAsync("/connexion");
        Assert.Contains("Se connecter avec Google", connexion);
    }

    [Fact]
    public async Task Un_responsable_ne_voit_pas_la_gestion_des_droits()
    {
        var html = WebUtility.HtmlDecode(await app.Client("ResponsableAtelier").GetStringAsync("/admin"));
        Assert.Contains("Inscrire un élève", html);
        Assert.DoesNotContain("Droits d'accès", html);

        var admin = WebUtility.HtmlDecode(await app.Client().GetStringAsync("/admin"));
        Assert.Contains("Droits d'accès", admin);
    }

    [Fact]
    public async Task Une_partie_met_a_jour_l_elo_et_la_presence()
    {
        var (a, b, s) = await JeuDeDonneesAsync();
        using var scope = app.Services.CreateScope();
        var eleves = app.Service<EleveService>(scope);

        var a2 = (await eleves.ObtenirAsync(a.Id))!;
        var b2 = (await eleves.ObtenirAsync(b.Id))!;
        Assert.True(a2.Elo > a.EloInitial);
        Assert.True(b2.Elo < b.EloInitial);
        Assert.Equal(1, a2.NombreParties);

        // Les deux joueurs sont marqués présents à la séance.
        var seance = await app.Service<SeanceService>(scope).ObtenirAsync(s.Id);
        Assert.Contains(seance!.Presences, p => p.EleveId == b.Id);
    }

    [Fact]
    public async Task Supprimer_une_partie_restaure_les_elo()
    {
        using var scope = app.Services.CreateScope();
        var eleves = app.Service<EleveService>(scope);
        var parties = app.Service<PartieService>(scope);

        var a = await eleves.CreerAsync("Petit", "Jade", Niveau.Sixieme, 1, Grade.Kyu(25), 2025);
        var b = await eleves.CreerAsync("Robert", "Noah", Niveau.Sixieme, 1, Grade.Kyu(25), 2025);
        var p = await parties.EnregistrerAsync(new SaisiePartie(a.Id, b.Id, ResultatPartie.VictoireBlanc, 13, 0,
            DateTime.Now, null, null), "test");
        Assert.NotEqual(a.EloInitial, (await eleves.ObtenirAsync(a.Id))!.Elo);

        await parties.SupprimerAsync(p.Id);
        var a2 = (await eleves.ObtenirAsync(a.Id))!;
        Assert.Equal(a.EloInitial, a2.Elo);
        Assert.Equal(0, a2.NombreParties);
    }

    [Fact]
    public async Task Les_identifiants_se_suivent_par_annee()
    {
        using var scope = app.Services.CreateScope();
        var eleves = app.Service<EleveService>(scope);
        var x = await eleves.CreerAsync("Un", "Élève", Niveau.Troisieme, 1, Grade.Kyu(20), 2031);
        var y = await eleves.CreerAsync("Deux", "Élève", Niveau.Troisieme, 1, Grade.Kyu(20), 2031);
        Assert.Equal("2031-001", x.Identifiant);
        Assert.Equal("2031-002", y.Identifiant);

        var trouves = await eleves.RechercherAsync(new RechercheEleves("2031-2"));
        Assert.Equal(y.Id, Assert.Single(trouves).Id);
    }

    [Fact]
    public async Task L_administrateur_initial_existe_et_ne_peut_pas_etre_retire()
    {
        using var scope = app.Services.CreateScope();
        var users = app.Service<UtilisateurService>(scope);
        var admin = Assert.Single(await users.ListerAsync(), u => u.Email == AtelierFactory.EmailAdmin);
        Assert.Equal(RoleUtilisateur.Administrateur, admin.Role);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            users.ModifierAsync(admin.Id, RoleUtilisateur.ResponsableAtelier, true, AtelierFactory.EmailAdmin));

        var r = await users.AjouterAsync("Prof.Igo@Example.org", "Prof", RoleUtilisateur.ResponsableAssociation, AtelierFactory.EmailAdmin);
        Assert.Equal("prof.igo@example.org", r.Email);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            users.AjouterAsync("prof.igo@example.org", null, RoleUtilisateur.ResponsableAtelier, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            users.AjouterAsync("pas-un-email", null, RoleUtilisateur.ResponsableAtelier, null));
    }

    [Fact]
    public async Task L_assiduite_compte_les_presences()
    {
        using var scope = app.Services.CreateScope();
        var eleves = app.Service<EleveService>(scope);
        var seances = app.Service<SeanceService>(scope);
        var e = await eleves.CreerAsync("Assidu", "Tom", Niveau.Quatrieme, 1, Grade.Kyu(20), 2040);
        var s1 = await seances.CreerAsync(new DateOnly(2040, 10, 1), null, null, null, null);
        await seances.CreerAsync(new DateOnly(2040, 10, 8), null, null, null, null);
        await seances.MarquerPresentsAsync(s1.Id, [e.Id]);

        var stats = await seances.AssiduiteAsync(new DateOnly(2040, 9, 1), new DateOnly(2040, 12, 31));
        var st = Assert.Single(stats, x => x.Eleve.Id == e.Id);
        Assert.Equal(1, st.Presences);
        Assert.Equal(2, st.Seances);
    }
}
