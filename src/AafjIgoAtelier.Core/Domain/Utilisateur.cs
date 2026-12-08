namespace AafjIgoAtelier.Core.Domain;

public enum RoleUtilisateur
{
    /// <summary>Responsable de l'atelier Igo.</summary>
    ResponsableAtelier = 1,

    /// <summary>Responsable de l'association AAFJ.</summary>
    ResponsableAssociation = 2,

    /// <summary>Administrateur : gère aussi les droits d'accès.</summary>
    Administrateur = 3,
}

/// <summary>Compte Google autorisé à se connecter à l'application.</summary>
public class Utilisateur
{
    public int Id { get; set; }

    /// <summary>Adresse e-mail Google (stockée en minuscules).</summary>
    public string Email { get; set; } = "";

    public string? NomAffiche { get; set; }
    public RoleUtilisateur Role { get; set; } = RoleUtilisateur.ResponsableAtelier;
    public bool Actif { get; set; } = true;

    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime? DerniereConnexion { get; set; }

    public static string NormaliserEmail(string email) => email.Trim().ToLowerInvariant();
}

public static class RoleExtensions
{
    public static string Libelle(this RoleUtilisateur role) => role switch
    {
        RoleUtilisateur.ResponsableAtelier => "Responsable atelier",
        RoleUtilisateur.ResponsableAssociation => "Responsable AAFJ",
        RoleUtilisateur.Administrateur => "Administrateur",
        _ => role.ToString(),
    };
}
