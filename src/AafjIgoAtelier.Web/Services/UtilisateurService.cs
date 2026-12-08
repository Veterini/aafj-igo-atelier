using System.Net.Mail;
using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AafjIgoAtelier.Web.Services;

/// <summary>Gestion des comptes Google autorisés (droits d'accès).</summary>
public class UtilisateurService(IDbContextFactory<AtelierDbContext> factory)
{
    public async Task<List<Utilisateur>> ListerAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Utilisateurs.AsNoTracking()
            .OrderByDescending(u => u.Actif).ThenByDescending(u => u.Role).ThenBy(u => u.Email)
            .ToListAsync();
    }

    public async Task<Utilisateur> AjouterAsync(string email, string? nom, RoleUtilisateur role, string? creePar)
    {
        if (!MailAddress.TryCreate(email?.Trim(), out _))
            throw new InvalidOperationException("Adresse e-mail invalide.");
        var norm = Utilisateur.NormaliserEmail(email!);

        await using var db = await factory.CreateDbContextAsync();
        var existant = await db.Utilisateurs.FirstOrDefaultAsync(u => u.Email == norm);
        if (existant is not null)
        {
            if (existant.Actif) throw new InvalidOperationException("Ce compte a déjà accès à l'application.");
            existant.Actif = true;
            existant.Role = role;
            existant.NomAffiche = string.IsNullOrWhiteSpace(nom) ? existant.NomAffiche : nom.Trim();
            await db.SaveChangesAsync();
            return existant;
        }

        var u = new Utilisateur
        {
            Email = norm,
            NomAffiche = string.IsNullOrWhiteSpace(nom) ? null : nom.Trim(),
            Role = role,
            CreePar = creePar,
        };
        db.Utilisateurs.Add(u);
        await db.SaveChangesAsync();
        return u;
    }

    public async Task ModifierAsync(int id, RoleUtilisateur role, bool actif, string? emailCourant)
    {
        await using var db = await factory.CreateDbContextAsync();
        var u = await db.Utilisateurs.FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new InvalidOperationException("Compte introuvable.");

        var perdAdmin = u.Role == RoleUtilisateur.Administrateur && (role != RoleUtilisateur.Administrateur || !actif);
        if (perdAdmin)
        {
            if (string.Equals(u.Email, emailCourant, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Vous ne pouvez pas retirer vos propres droits d'administrateur.");
            var autresAdmins = await db.Utilisateurs.CountAsync(x =>
                x.Id != id && x.Actif && x.Role == RoleUtilisateur.Administrateur);
            if (autresAdmins == 0)
                throw new InvalidOperationException("Il doit rester au moins un administrateur actif.");
        }

        u.Role = role;
        u.Actif = actif;
        await db.SaveChangesAsync();
    }
}
