using System.Security.Claims;
using AafjIgoAtelier.Core.Domain;
using AafjIgoAtelier.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.EntityFrameworkCore;

namespace AafjIgoAtelier.Web.Auth;

public static class Politiques
{
    /// <summary>Tout responsable autorisé (atelier, AAFJ ou administrateur).</summary>
    public const string Responsable = "Responsable";

    /// <summary>Administrateur uniquement (gestion des droits d'accès).</summary>
    public const string Administrateur = "Administrateur";
}

public static class AuthSetup
{
    private const string ClaimVerification = "aafj:verifie";

    /// <summary>
    /// Connexion exclusivement par compte Google. Seules les adresses présentes et actives
    /// dans la table des utilisateurs (gérée depuis la page d'administration) sont admises.
    /// </summary>
    public static IServiceCollection AddAtelierAuthentication(this IServiceCollection services, IConfiguration config)
    {
        services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            })
            .AddCookie(options =>
            {
                options.LoginPath = "/connexion";
                options.LogoutPath = "/auth/deconnexion";
                options.AccessDeniedPath = "/acces-refuse";
                options.ExpireTimeSpan = TimeSpan.FromDays(14);
                options.SlidingExpiration = true;
                options.Cookie.Name = "aafj.igo.auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.Events.OnValidatePrincipal = ReverifierAsync;
            })
            .AddGoogle(options =>
            {
                options.ClientId = config["Authentication:Google:ClientId"] ?? "non-configure";
                options.ClientSecret = config["Authentication:Google:ClientSecret"] ?? "non-configure";
                options.CallbackPath = "/signin-google";
                options.Scope.Add("email");
                options.Scope.Add("profile");
                options.ClaimActions.MapJsonKey("email_verified", "verified_email");
                options.ClaimActions.MapJsonKey("urn:google:email_verified", "email_verified");
                options.Events.OnTicketReceived = ControlerAccesAsync;
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Politiques.Responsable, p => p.RequireAuthenticatedUser().RequireRole(
                nameof(RoleUtilisateur.ResponsableAtelier),
                nameof(RoleUtilisateur.ResponsableAssociation),
                nameof(RoleUtilisateur.Administrateur)))
            .AddPolicy(Politiques.Administrateur, p => p.RequireAuthenticatedUser()
                .RequireRole(nameof(RoleUtilisateur.Administrateur)));

        services.AddCascadingAuthenticationState();
        return services;
    }

    /// <summary>Après le retour de Google : refuse les comptes non autorisés et ajoute le rôle.</summary>
    private static async Task ControlerAccesAsync(TicketReceivedContext context)
    {
        var principal = context.Principal!;
        var email = principal.FindFirstValue(ClaimTypes.Email);
        var verifie = principal.FindFirstValue("email_verified") ?? principal.FindFirstValue("urn:google:email_verified");

        var factory = context.HttpContext.RequestServices.GetRequiredService<IDbContextFactory<AtelierDbContext>>();
        await using var db = await factory.CreateDbContextAsync();

        var norm = email is null ? null : Utilisateur.NormaliserEmail(email);
        var utilisateur = norm is null ? null : await db.Utilisateurs.FirstOrDefaultAsync(u => u.Email == norm && u.Actif);

        if (utilisateur is null || string.Equals(verifie, "false", StringComparison.OrdinalIgnoreCase))
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Auth");
            logger.LogWarning("Connexion refusée pour {Email}", email ?? "(inconnu)");
            context.Response.Redirect("/acces-refuse?email=" + Uri.EscapeDataString(email ?? ""));
            context.HandleResponse();
            return;
        }

        utilisateur.DerniereConnexion = DateTime.UtcNow;
        if (string.IsNullOrWhiteSpace(utilisateur.NomAffiche))
            utilisateur.NomAffiche = principal.FindFirstValue(ClaimTypes.Name);
        await db.SaveChangesAsync();

        var identite = (ClaimsIdentity)principal.Identity!;
        identite.AddClaim(new Claim(ClaimTypes.Role, utilisateur.Role.ToString()));
        identite.AddClaim(new Claim(ClaimVerification, DateTime.UtcNow.ToString("O")));
    }

    /// <summary>
    /// À chaque requête (au plus toutes les 5 minutes), vérifie que le compte est toujours autorisé
    /// et que son rôle n'a pas changé : une révocation depuis l'administration prend effet rapidement.
    /// </summary>
    private static async Task ReverifierAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        if (principal?.Identity is not ClaimsIdentity identite) return;

        var derniere = principal.FindFirstValue(ClaimVerification);
        if (DateTime.TryParse(derniere, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d)
            && DateTime.UtcNow - d < TimeSpan.FromMinutes(5))
            return;

        var email = principal.FindFirstValue(ClaimTypes.Email);
        var factory = context.HttpContext.RequestServices.GetRequiredService<IDbContextFactory<AtelierDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        var norm = email is null ? "" : Utilisateur.NormaliserEmail(email);
        var u = await db.Utilisateurs.AsNoTracking().FirstOrDefaultAsync(x => x.Email == norm && x.Actif);

        if (u is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        foreach (var c in identite.FindAll(c => c.Type is ClaimTypes.Role or ClaimVerification).ToList())
            identite.RemoveClaim(c);
        identite.AddClaim(new Claim(ClaimTypes.Role, u.Role.ToString()));
        identite.AddClaim(new Claim(ClaimVerification, DateTime.UtcNow.ToString("O")));
        context.ReplacePrincipal(new ClaimsPrincipal(identite));
        context.ShouldRenew = true;
    }

    public static IEndpointRouteBuilder MapAtelierAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/auth/google", (string? returnUrl) =>
        {
            var cible = !string.IsNullOrEmpty(returnUrl) && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//")
                ? returnUrl
                : "/";
            return Results.Challenge(new AuthenticationProperties { RedirectUri = cible },
                [GoogleDefaults.AuthenticationScheme]);
        }).AllowAnonymous();

        app.MapPost("/auth/deconnexion", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.LocalRedirect("/connexion");
        }).RequireAuthorization();

        return app;
    }
}

public static class ClaimsPrincipalExtensions
{
    public static string? Email(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.Email);

    public static string NomAffiche(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.GivenName) ?? user.FindFirstValue(ClaimTypes.Name) ?? user.Email() ?? "?";

    public static bool EstAdministrateur(this ClaimsPrincipal user) =>
        user.IsInRole(nameof(RoleUtilisateur.Administrateur));
}
