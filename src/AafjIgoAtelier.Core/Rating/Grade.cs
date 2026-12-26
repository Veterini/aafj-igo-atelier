namespace AafjIgoAtelier.Core.Rating;

/// <summary>
/// Grade de go (kyu ou dan) et correspondance avec le score ELO.
/// <para>
/// Échelle inspirée de l'EGD (European Go Database) : 100 points ELO par grade,
/// 2000–2099 = 1 kyu, 2100–2199 = 1 dan, 100–199 = 20 kyu.
/// Les grades sont bornés de 30 kyu à 9 dan.
/// </para>
/// </summary>
public readonly record struct Grade : IComparable<Grade>
{
    public const int KyuMax = 30;
    public const int DanMax = 9;
    public const int PointsParGrade = 100;

    /// <summary>Kyu (true) ou dan (false).</summary>
    public bool EstKyu { get; }

    /// <summary>Valeur du grade : 30…1 pour les kyu, 1…9 pour les dan.</summary>
    public int Valeur { get; }

    private Grade(bool estKyu, int valeur)
    {
        EstKyu = estKyu;
        Valeur = valeur;
    }

    public static Grade Kyu(int k)
    {
        if (k is < 1 or > KyuMax) throw new ArgumentOutOfRangeException(nameof(k), $"Le kyu doit être entre 1 et {KyuMax}.");
        return new Grade(true, k);
    }

    public static Grade Dan(int d)
    {
        if (d is < 1 or > DanMax) throw new ArgumentOutOfRangeException(nameof(d), $"Le dan doit être entre 1 et {DanMax}.");
        return new Grade(false, d);
    }

    /// <summary>Rang linéaire : 30k = -29 … 1k = 0, 1d = 1 … 9d = 9.</summary>
    public int Rang => EstKyu ? 1 - Valeur : Valeur;

    public static Grade DepuisRang(int rang) =>
        rang >= 1 ? Dan(Math.Min(rang, DanMax)) : Kyu(Math.Min(1 - rang, KyuMax));

    /// <summary>Convertit un score ELO en grade.</summary>
    public static Grade DepuisElo(double elo)
    {
        // 2000–2099 → rang 0 (1k) ; 2100–2199 → rang 1 (1d) ; 100–199 → rang -19 (20k).
        var rang = (int)Math.Floor(elo / PointsParGrade) - 20;
        return DepuisRang(Math.Clamp(rang, 1 - KyuMax, DanMax));
    }

    /// <summary>Borne basse ELO du grade (ex. 1k → 2000).</summary>
    public double EloMin => (Rang + 20) * PointsParGrade;

    /// <summary>ELO de départ pour un élève déclaré à ce grade (milieu de la plage).</summary>
    public double EloInitial => EloMin + PointsParGrade / 2.0;

    /// <summary>Progression (0 → 1) de l'ELO à l'intérieur du grade courant.</summary>
    public static double ProgressionDansGrade(double elo)
    {
        var g = DepuisElo(elo);
        return Math.Clamp((elo - g.EloMin) / PointsParGrade, 0, 1);
    }

    /// <summary>Forme courte et invariante (« 15k », « 2d ») : c'est elle qui est enregistrée dans la feuille.</summary>
    public override string ToString() => EstKyu ? $"{Valeur}k" : $"{Valeur}d";

    /// <summary>Libellé dans la langue de l'interface : « 15 kyu » / « 15級 ».</summary>
    public string Libelle => Langues.Textes.Courante == Langues.Langue.Japonais
        ? (EstKyu ? $"{Valeur}級" : $"{Valeur}段")
        : (EstKyu ? $"{Valeur} kyu" : $"{Valeur} dan");

    /// <summary>Forme courte affichée (pastilles) : « 15k » / « 15級 ».</summary>
    public string Court => Langues.Textes.Courante == Langues.Langue.Japonais
        ? (EstKyu ? $"{Valeur}級" : $"{Valeur}段")
        : ToString();

    public static bool TryParse(string? texte, out Grade grade)
    {
        grade = default;
        if (string.IsNullOrWhiteSpace(texte)) return false;
        var t = texte.Trim().ToLowerInvariant().Replace(" ", "");
        var estKyu = t.EndsWith("kyu") || t.EndsWith('k');
        var estDan = t.EndsWith("dan") || t.EndsWith('d');
        if (!estKyu && !estDan) return false;
        var chiffres = new string(t.TakeWhile(char.IsDigit).ToArray());
        if (!int.TryParse(chiffres, out var v)) return false;
        if (estKyu && v is >= 1 and <= KyuMax) { grade = Kyu(v); return true; }
        if (estDan && v is >= 1 and <= DanMax) { grade = Dan(v); return true; }
        return false;
    }

    /// <summary>Tous les grades du plus faible (30k) au plus fort (9d).</summary>
    public static IEnumerable<Grade> Tous() =>
        Enumerable.Range(1 - KyuMax, KyuMax + DanMax).Select(DepuisRang);

    public int CompareTo(Grade other) => Rang.CompareTo(other.Rang);

    public static bool operator <(Grade a, Grade b) => a.Rang < b.Rang;
    public static bool operator >(Grade a, Grade b) => a.Rang > b.Rang;
    public static bool operator <=(Grade a, Grade b) => a.Rang <= b.Rang;
    public static bool operator >=(Grade a, Grade b) => a.Rang >= b.Rang;
}
