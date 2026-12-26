using System.Globalization;

namespace AafjIgoAtelier.Core.Langues;

public enum Langue
{
    Francais,
    Japonais,
}

/// <summary>
/// Traduction de l'interface (français / japonais).
/// <para>
/// Le texte français sert de clé : <c>T("Séances")</c> renvoie « セッション » en japonais.
/// Une clé sans traduction s'affiche en français (un test vérifie qu'il n'en manque aucune).
/// Les textes peuvent contenir des paramètres : <c>T("{0} élève(s)", n)</c>.
/// </para>
/// <para>
/// Une seule langue est active à la fois : l'application tourne dans le navigateur d'un seul utilisateur.
/// </para>
/// </summary>
public static partial class Textes
{
    public static Langue Courante { get; private set; } = Langue.Francais;

    public static CultureInfo Culture => Courante == Langue.Japonais ? new CultureInfo("ja-JP") : new CultureInfo("fr-FR");

    /// <summary>Code court de la langue (« fr », « ja »), aussi utilisé pour l'attribut lang de la page.</summary>
    public static string Code => Courante == Langue.Japonais ? "ja" : "fr";

    /// <summary>Change la langue de l'interface, ainsi que le format des dates et des nombres.</summary>
    public static void Definir(Langue langue)
    {
        Courante = langue;
        var c = Culture;
        CultureInfo.DefaultThreadCurrentCulture = c;
        CultureInfo.DefaultThreadCurrentUICulture = c;
        CultureInfo.CurrentCulture = c;
        CultureInfo.CurrentUICulture = c;
    }

    /// <summary>« ja », « ja-JP » → japonais ; tout le reste → français.</summary>
    public static Langue Depuis(string? code) =>
        code is not null && code.Trim().StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? Langue.Japonais : Langue.Francais;

    /// <summary>Texte traduit dans la langue courante.</summary>
    public static string T(string francais)
    {
        if (Courante == Langue.Japonais && Japonais.TryGetValue(francais, out var ja)) return ja;
        return francais;
    }

    /// <summary>Texte traduit avec paramètres (<c>{0}</c>, <c>{1}</c>…).</summary>
    public static string T(string francais, params object?[] valeurs) =>
        string.Format(Culture, T(francais), valeurs);

    /// <summary>Choix selon la langue, pour les rares cas où une phrase se construit différemment.</summary>
    public static string Selon(string francais, string japonais) => Courante == Langue.Japonais ? japonais : francais;

    /// <summary>Nombre de clés traduites (utile aux tests).</summary>
    public static IReadOnlyCollection<string> ClesTraduites => Japonais.Keys;
}
