using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Tarcza;
using Tarcza.Services;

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

builder.Services.AddScoped<PamiecLokalna>();
builder.Services.AddScoped<Tozsamosc>();

if (tryb == "Api")
{
    var adresApi = builder.Configuration["Dane:AdresApi"] ?? "https://localhost:7001/";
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

await builder.Build().RunAsync();
