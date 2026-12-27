using static AafjIgoAtelier.Core.Langues.Textes;
using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Core.Rating;
using AafjIgoAtelier.Donnees.Google;
using static AafjIgoAtelier.Donnees.Schema;

namespace AafjIgoAtelier.Donnees;

/// <summary>
/// Les données de l'atelier, lues depuis la feuille Google et gardées en mémoire dans le navigateur.
/// <para>
/// Principes :
/// <list type="bullet">
/// <item>L'ELO n'est jamais stocké : il est recalculé en rejouant toutes les parties à chaque chargement.
/// Deux personnes peuvent donc enregistrer une partie en même temps sans rien écraser.</item>
/// <item>Toute écriture relit d'abord l'onglet concerné pour retrouver la bonne ligne,
/// puis la feuille complète est rechargée.</item>
/// </list>
/// </para>
/// </summary>
public class ClasseurAtelier(ClientSheets sheets, string spreadsheetId, EloCalculateur calculateur)
{
    private readonly SemaphoreSlim _verrou = new(1, 1);
    private Dictionary<string, ContenuOnglet> _onglets = new();
    private Dictionary<string, int> _sheetIds = new();

    public string SpreadsheetId { get; } = spreadsheetId;
    public EloCalculateur Calculateur { get; } = calculateur;

    public IReadOnlyList<Eleve> Eleves { get; private set; } = [];
    public IReadOnlyList<Seance> Seances { get; private set; } = [];
    public IReadOnlyList<Partie> Parties { get; private set; } = [];

    /// <summary>Lignes ignorées car illisibles (affichées aux administrateurs).</summary>
    public IReadOnlyList<string> Avertissements { get; private set; } = [];

    /// <summary>Onglets ou colonnes à créer avant de pouvoir utiliser la feuille.</summary>
    public IReadOnlyList<string> StructureManquante { get; private set; } = [];

    public DateTime? ChargeLe { get; private set; }
    public bool EstCharge => ChargeLe is not null;

    /// <summary>Déclenché après chaque rechargement.</summary>
    public event Action? Change;

    // =====================================================================
    // Lecture
    // =====================================================================

    public async Task ChargerAsync()
    {
        var onglets = await sheets.OngletsAsync(SpreadsheetId);
        _sheetIds = onglets.ToDictionary(o => o.Titre, o => o.SheetId, StringComparer.OrdinalIgnoreCase);

        var presents = OngletsDonnees.Where(_sheetIds.ContainsKey).ToList();
        var valeurs = presents.Count == 0 ? [] : await sheets.LirePlagesAsync(SpreadsheetId, presents.Select(p => $"{p}!A:Z"));
        _onglets = presents.Select((nom, i) => new ContenuOnglet(nom, i < valeurs.Count ? valeurs[i] : []))
            .ToDictionary(o => o.Nom, StringComparer.OrdinalIgnoreCase);

        StructureManquante = CalculerStructureManquante();
        Analyser();
        ChargeLe = DateTime.Now;
        Change?.Invoke();
    }

    /// <summary>Recharge si les données ont plus de <paramref name="ageMax"/> (modifications faites par d'autres).</summary>
    public async Task AssurerFraisAsync(TimeSpan? ageMax = null)
    {
        if (ChargeLe is null || DateTime.Now - ChargeLe > (ageMax ?? TimeSpan.FromSeconds(45)))
            await ChargerAsync();
    }

    private List<string> CalculerStructureManquante()
    {
        var manque = new List<string>();
        foreach (var nom in OngletsDonnees.Append(OngletClassement))
        {
            if (!_sheetIds.ContainsKey(nom)) { manque.Add(T("onglet « {0} »", nom)); continue; }
            if (!_onglets.TryGetValue(nom, out var o)) continue;
            manque.AddRange(EnTetes[nom].Where(c => !o.Colonnes.ContainsKey(c)).Select(c => T("colonne « {0} » ({1})", c, nom)));
        }
        return manque;
    }

    /// <summary>Crée les onglets et en-têtes manquants (nécessite le droit de modifier la feuille).</summary>
    public async Task InitialiserStructureAsync()
    {
        await _verrou.WaitAsync();
        try
        {
            var onglets = await sheets.OngletsAsync(SpreadsheetId);
            var existants = onglets.Select(o => o.Titre).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var aCreer = OngletsDonnees.Append(OngletClassement).Where(n => !existants.Contains(n)).ToList();
            if (aCreer.Count > 0) await sheets.AjouterOngletsAsync(SpreadsheetId, aCreer);

            var noms = OngletsDonnees.Append(OngletClassement).ToList();
            var lus = await sheets.LirePlagesAsync(SpreadsheetId, noms.Select(n => $"{n}!1:1"));
            var ecritures = new List<(string, IEnumerable<IEnumerable<object?>>)>();
            for (var i = 0; i < noms.Count; i++)
            {
                var entete = i < lus.Count && lus[i].Count > 0 ? lus[i][0] : [];
                var manquantes = EnTetes[noms[i]]
                    .Where(c => !entete.Any(e => string.Equals(e.Trim(), c, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                if (manquantes.Count == 0) continue;
                // Les colonnes manquantes sont ajoutées après la dernière colonne existante.
                var debut = ClientSheets.Colonne(entete.Count);
                ecritures.Add(($"{noms[i]}!{debut}1", [manquantes.Cast<object?>()]));
            }
            if (ecritures.Count > 0) await sheets.EcrirePlusieursAsync(SpreadsheetId, ecritures);
        }
        finally { _verrou.Release(); }
        await ChargerAsync();
    }

    private void Analyser()
    {
        var avert = new List<string>();

        // ---- Élèves ----
        var eleves = new Dictionary<int, Eleve>();
        foreach (var l in Onglet(OngletEleves)?.Lignes ?? [])
        {
            var ident = l[ColEleves.Identifiant];
            if (!Core.Domain.Eleve.TryParseIdentifiant(ident, out var annee, out var rang) || rang >= 1000)
            {
                avert.Add(T("Eleves, ligne {0} : identifiant « {1} » invalide (format attendu 2026-001).", l.Numero, ident));
                continue;
            }
            var id = IdEleve(annee, rang);
            if (eleves.ContainsKey(id))
            {
                avert.Add(T("Eleves, ligne {0} : identifiant {1} en double, ligne ignorée.", l.Numero, ident));
                continue;
            }
            var grade = GradeOuDefaut(l[ColEleves.Grade]);
            eleves[id] = new Eleve
            {
                Id = id,
                AnneeInscription = annee,
                RangInscription = rang,
                Nom = l[ColEleves.Nom] ?? "",
                Prenom = l[ColEleves.Prenom] ?? "",
                Niveau = LireNiveau(l[ColEleves.Niveau]) ?? Niveau.Sixieme,
                NumeroClasse = LireEntier(l[ColEleves.Classe]) ?? 1,
                EloInitial = grade.EloInitial,
                Elo = grade.EloInitial,
                Actif = LireBooleen(l[ColEleves.Actif]),
                DateInscription = LireDateHeure(l[ColEleves.Inscription]) ?? DateTime.MinValue,
                Notes = l[ColEleves.Notes],
            };
        }

        // ---- Séances ----
        var seances = new Dictionary<int, Seance>();
        foreach (var l in Onglet(OngletSeances)?.Lignes ?? [])
        {
            var id = LireEntier(l[ColSeances.Id]);
            var date = LireDate(l[ColSeances.Date]);
            if (id is null || date is null || seances.ContainsKey(id.Value))
            {
                avert.Add(T("Seances, ligne {0} : identifiant ou date manquant / en double, ligne ignorée.", l.Numero));
                continue;
            }
            seances[id.Value] = new Seance
            {
                Id = id.Value, Date = date.Value,
                Theme = l[ColSeances.Theme], Lieu = l[ColSeances.Lieu], Notes = l[ColSeances.Notes], CreePar = l[ColSeances.CreePar],
            };
        }

        // ---- Présences ----
        var vues = new HashSet<(int, int)>();
        foreach (var l in Onglet(OngletPresences)?.Lignes ?? [])
        {
            var sid = LireEntier(l[ColPresences.Seance]);
            var eid = IdEleve(l[ColPresences.Eleve]);
            if (sid is null || eid is null || !seances.TryGetValue(sid.Value, out var s) || !eleves.TryGetValue(eid.Value, out var e))
            {
                avert.Add(T("Presences, ligne {0} : séance ou élève inconnu, ligne ignorée.", l.Numero));
                continue;
            }
            if (!vues.Add((s.Id, e.Id))) continue;
            var p = new Presence { SeanceId = s.Id, Seance = s, EleveId = e.Id, Eleve = e };
            s.Presences.Add(p);
            e.Presences.Add(p);
        }

        // ---- Parties ----
        var parties = new List<Partie>();
        var idsParties = new HashSet<int>();
        foreach (var l in Onglet(OngletParties)?.Lignes ?? [])
        {
            var id = LireEntier(l[ColParties.Id]);
            var noir = IdEleve(l[ColParties.Noir]);
            var blanc = IdEleve(l[ColParties.Blanc]);
            var res = LireResultat(l[ColParties.Resultat]);
            var date = LireDateHeure(l[ColParties.Date]);
            if (id is null || !idsParties.Add(id.Value) || noir is null || blanc is null || noir == blanc
                || !eleves.ContainsKey(noir.Value) || !eleves.ContainsKey(blanc.Value) || res is null || date is null)
            {
                avert.Add(T("Parties, ligne {0} : partie incomplète ou incohérente, ignorée dans le classement.", l.Numero));
                continue;
            }
            var sid = LireEntier(l[ColParties.Seance]);
            var partie = new Partie
            {
                Id = id.Value, Date = date.Value,
                NoirId = noir.Value, Noir = eleves[noir.Value],
                BlancId = blanc.Value, Blanc = eleves[blanc.Value],
                Resultat = res.Value,
                TailleGoban = LireEntier(l[ColParties.Goban]) is 9 or 13 ? LireEntier(l[ColParties.Goban])!.Value : 19,
                Handicap = Math.Clamp(LireEntier(l[ColParties.Handicap]) ?? 0, 0, 9),
                Commentaire = l[ColParties.Commentaire],
                EnregistrePar = l[ColParties.SaisiePar],
            };
            if (sid is { } s && seances.TryGetValue(s, out var seance))
            {
                partie.SeanceId = s;
                partie.Seance = seance;
                seance.Parties.Add(partie);
            }
            parties.Add(partie);
        }

        // L'ELO de chacun est recalculé à partir de l'historique complet.
        Calculateur.Rejouer(eleves.Values, parties);

        Eleves = eleves.Values.OrderBy(e => e.Nom).ThenBy(e => e.Prenom).ToList();
        Seances = seances.Values.OrderByDescending(s => s.Date).ThenByDescending(s => s.Id).ToList();
        Parties = parties.OrderByDescending(p => p.Date).ThenByDescending(p => p.Id).ToList();
        Avertissements = avert;
    }

    private ContenuOnglet? Onglet(string nom) => _onglets.GetValueOrDefault(nom);

    // =====================================================================
    // Requêtes (en mémoire)
    // =====================================================================

    public Eleve? TrouverEleve(int id) => Eleves.FirstOrDefault(e => e.Id == id);

    public List<Eleve> RechercherEleves(RechercheEleves r)
    {
        IEnumerable<Eleve> q = Eleves;
        if (!r.InclureInactifs) q = q.Where(e => e.Actif);
        if (r.Niveau is { } n) q = q.Where(e => e.Niveau == n);
        if (r.NumeroClasse is { } c) q = q.Where(e => e.NumeroClasse == c);
        if (!string.IsNullOrWhiteSpace(r.Texte))
        {
            var t = r.Texte.Trim();
            if (Core.Domain.Eleve.TryParseIdentifiant(t, out var annee, out var rang))
                q = q.Where(e => e.AnneeInscription == annee && e.RangInscription == rang);
            else
                q = q.Where(e => Normaliser($"{e.Prenom} {e.Nom} {e.Nom} {e.Prenom}").Contains(Normaliser(t)));
        }
        return q.ToList();
    }

    public List<Eleve> ClassementActuel() =>
        Eleves.Where(e => e.Actif).OrderByDescending(e => e.Elo).ThenBy(e => e.Nom).ToList();

    public DossierEleve? Dossier(string identifiant)
    {
        if (IdEleve(identifiant) is not { } id || TrouverEleve(id) is not { } eleve) return null;

        var parties = Parties.Where(p => p.NoirId == id || p.BlancId == id).ToList(); // du plus récent au plus ancien
        int v = 0, d = 0, n = 0;
        foreach (var p in parties)
        {
            var score = p.NoirId == id ? p.ScoreNoir : 1 - p.ScoreNoir;
            if (score > 0.75) v++; else if (score < 0.25) d++; else n++;
        }
        var presences = eleve.Presences.Select(p => p.Seance!).OrderByDescending(s => s.Date).ToList();
        var debut = new DateOnly(eleve.AnneeInscription, 9, 1);
        var rang = eleve.Actif ? Eleves.Count(e => e.Actif && e.Elo > eleve.Elo) + 1 : 0;

        return new DossierEleve(eleve, presences.Count, Seances.Count(s => s.Date >= debut), v, d, n, rang,
            parties, presences.Take(40).ToList());
    }

    public List<ResumeSeance> RechercherSeances(RechercheSeances r)
    {
        IEnumerable<Seance> q = Seances;
        if (r.Du is { } du) q = q.Where(s => s.Date >= du);
        if (r.Au is { } au) q = q.Where(s => s.Date <= au);
        if (!string.IsNullOrWhiteSpace(r.Texte))
        {
            var t = Normaliser(r.Texte);
            q = q.Where(s => Normaliser($"{s.Theme} {s.Lieu} {s.Notes}").Contains(t));
        }
        return q.Select(s => new ResumeSeance(s.Id, s.Date, s.Theme, s.Lieu, s.Presences.Count, s.Parties.Count)).ToList();
    }

    public Seance? TrouverSeance(int id) => Seances.FirstOrDefault(s => s.Id == id);

    public Seance? SeanceDuJour() => Seances.FirstOrDefault(s => s.Date == DateOnly.FromDateTime(DateTime.Now));

    public List<StatPresence> Assiduite(DateOnly du, DateOnly au)
    {
        var periode = Seances.Where(s => s.Date >= du && s.Date <= au).ToList();
        return Eleves.Where(e => e.Actif)
            .Select(e => new StatPresence(e, periode.Count(s => s.Presences.Any(p => p.EleveId == e.Id)), periode.Count))
            .OrderByDescending(s => s.Presences).ThenBy(s => s.Eleve.Nom).ThenBy(s => s.Eleve.Prenom)
            .ToList();
    }

    public int ProchainRang(int annee) =>
        (Eleves.Where(e => e.AnneeInscription == annee).Select(e => (int?)e.RangInscription).Max() ?? 0) + 1;

    public ResultatElo Simuler(Eleve noir, Eleve blanc, ResultatPartie resultat, int handicap, int taille) =>
        Calculateur.Calculer(noir.Elo, noir.NombreParties, blanc.Elo, blanc.NombreParties, resultat, handicap, taille);

    /// <summary>Année scolaire (année de la rentrée de septembre).</summary>
    public static int AnneeScolaire(DateTime date) => date.Month >= 9 ? date.Year : date.Year - 1;

    private static string Normaliser(string s)
    {
        var d = s.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string(d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                                       != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
    }

    // =====================================================================
    // Écritures
    // =====================================================================

    private async Task<ContenuOnglet> RelireAsync(string onglet)
    {
        if (!_sheetIds.ContainsKey(onglet))
            throw new InvalidOperationException(T("L'onglet « {0} » n'existe pas : initialisez la feuille depuis l'administration.", onglet));
        var v = await sheets.LirePlagesAsync(SpreadsheetId, [$"{onglet}!A:Z"]);
        var contenu = new ContenuOnglet(onglet, v.Count > 0 ? v[0] : []);
        var manquantes = EnTetes[onglet].Where(c => !contenu.Colonnes.ContainsKey(c)).ToList();
        if (manquantes.Count > 0)
            throw new InvalidOperationException(
                T("Colonnes manquantes dans l'onglet « {0} » : {1}. Initialisez la feuille depuis l'administration.", onglet, string.Join(", ", manquantes)));
        return contenu;
    }

    private async Task<T> EcrireAsync<T>(Func<Task<T>> action, bool classement = false)
    {
        await _verrou.WaitAsync();
        try
        {
            T r;
            try
            {
                r = await action();
            }
            catch
            {
                // L'écriture a pu aboutir en partie : on relit la feuille avant de signaler l'erreur.
                try { await ChargerAsync(); } catch { /* l'erreur d'origine prime */ }
                throw;
            }
            await ChargerAsync();
            if (classement) await EcrireClassementSansErreurAsync();
            return r;
        }
        finally { _verrou.Release(); }
    }

    private Task EcrireAsync(Func<Task> action, bool classement = false) =>
        EcrireAsync(async () => { await action(); return true; }, classement);

    private Task EcrireCellulesAsync(ContenuOnglet c, int ligne, IReadOnlyDictionary<string, object?> valeurs) =>
        sheets.EcrirePlusieursAsync(SpreadsheetId, valeurs.Select(kv =>
            ($"{c.Nom}!{c.Lettre(kv.Key)}{ligne}", (IEnumerable<IEnumerable<object?>>)[[kv.Value]])));

    /// <summary>
    /// Ajoute une ligne dont la clé doit être unique (numéro de séance, de partie, rang d'inscription).
    /// Si quelqu'un d'autre a ajouté la même clé au même moment, la ligne la plus récente est renumérotée.
    /// </summary>
    private async Task<(int Ligne, int Cle)> AjouterAvecCleUniqueAsync(
        string onglet, string colonneCle,
        Func<ContenuOnglet, int> prochaineCle,
        Func<Ligne, int?> lireCle,
        Func<int, object> formaterCle,
        Func<int, Dictionary<string, object?>> valeurs)
    {
        var contenu = await RelireAsync(onglet);
        var cle = prochaineCle(contenu);
        var ligne = await sheets.AjouterLignesAsync(SpreadsheetId, onglet, [contenu.Construire(valeurs(cle))]);
        if (ligne <= 0) return (ligne, cle);

        for (var essai = 0; essai < 3; essai++)
        {
            contenu = await RelireAsync(onglet);
            var memes = contenu.Lignes.Where(l => lireCle(l) == cle).OrderBy(l => l.Numero).ToList();
            if (memes.Count <= 1 || memes[0].Numero == ligne) break;
            cle = prochaineCle(contenu);
            await sheets.EcrireAsync(SpreadsheetId, $"{onglet}!{contenu.Lettre(colonneCle)}{ligne}", [[formaterCle(cle)]]);
        }
        return (ligne, cle);
    }

    private static int MaxId(ContenuOnglet c, string col) =>
        c.Lignes.Select(l => LireEntier(l[col]) ?? 0).DefaultIfEmpty(0).Max();

    // ---------- Élèves ----------

    /// <summary>
    /// Inscrit un élève. Sans <paramref name="identifiantImpose"/>, l'identifiant {année}-{rang} est attribué automatiquement ;
    /// sinon l'identifiant indiqué (ex. « 2024-015 ») est utilisé tel quel, à condition d'être libre.
    /// </summary>
    public async Task<Eleve> CreerEleveAsync(string nom, string prenom, Niveau niveau, int numeroClasse, Grade gradeInitial,
        int annee, string? notes, string? identifiantImpose = null)
    {
        if (string.IsNullOrWhiteSpace(nom) || string.IsNullOrWhiteSpace(prenom))
            throw new InvalidOperationException(T("Le nom et le prénom sont obligatoires."));

        Dictionary<string, object?> Valeurs(string identifiant) => new()
        {
            [ColEleves.Identifiant] = identifiant,
            [ColEleves.Nom] = nom.Trim(),
            [ColEleves.Prenom] = prenom.Trim(),
            [ColEleves.Niveau] = niveau.Abrege(),
            [ColEleves.Classe] = numeroClasse,
            [ColEleves.Grade] = gradeInitial.ToString(),
            [ColEleves.Actif] = true,
            [ColEleves.Inscription] = DateTime.Now,
            [ColEleves.Notes] = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };

        int idCree;
        if (!string.IsNullOrWhiteSpace(identifiantImpose))
        {
            if (!Core.Domain.Eleve.TryParseIdentifiant(identifiantImpose, out var anneeImposee, out var rangImpose) || rangImpose >= 1000)
                throw new InvalidOperationException(
                    T("Identifiant « {0} » invalide : format attendu année-rang, par exemple 2024-015.", identifiantImpose.Trim()));
            var identifiant = Core.Domain.Eleve.FormatIdentifiant(anneeImposee, rangImpose);
            var id = IdEleve(anneeImposee, rangImpose);

            idCree = await EcrireAsync(async () =>
            {
                var c = await RelireAsync(OngletEleves);
                if (c.Lignes.Any(l => IdEleve(l[ColEleves.Identifiant]) == id))
                    throw new InvalidOperationException(T("L'identifiant {0} est déjà attribué à un autre élève.", identifiant));

                var ligne = await sheets.AjouterLignesAsync(SpreadsheetId, OngletEleves, [c.Construire(Valeurs(identifiant))]);

                // Inscription simultanée du même identifiant par quelqu'un d'autre : on retire la nôtre.
                c = await RelireAsync(OngletEleves);
                var memes = c.Lignes.Where(l => IdEleve(l[ColEleves.Identifiant]) == id).OrderBy(l => l.Numero).ToList();
                if (ligne > 0 && memes.Count > 1 && memes[0].Numero != ligne)
                {
                    await sheets.SupprimerLignesAsync(SpreadsheetId, [(_sheetIds[OngletEleves], ligne)]);
                    throw new InvalidOperationException(T("L'identifiant {0} vient d'être attribué par quelqu'un d'autre : choisissez-en un autre.", identifiant));
                }
                return id;
            }, classement: true);
        }
        else
        {
            idCree = await EcrireAsync(async () =>
            {
                int RangDe(Ligne l) => Core.Domain.Eleve.TryParseIdentifiant(l[ColEleves.Identifiant], out var a, out var r) && a == annee ? r : 0;

                var (_, rang) = await AjouterAvecCleUniqueAsync(OngletEleves, ColEleves.Identifiant,
                    c => c.Lignes.Select(RangDe).DefaultIfEmpty(0).Max() + 1,
                    l => RangDe(l) is var r && r > 0 ? r : null,
                    r => Core.Domain.Eleve.FormatIdentifiant(annee, r),
                    r => Valeurs(Core.Domain.Eleve.FormatIdentifiant(annee, r)));
                return IdEleve(annee, rang);
            }, classement: true);
        }
        return TrouverEleve(idCree) ?? throw new InvalidOperationException(T("Élève introuvable après l'inscription."));
    }

    /// <summary>Ce que la suppression d'un élève emporterait avec lui (affiché avant confirmation).</summary>
    public (int Parties, int Presences) ImpactSuppression(int id) =>
        (Parties.Count(p => p.NoirId == id || p.BlancId == id),
         TrouverEleve(id)?.Presences.Count ?? 0);

    /// <summary>
    /// Supprime définitivement un élève de la feuille, avec ses présences et ses parties
    /// (l'ELO de ses anciens adversaires est donc recalculé sans ces parties).
    /// </summary>
    public Task<(int Parties, int Presences)> SupprimerEleveAsync(int id) => EcrireAsync(async () =>
    {
        var ce = await RelireAsync(OngletEleves);
        var cp = await RelireAsync(OngletPresences);
        var cj = await RelireAsync(OngletParties);

        var lignesEleve = ce.Lignes.Where(l => IdEleve(l[ColEleves.Identifiant]) == id).ToList();
        if (lignesEleve.Count == 0)
            throw new InvalidOperationException(T("Élève introuvable dans la feuille (déjà supprimé ?)."));
        var presences = cp.Lignes.Where(l => IdEleve(l[ColPresences.Eleve]) == id).ToList();
        var parties = cj.Lignes.Where(l => IdEleve(l[ColParties.Noir]) == id || IdEleve(l[ColParties.Blanc]) == id).ToList();

        await sheets.SupprimerLignesAsync(SpreadsheetId,
            lignesEleve.Select(l => (_sheetIds[OngletEleves], l.Numero))
                .Concat(presences.Select(l => (_sheetIds[OngletPresences], l.Numero)))
                .Concat(parties.Select(l => (_sheetIds[OngletParties], l.Numero))));
        return (parties.Count, presences.Count);
    }, classement: true);

    private async Task<(ContenuOnglet Contenu, Ligne Ligne)> LigneEleveAsync(int id)
    {
        var c = await RelireAsync(OngletEleves);
        var l = c.Lignes.FirstOrDefault(x => IdEleve(x[ColEleves.Identifiant]) == id)
                ?? throw new InvalidOperationException(T("Élève introuvable dans la feuille (supprimé entre-temps ?)."));
        return (c, l);
    }

    public Task ModifierEleveAsync(int id, string nom, string prenom, Niveau niveau, int numeroClasse, bool actif, string? notes) =>
        EcrireAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(nom) || string.IsNullOrWhiteSpace(prenom))
                throw new InvalidOperationException(T("Le nom et le prénom sont obligatoires."));
            var (c, l) = await LigneEleveAsync(id);
            await EcrireCellulesAsync(c, l.Numero, new Dictionary<string, object?>
            {
                [ColEleves.Nom] = nom.Trim(),
                [ColEleves.Prenom] = prenom.Trim(),
                [ColEleves.Niveau] = niveau.Abrege(),
                [ColEleves.Classe] = numeroClasse,
                [ColEleves.Actif] = actif,
                [ColEleves.Notes] = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            });
        }, classement: true);

    /// <summary>Corrige le grade de départ ; l'historique est rejoué automatiquement au rechargement.</summary>
    public Task CorrigerGradeInitialAsync(int id, Grade grade) => EcrireAsync(async () =>
    {
        var (c, l) = await LigneEleveAsync(id);
        await EcrireCellulesAsync(c, l.Numero, new Dictionary<string, object?> { [ColEleves.Grade] = grade.ToString() });
    }, classement: true);

    /// <summary>Chaque élève actif monte d'un niveau ; les Terminales deviennent inactifs.</summary>
    public Task<(int Promus, int Sortants)> PasserAnneeSuivanteAsync() => EcrireAsync(async () =>
    {
        var c = await RelireAsync(OngletEleves);
        var ecritures = new List<(string, IEnumerable<IEnumerable<object?>>)>();
        int promus = 0, sortants = 0;
        foreach (var l in c.Lignes.Where(l => LireBooleen(l[ColEleves.Actif]) && IdEleve(l[ColEleves.Identifiant]) is not null))
        {
            var niveau = LireNiveau(l[ColEleves.Niveau]) ?? Niveau.Sixieme;
            if (niveau.Suivant() is { } suivant)
            {
                ecritures.Add(($"{OngletEleves}!{c.Lettre(ColEleves.Niveau)}{l.Numero}", [[suivant.Abrege()]]));
                promus++;
            }
            else
            {
                ecritures.Add(($"{OngletEleves}!{c.Lettre(ColEleves.Actif)}{l.Numero}", [[false]]));
                sortants++;
            }
        }
        if (ecritures.Count > 0) await sheets.EcrirePlusieursAsync(SpreadsheetId, ecritures);
        return (promus, sortants);
    }, classement: true);

    // ---------- Séances ----------

    public Task<int> CreerSeanceAsync(DateOnly date, string? theme, string? lieu, string? notes, string? creePar) =>
        EcrireAsync(async () => (await AjouterAvecCleUniqueAsync(OngletSeances, ColSeances.Id,
            c => MaxId(c, ColSeances.Id) + 1,
            l => LireEntier(l[ColSeances.Id]),
            id => id,
            id => new()
            {
                [ColSeances.Id] = id,
                [ColSeances.Date] = date,
                [ColSeances.Theme] = Nettoyer(theme),
                [ColSeances.Lieu] = Nettoyer(lieu),
                [ColSeances.Notes] = Nettoyer(notes),
                [ColSeances.CreePar] = creePar,
            })).Cle);

    public Task ModifierSeanceAsync(int id, DateOnly date, string? theme, string? lieu, string? notes) => EcrireAsync(async () =>
    {
        var c = await RelireAsync(OngletSeances);
        var l = c.Lignes.FirstOrDefault(x => LireEntier(x[ColSeances.Id]) == id)
                ?? throw new InvalidOperationException(T("Séance introuvable dans la feuille."));
        await EcrireCellulesAsync(c, l.Numero, new Dictionary<string, object?>
        {
            [ColSeances.Date] = date,
            [ColSeances.Theme] = Nettoyer(theme),
            [ColSeances.Lieu] = Nettoyer(lieu),
            [ColSeances.Notes] = Nettoyer(notes),
        });
    });

    /// <summary>Supprime la séance et ses présences ; les parties sont conservées, détachées de la séance.</summary>
    public Task SupprimerSeanceAsync(int id) => EcrireAsync(async () =>
    {
        var cs = await RelireAsync(OngletSeances);
        var cp = await RelireAsync(OngletPresences);
        var cj = await RelireAsync(OngletParties);

        var detacher = cj.Lignes.Where(l => LireEntier(l[ColParties.Seance]) == id).ToList();
        if (detacher.Count > 0)
            await sheets.EcrirePlusieursAsync(SpreadsheetId, detacher.Select(l =>
                ($"{OngletParties}!{cj.Lettre(ColParties.Seance)}{l.Numero}", (IEnumerable<IEnumerable<object?>>)[[null]])));

        var lignes = cs.Lignes.Where(l => LireEntier(l[ColSeances.Id]) == id).Select(l => (_sheetIds[OngletSeances], l.Numero))
            .Concat(cp.Lignes.Where(l => LireEntier(l[ColPresences.Seance]) == id).Select(l => (_sheetIds[OngletPresences], l.Numero)))
            .ToList();
        if (lignes.Count > 0) await sheets.SupprimerLignesAsync(SpreadsheetId, lignes);
    });

    public Task DefinirPresenceAsync(int seanceId, int eleveId, bool present) => EcrireAsync(async () =>
    {
        var eleve = TrouverEleve(eleveId) ?? throw new InvalidOperationException(T("Élève inconnu."));
        var c = await RelireAsync(OngletPresences);
        var lignes = c.Lignes.Where(l => LireEntier(l[ColPresences.Seance]) == seanceId && IdEleve(l[ColPresences.Eleve]) == eleveId).ToList();
        if (present && lignes.Count == 0)
            await sheets.AjouterLignesAsync(SpreadsheetId, OngletPresences, [c.Construire(new Dictionary<string, object?>
            {
                [ColPresences.Seance] = seanceId,
                [ColPresences.Eleve] = eleve.Identifiant,
                [ColPresences.Le] = DateTime.Now,
            })]);
        else if (!present && lignes.Count > 0)
            await sheets.SupprimerLignesAsync(SpreadsheetId, lignes.Select(l => (_sheetIds[OngletPresences], l.Numero)));
    });

    // ---------- Parties ----------

    /// <summary>Enregistre une partie ; les deux joueurs sont marqués présents à la séance indiquée.</summary>
    public async Task<Partie> EnregistrerPartieAsync(SaisiePartie n, string? saisiePar)
    {
        var idPartie = await EcrireAsync(async () =>
    {
        if (n.NoirId == n.BlancId) throw new InvalidOperationException(T("Choisissez deux élèves différents."));
        if (n.TailleGoban is not (9 or 13 or 19)) throw new InvalidOperationException(T("Taille de goban invalide."));
        if (n.Handicap is < 0 or > 9) throw new InvalidOperationException(T("Le handicap doit être compris entre 0 et 9."));
        var noir = TrouverEleve(n.NoirId) ?? throw new InvalidOperationException(T("Élève (Noir) inconnu."));
        var blanc = TrouverEleve(n.BlancId) ?? throw new InvalidOperationException(T("Élève (Blanc) inconnu."));

        var (_, id) = await AjouterAvecCleUniqueAsync(OngletParties, ColParties.Id,
            c => MaxId(c, ColParties.Id) + 1,
            l => LireEntier(l[ColParties.Id]),
            id => id,
            id => new()
            {
                [ColParties.Id] = id,
                [ColParties.Date] = n.Date,
                [ColParties.Noir] = noir.Identifiant,
                [ColParties.Blanc] = blanc.Identifiant,
                [ColParties.Resultat] = EcrireResultat(n.Resultat),
                [ColParties.Goban] = n.TailleGoban,
                [ColParties.Handicap] = n.Handicap,
                [ColParties.Seance] = n.SeanceId,
                [ColParties.Commentaire] = Nettoyer(n.Commentaire),
                [ColParties.SaisiePar] = saisiePar,
            });

        if (n.SeanceId is { } sid)
        {
            var cp = await RelireAsync(OngletPresences);
            var deja = cp.Lignes.Where(l => LireEntier(l[ColPresences.Seance]) == sid).Select(l => IdEleve(l[ColPresences.Eleve])).ToHashSet();
            var manquants = new[] { noir, blanc }.Where(e => !deja.Contains(e.Id)).ToList();
            if (manquants.Count > 0)
                await sheets.AjouterLignesAsync(SpreadsheetId, OngletPresences, manquants.Select(e => (IEnumerable<object?>)cp.Construire(
                    new Dictionary<string, object?>
                    {
                        [ColPresences.Seance] = sid,
                        [ColPresences.Eleve] = e.Identifiant,
                        [ColPresences.Le] = DateTime.Now,
                    })));
        }
        return id;
    }, classement: true);
        return Parties.FirstOrDefault(p => p.Id == idPartie)
               ?? throw new InvalidOperationException(T("Partie enregistrée mais illisible dans la feuille."));
    }

    /// <summary>Supprime une partie (erreur de saisie) ; les ELO sont recalculés au rechargement.</summary>
    public Task SupprimerPartieAsync(int id) => EcrireAsync(async () =>
    {
        var c = await RelireAsync(OngletParties);
        var lignes = c.Lignes.Where(l => LireEntier(l[ColParties.Id]) == id).Select(l => (_sheetIds[OngletParties], l.Numero)).ToList();
        if (lignes.Count > 0) await sheets.SupprimerLignesAsync(SpreadsheetId, lignes);
    }, classement: true);

    // ---------- Classement (reflet lisible dans la feuille) ----------

    /// <summary>Réécrit l'onglet « Classement » (ignore les erreurs : simple reflet pour les lecteurs de la feuille).</summary>
    public async Task EcrireClassementSansErreurAsync()
    {
        if (!_sheetIds.ContainsKey(OngletClassement)) return;
        try
        {
            var maintenant = DateTime.Now;
            var lignes = new List<IEnumerable<object?>> { EnTetes[OngletClassement] };
            lignes.AddRange(ClassementActuel().Select((e, i) => (IEnumerable<object?>)new object?[]
            {
                i + 1, e.Identifiant, e.NomComplet, e.Classe, e.Grade.ToString(), e.Elo, e.NombreParties, maintenant,
            }));
            await sheets.EffacerAsync(SpreadsheetId, $"{OngletClassement}!A:Z");
            await sheets.EcrireAsync(SpreadsheetId, $"{OngletClassement}!A1", lignes);
        }
        catch (Exception) { /* droits en lecture seule ou quota : sans conséquence */ }
    }

    private static string? Nettoyer(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
