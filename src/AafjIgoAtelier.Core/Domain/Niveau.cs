using static AafjIgoAtelier.Core.Langues.Textes;

namespace AafjIgoAtelier.Core.Domain;

/// <summary>Niveau scolaire de l'élève (collège et lycée).</summary>
public enum Niveau
{
    Sixieme = 6,
    Cinquieme = 5,
    Quatrieme = 4,
    Troisieme = 3,
    Seconde = 2,
    Premiere = 1,
    Terminale = 0,
}

public static class NiveauExtensions
{
    /// <summary>Ordre d'affichage : de la 6e à la Terminale.</summary>
    public static readonly IReadOnlyList<Niveau> Tous =
    [
        Niveau.Sixieme, Niveau.Cinquieme, Niveau.Quatrieme, Niveau.Troisieme,
        Niveau.Seconde, Niveau.Premiere, Niveau.Terminale,
    ];

    public static string Abrege(this Niveau niveau) => niveau switch
    {
        Niveau.Sixieme => "6e",
        Niveau.Cinquieme => "5e",
        Niveau.Quatrieme => "4e",
        Niveau.Troisieme => "3e",
        Niveau.Seconde => "2de",
        Niveau.Premiere => "1re",
        Niveau.Terminale => "Tle",
        _ => niveau.ToString(),
    };

    /// <summary>Libellé du niveau dans la langue de l'interface.</summary>
    public static string Libelle(this Niveau niveau) => niveau switch
    {
        Niveau.Sixieme => T("Sixième"),
        Niveau.Cinquieme => T("Cinquième"),
        Niveau.Quatrieme => T("Quatrième"),
        Niveau.Troisieme => T("Troisième"),
        Niveau.Seconde => T("Seconde"),
        Niveau.Premiere => T("Première"),
        Niveau.Terminale => T("Terminale"),
        _ => niveau.ToString(),
    };

    /// <summary>Niveau de l'année suivante, ou null après la Terminale.</summary>
    public static Niveau? Suivant(this Niveau niveau) =>
        niveau == Niveau.Terminale ? null : (Niveau)((int)niveau - 1);

    /// <summary>Libellé de classe complet, ex. « 5e2 » ou « Tle 3 ».</summary>
    public static string Classe(this Niveau niveau, int numero) =>
        niveau is Niveau.Seconde or Niveau.Premiere or Niveau.Terminale
            ? $"{niveau.Abrege()} {numero}"
            : $"{niveau.Abrege()}{numero}";
}
