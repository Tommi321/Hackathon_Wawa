using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Tarcza;
using Tarcza.Services;
using Tarcza.Services.Korytarz;
using Tarcza.Services.Radar;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// ------------------------------------------------------------
// SKĄD BIORĄ SIĘ DANE?  (plik wwwroot/appsettings.json)
//   "Dane:Tryb": "Fake" – symulowany serwer w pamięci (działa od razu, bez backendu)
//   "Dane:Tryb": "Api"  – backend kolegów pod adresem "Dane:AdresApi"
// Strony korzystają tylko z IDaneService, więc przy zmianie trybu nic w nich nie zmieniasz.
// W Blazor WebAssembly "Scoped" działa jak jedna instancja na całą aplikację.
// ------------------------------------------------------------
var tryb = builder.Configuration["Dane:Tryb"] ?? "Fake";

var adresStrony = new Uri(builder.HostEnvironment.BaseAddress);
var adresApi = new Uri(adresStrony, (builder.Configuration["Dane:AdresApi"] ?? "").Trim());
if (!adresStrony.IsLoopback && adresApi.IsLoopback)
    adresApi = adresStrony;
builder.Services.AddSingleton(adresApi);
builder.Services.AddScoped<PamiecLokalna>();
builder.Services.AddScoped<Tozsamosc>();

if (tryb == "Api")
{

    builder.Services.AddScoped(_ => new HttpClient { BaseAddress = adresApi });
    builder.Services.AddScoped<IDaneService, ApiDaneService>();
}
else
{
    builder.Services.AddScoped<IDaneService, FakeDaneService>();
}

builder.Services.AddScoped<SesjaService>();
builder.Services.AddScoped<PowiadomieniaService>();
builder.Services.AddScoped<KolejkaOfflineService>();
builder.Services.AddScoped<Ocenianie>();
builder.Services.AddScoped<AlertyService>();
builder.Services.AddScoped<MediaLokalne>();

// "Bezpieczny korytarz": strefy rażenia, punkty offline i trasy ewakuacji (wwwroot/appsettings.json: "Korytarz")
builder.Services.AddScoped<PogodaService>();
builder.Services.AddScoped<PunktyOfflineService>();
builder.Services.AddScoped<KorytarzService>();

// "Radar rozchodzenia się kryzysu": korelacja zgłoszeń, stożki predykcji i wyprzedzające alerty ("Radar")
builder.Services.AddScoped<RadarService>();

await builder.Build().RunAsync();
