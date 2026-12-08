using AafjIgoAtelier.Core.Rating;
using AafjIgoAtelier.Web.Auth;
using AafjIgoAtelier.Web.Components;
using AafjIgoAtelier.Web.Data;
using AafjIgoAtelier.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;

// Application francophone : dates et nombres au format français.
var culture = new System.Globalization.CultureInfo("fr-FR");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddAtelierDatabase(config);
builder.Services.AddAtelierAuthentication(config);

// Les clés de chiffrement des cookies sont persistées pour survivre aux redémarrages.
var dossierCles = config["DataProtection:KeysDirectory"]
                  ?? Path.Combine(config["Database:DataDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "data"), "keys");
Directory.CreateDirectory(dossierCles);
builder.Services.AddDataProtection()
    .SetApplicationName("aafj-igo-atelier")
    .PersistKeysToFileSystem(new DirectoryInfo(dossierCles));

builder.Services.AddSingleton(config.GetSection("Elo").Get<EloOptions>() ?? new EloOptions());
builder.Services.AddSingleton<EloCalculateur>();
builder.Services.AddScoped<EleveService>();
builder.Services.AddScoped<SeanceService>();
builder.Services.AddScoped<PartieService>();
builder.Services.AddScoped<UtilisateurService>();

// Derrière un proxy (Fly.io, Render, Azure, Caddy, Nginx…) : respecter X-Forwarded-Proto
// pour que l'URL de retour Google soit bien en https.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

await DatabaseSetup.InitialiserAsync(app.Services, config, app.Logger);

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
if (!config.GetValue<bool>("DisableHttpsRedirection"))
    app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets().AllowAnonymous();
app.MapAtelierAuthEndpoints();
app.MapGet("/sante", () => Results.Ok("ok")).AllowAnonymous();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

/// <summary>Point d'entrée exposé pour les tests d'intégration (WebApplicationFactory).</summary>
public partial class Program;
