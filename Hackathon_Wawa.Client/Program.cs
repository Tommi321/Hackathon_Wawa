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

// Aplikacja na telefonie: API serwuje opublikowanego klienta (Pwa:WebRoot), a telefon wchodzi np. przez
// Tailscale (https://komputer.<tailnet>.ts.net). "localhost" z konfiguracji oznaczałby wtedy sam telefon,
// więc API wołamy pod adresem strony (to samo źródło – bez CORS). Lokalnie (localhost) nic się nie zmienia.
var adresStrony = new Uri(builder.HostEnvironment.BaseAddress);
foreach (var klucz in new[] { "Dane:AdresApi", "Korytarz:AdresApi" })
{
    if (!adresStrony.IsLoopback
        && Uri.TryCreate(builder.Configuration[klucz], UriKind.Absolute, out var adres) && adres.IsLoopback)
        builder.Configuration[klucz] = adresStrony.GetLeftPart(UriPartial.Authority) + "/";
}

builder.Services.AddScoped<PamiecLokalna>();
builder.Services.AddScoped<Tozsamosc>();

if (tryb == "Api")
{
    var adresApi = builder.Configuration["Dane:AdresApi"] ?? builder.HostEnvironment.BaseAddress;
    builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(adresApi) });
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
