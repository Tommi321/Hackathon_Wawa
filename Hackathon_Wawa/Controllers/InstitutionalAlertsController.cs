using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace Hackathon_Wawa.Api.Controllers;

[ApiController]
[Route("api/komunikaty")]
public sealed class InstitutionalAlertsController(IHttpClientFactory clients, IMemoryCache cache) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue("imgw-warsaw", out Feed? existing) && existing is not null)
            return Ok(existing);

        try
        {
            using var http = clients.CreateClient("IMGW");
            var document = await http.GetFromJsonAsync<JsonElement>("api/data/warningsmeteo", cancellationToken);
            var active = document.EnumerateArray()
                .Where(warning => warning.GetProperty("teryt").EnumerateArray().Any(code => code.GetString() == "1465"))
                .Select(warning => new Warning(
                    Text(warning, "nazwa_zdarzenia"), Text(warning, "stopien"),
                    LocalTime(warning, "obowiazuje_od"), LocalTime(warning, "obowiazuje_do"),
                    LocalTime(warning, "opublikowano"), Text(warning, "tresc")))
                .Where(warning => warning.ValidUntil > DateTimeOffset.UtcNow)
                .OrderBy(item => item.ValidFrom).ToArray();
            var feed = new Feed(DateTimeOffset.UtcNow, active);
            cache.Set("imgw-warsaw", feed, TimeSpan.FromMinutes(3));
            return Ok(feed);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or KeyNotFoundException or
                                      FormatException or InvalidOperationException ||
                                      error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return StatusCode(503, new { message = "Nie udało się odczytać bieżących ostrzeżeń IMGW." });
        }
    }

    private static string Text(JsonElement element, string key) => element.GetProperty(key).GetString() ?? "";

    private static DateTimeOffset LocalTime(JsonElement element, string key)
    {
        var clock = DateTime.ParseExact(Text(element, key), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
        return new DateTimeOffset(clock, zone.GetUtcOffset(clock));
    }

    private sealed record Feed(DateTimeOffset RetrievedAt, Warning[] Warnings);
    private sealed record Warning(string Title, string Level, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
        DateTimeOffset PublishedAt, string Description);
}
