using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;

namespace Hackathon_Wawa.Api.Corridor;

public sealed class CorridorWeather(HttpClient http, IMemoryCache cache)
{
    public async Task<WindReading?> ReadAsync(GeoPoint point, CancellationToken cancellationToken)
    {
        var lat = Math.Round(point.Lat, 2);
        var lon = Math.Round(point.Lon, 2);
        var key = FormattableString.Invariant($"corridor-wind:{lat}:{lon}");
        if (cache.TryGetValue<WindReading>(key, out var cached))
            return cached;

        WindReading? result = null;
        try
        {
            var uri = FormattableString.Invariant($"/v1/forecast?latitude={lat}&longitude={lon}&current=wind_speed_10m,wind_direction_10m&wind_speed_unit=kmh&timezone=GMT");
            var response = await http.GetFromJsonAsync<Forecast>(uri, cancellationToken);
            if (response?.Current is { Speed: >= 0 and <= 200, Direction: >= 0 and <= 360 } current &&
                DateTimeOffset.TryParse(current.Time, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var timestamp) &&
                Math.Abs((DateTimeOffset.UtcNow - timestamp).TotalMinutes) <= 45)
                result = new(current.Speed!.Value, current.Direction!.Value);
        }
        catch (Exception error) when (error is HttpRequestException or System.Text.Json.JsonException ||
                                      error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
        }

        cache.Set(key, result, result is null ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(10));
        return result;
    }

    private sealed record Forecast(WeatherSample? Current);
    private sealed record WeatherSample(string? Time,
        [property: JsonPropertyName("wind_speed_10m")] double? Speed,
        [property: JsonPropertyName("wind_direction_10m")] double? Direction);
}
