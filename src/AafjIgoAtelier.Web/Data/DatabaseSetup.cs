using AafjIgoAtelier.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AafjIgoAtelier.Web.Data;

public static class DatabaseSetup
{
    /// <summary>
    /// Enregistre le DbContext. Fournisseur choisi par « Database:Provider » :
    /// « Sqlite » (défaut, fichier local) ou « Postgres ».
    /// </summary>
    public static IServiceCollection AddAtelierDatabase(this IServiceCollection services, IConfiguration config)
    {
        var provider = config["Database:Provider"] ?? "Sqlite";
        var cs = config.GetConnectionString("Atelier");

        services.AddDbContextFactory<AtelierDbContext>(options =>
        {
            if (provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(cs))
                    throw new InvalidOperationException("ConnectionStrings:Atelier est requis avec le fournisseur Postgres.");
                // Les dates sont saisies en heure locale (Europe/Paris) : on garde « timestamp without time zone ».
                AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
                options.UseNpgsql(cs);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(cs))
                {
                    var dossier = config["Database:DataDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "data");
                    Directory.CreateDirectory(dossier);
                    cs = $"Data Source={Path.Combine(dossier, "atelier.db")}";
                }
                options.UseSqlite(cs);
            }
        });
        return services;
    }

    /// <summary>Crée le schéma si besoin et garantit l'existence des administrateurs initiaux.</summary>
    public static async Task InitialiserAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        var factory = services.GetRequiredService<IDbContextFactory<AtelierDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();

        var admins = config.GetSection("Acces:AdministrateursInitiaux").Get<string[]>() ?? [];
        foreach (var brut in admins.Where(a => !string.IsNullOrWhiteSpace(a)))
        {
            var email = Utilisateur.NormaliserEmail(brut);
            var u = await db.Utilisateurs.FirstOrDefaultAsync(x => x.Email == email);
            if (u is null)
            {
                db.Utilisateurs.Add(new Utilisateur
                {
                    Email = email,
                    Role = RoleUtilisateur.Administrateur,
                    CreePar = "configuration",
                });
                logger.LogInformation("Administrateur initial ajouté : {Email}", email);
            }
            else if (u.Role != RoleUtilisateur.Administrateur || !u.Actif)
            {
                u.Role = RoleUtilisateur.Administrateur;
                u.Actif = true;
            }
        }
        await db.SaveChangesAsync();
    }
}
