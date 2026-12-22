using System.Globalization;
using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Core.Rating;

namespace AafjIgoAtelier.Donnees;

/// <summary>
/// Structure de la feuille Google : un onglet par table, la première ligne contient les en-têtes.
/// Les colonnes sont retrouvées par leur en-tête : on peut les réordonner ou en ajouter dans la feuille.
/// </summary>
public static class Schema
{
    public const string OngletEleves = "Eleves";
    public const string OngletSeances = "Seances";
    public const string OngletPresences = "Presences";
    public const string OngletParties = "Parties";
    public const string OngletClassement = "Classement";

    public static class ColEleves
    {
        public const string Identifiant = "Identifiant", Nom = "Nom", Prenom = "Prénom", Niveau = "Niveau",
            Classe = "N° classe", Grade = "Grade de départ", Actif = "Actif", Inscription = "Inscrit le", Notes = "Notes";
    }

    public static class ColSeances
    {
        public const string Id = "Id", Date = "Date", Theme = "Thème", Lieu = "Lieu", Notes = "Notes", CreePar = "Créée par";
    }

    public static class ColPresences
    {
        public const string Seance = "Séance", Eleve = "Élève", Le = "Enregistrée le";
    }

    public static class ColParties
    {
        public const string Id = "Id", Date = "Date", Noir = "Noir", Blanc = "Blanc", Resultat = "Résultat",
            Goban = "Goban", Handicap = "Handicap", Seance = "Séance", Commentaire = "Commentaire", SaisiePar = "Saisie par";
    }

    public static readonly IReadOnlyDictionary<string, string[]> EnTetes = new Dictionary<string, string[]>
    {
        [OngletEleves] = [ColEleves.Identifiant, ColEleves.Nom, ColEleves.Prenom, ColEleves.Niveau, ColEleves.Classe,
                    ColEleves.Grade, ColEleves.Actif, ColEleves.Inscription, ColEleves.Notes],
        [OngletSeances] = [ColSeances.Id, ColSeances.Date, ColSeances.Theme, ColSeances.Lieu, ColSeances.Notes, ColSeances.CreePar],
        [OngletPresences] = [ColPresences.Seance, ColPresences.Eleve, ColPresences.Le],
        [OngletParties] = [ColParties.Id, ColParties.Date, ColParties.Noir, ColParties.Blanc, ColParties.Resultat,
                     ColParties.Goban, ColParties.Handicap, ColParties.Seance, ColParties.Commentaire, ColParties.SaisiePar],
        [OngletClassement] = ["Rang", "Identifiant", "Élève", "Classe", "Grade", "ELO", "Parties", "Mis à jour le"],
    };

    /// <summary>Onglets de données (le classement est un simple reflet recalculé par l'application).</summary>
    public static readonly string[] OngletsDonnees = [OngletEleves, OngletSeances, OngletPresences, OngletParties];

    // ---------- Conversions texte ↔ valeurs ----------

    private static readonly string[] FormatsDate = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "yyyy/MM/dd"];
    private static readonly string[] FormatsDateHeure =
        ["yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm", "dd/MM/yyyy HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss"];

    public static DateOnly? LireDate(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (DateOnly.TryParseExact(s.Trim(), FormatsDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        return LireDateHeure(s) is { } dt ? DateOnly.FromDateTime(dt) : null;
    }

    public static DateTime? LireDateHeure(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        if (DateTime.TryParseExact(t, FormatsDateHeure, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) return dt;
        if (DateOnly.TryParseExact(t, FormatsDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return d.ToDateTime(new TimeOnly(12, 0));
        return null;
    }

    public static int? LireEntier(string? s) =>
        int.TryParse(s?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

    public static bool LireBooleen(string? s, bool defaut = true) => s?.Trim().ToLowerInvariant() switch
    {
        null or "" => defaut,
        "oui" or "o" or "true" or "vrai" or "1" or "x" or "yes" => true,
        _ => false,
    };

    public static Niveau? LireNiveau(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim().ToLowerInvariant().Replace("è", "e").Replace("é", "e").Replace("ème", "e");
        foreach (var n in NiveauExtensions.Tous)
        {
            if (t == n.Abrege().ToLowerInvariant() || t == n.ToString().ToLowerInvariant()
                || t == n.Libelle().ToLowerInvariant().Replace("è", "e").Replace("é", "e"))
                return n;
        }
        return t switch
        {
            "6eme" or "6" => Niveau.Sixieme,
            "5eme" or "5" => Niveau.Cinquieme,
            "4eme" or "4" => Niveau.Quatrieme,
            "3eme" or "3" => Niveau.Troisieme,
            "2nde" or "2de" or "2" => Niveau.Seconde,
            "1ere" or "1re" or "1" => Niveau.Premiere,
            "terminale" or "tle" or "term" => Niveau.Terminale,
            _ => null,
        };
    }

    public static string EcrireResultat(ResultatPartie r) => r switch
    {
        ResultatPartie.VictoireNoir => "Noir",
        ResultatPartie.VictoireBlanc => "Blanc",
        _ => "Nulle",
    };

    public static ResultatPartie? LireResultat(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "noir" or "n" or "b+" or "victoirenoir" => ResultatPartie.VictoireNoir,
        "blanc" or "w" or "w+" or "victoireblanc" => ResultatPartie.VictoireBlanc,
        "nulle" or "jigo" or "=" => ResultatPartie.Nulle,
        _ => null,
    };

    /// <summary>Identifiant numérique interne d'un élève : 2026-007 → 2026007.</summary>
    public static int IdEleve(int annee, int rang) => annee * 1000 + rang;

    public static int? IdEleve(string? identifiant) =>
        Eleve.TryParseIdentifiant(identifiant, out var a, out var r) && r < 1000 ? IdEleve(a, r) : null;

    public static Grade GradeOuDefaut(string? s) => Grade.TryParse(s, out var g) ? g : Grade.Kyu(25);
}

/// <summary>Accès à une ligne de feuille par nom de colonne.</summary>
public sealed class Ligne(IReadOnlyDictionary<string, int> colonnes, IReadOnlyList<string> cellules, int numero)
{
    /// <summary>Numéro de ligne dans la feuille (1 = en-têtes).</summary>
    public int Numero { get; } = numero;

    public string? this[string colonne] =>
        colonnes.TryGetValue(colonne, out var i) && i < cellules.Count && !string.IsNullOrWhiteSpace(cellules[i])
            ? cellules[i].Trim()
            : null;

    public bool EstVide => cellules.All(string.IsNullOrWhiteSpace);
}

/// <summary>Contenu lu d'un onglet : en-têtes + lignes non vides.</summary>
public sealed class ContenuOnglet
{
    public string Nom { get; }
    public IReadOnlyDictionary<string, int> Colonnes { get; }
    public IReadOnlyList<Ligne> Lignes { get; }

    public ContenuOnglet(string nom, IReadOnlyList<List<string>> valeurs)
    {
        Nom = nom;
        var entetes = valeurs.Count > 0 ? valeurs[0] : [];
        var cols = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < entetes.Count; i++)
            if (!string.IsNullOrWhiteSpace(entetes[i])) cols.TryAdd(entetes[i].Trim(), i);
        Colonnes = cols;
        Lignes = valeurs.Skip(1).Select((v, i) => new Ligne(cols, v, i + 2)).Where(l => !l.EstVide).ToList();
    }

    /// <summary>Lettre de colonne d'un en-tête (null si la colonne n'existe pas).</summary>
    public string? Lettre(string colonne) =>
        Colonnes.TryGetValue(colonne, out var i) ? Google.ClientSheets.Colonne(i) : null;

    /// <summary>Construit une ligne à écrire dans l'ordre des colonnes réelles de l'onglet.</summary>
    public object?[] Construire(IReadOnlyDictionary<string, object?> valeurs)
    {
        var taille = Colonnes.Count == 0 ? 0 : Colonnes.Values.Max() + 1;
        var ligne = new object?[taille];
        foreach (var (col, v) in valeurs)
            if (Colonnes.TryGetValue(col, out var i)) ligne[i] = v;
        return ligne;
    }
}
