using System.Globalization;
using AafjIgoAtelier.Core.Langues;
using Microsoft.JSInterop;
using AafjIgoAtelier.Core.Rating;
using AafjIgoAtelier.Donnees;
using AafjIgoAtelier.Donnees.Google;
using AafjIgoAtelier.Pwa;
using AafjIgoAtelier.Pwa.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Lecture explicite de la configuration (sûre avec l'élagage du code WebAssembly).
var c = builder.Configuration;
var config = new ConfigAtelier
{
    ClientId = c["Google:ClientId"] ?? "",
    ApiKey = c["Google:ApiKey"] ?? "",
    NumeroProjet = c["Google:NumeroProjet"] ?? "",
    SpreadsheetId = c["Google:SpreadsheetId"] ?? "",
    ModeAcces = c["Google:ModeAcces"] ?? "drive.file",
    Administrateurs = c.GetSection("Acces:Administrateurs").GetChildren()
        .Select(x => x.Value).OfType<string>().ToArray(),
};
builder.Services.AddSingleton(config);

// Les appels aux API Google partent directement du navigateur (URL absolues).
builder.Services.AddSingleton(_ => new HttpClient());
builder.Services.AddSingleton<SessionGoogle>();
builder.Services.AddSingleton<IFournisseurJeton>(sp => sp.GetRequiredService<SessionGoogle>());
builder.Services.AddSingleton<ClientSheets>();
builder.Services.AddSingleton<ClientDrive>();
double Nombre(string cle, double defaut) =>
    double.TryParse(c[$"Elo:{cle}"], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : defaut;
var elo = new EloOptions();
elo.KDebutant = Nombre(nameof(elo.KDebutant), elo.KDebutant);
elo.KConfirme = Nombre(nameof(elo.KConfirme), elo.KConfirme);
elo.SeuilParties = (int)Nombre(nameof(elo.SeuilParties), elo.SeuilParties);
elo.Echelle = Nombre(nameof(elo.Echelle), elo.Echelle);
elo.PointsParPierre = Nombre(nameof(elo.PointsParPierre), elo.PointsParPierre);
elo.PoidsGoban9 = Nombre(nameof(elo.PoidsGoban9), elo.PoidsGoban9);
elo.PoidsGoban13 = Nombre(nameof(elo.PoidsGoban13), elo.PoidsGoban13);
elo.PoidsGoban19 = Nombre(nameof(elo.PoidsGoban19), elo.PoidsGoban19);
elo.EloMinimum = Nombre(nameof(elo.EloMinimum), elo.EloMinimum);
builder.Services.AddSingleton(new EloCalculateur(elo));
builder.Services.AddSingleton(sp => new ClasseurAtelier(
    sp.GetRequiredService<ClientSheets>(), config.SpreadsheetId, sp.GetRequiredService<EloCalculateur>()));
builder.Services.AddSingleton<AccesAtelier>();

var hote = builder.Build();

// Langue de l'interface (français ou japonais) : choix enregistré, sinon langue du navigateur.
// Elle fixe aussi le format des dates et des nombres.
var js = hote.Services.GetRequiredService<IJSRuntime>();
Textes.Definir(Textes.Depuis(await js.InvokeAsync<string?>("igoGoogle.langue")));
await js.InvokeVoidAsync("igoGoogle.definirLangueDocument", Textes.Code);

await hote.RunAsync();
