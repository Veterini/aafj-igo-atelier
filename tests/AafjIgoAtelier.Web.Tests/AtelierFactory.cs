using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AafjIgoAtelier.Web.Tests;

/// <summary>
/// Application complète sur une base SQLite temporaire. L'authentification Google est remplacée
/// par un schéma de test piloté par l'en-tête « X-Test-Role » (absent = administrateur, « anonyme » = non connecté).
/// </summary>
public class AtelierFactory : WebApplicationFactory<Program>
{
    public const string EmailAdmin = "veterini@gmail.com";
    private readonly string _dossier = Path.Combine(Path.GetTempPath(), "aafj-tests-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Database:DataDirectory", _dossier);
        builder.UseSetting("DisableHttpsRedirection", "true");
        builder.UseSetting("Authentication:Google:ClientId", "test");
        builder.UseSetting("Authentication:Google:ClientSecret", "test");

        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.Schema, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultScheme = TestAuthHandler.Schema;
                o.DefaultAuthenticateScheme = TestAuthHandler.Schema;
                o.DefaultChallengeScheme = TestAuthHandler.Schema;
            });
        });
    }

    public HttpClient Client(string? role = null)
    {
        var c = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (role is not null) c.DefaultRequestHeaders.Add("X-Test-Role", role);
        return c;
    }

    public T Service<T>(IServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(_dossier, true); } catch { /* fichiers SQLite parfois encore ouverts */ }
    }
}

public class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Schema = "Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var role = Request.Headers["X-Test-Role"].FirstOrDefault() ?? "Administrateur";
        if (role == "anonyme") return Task.FromResult(AuthenticateResult.NoResult());

        var email = role == "Administrateur" ? AtelierFactory.EmailAdmin : "responsable@example.org";
        var identite = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Email, email),
            new Claim(ClaimTypes.Name, "Testeur"),
            new Claim(ClaimTypes.Role, role),
        ], Schema);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identite), Schema)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = 302;
        Response.Headers.Location = "/connexion";
        return Task.CompletedTask;
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = 403;
        return Task.CompletedTask;
    }
}
