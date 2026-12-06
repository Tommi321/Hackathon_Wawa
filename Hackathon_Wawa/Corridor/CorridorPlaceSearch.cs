using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;

namespace Hackathon_Wawa.Api.Corridor;

public sealed class CorridorPlaceSearch(HttpClient http, IConfiguration config, IMemoryCache cache)
{
    private static readonly CorridorPoi[] WarsawStations =
    [
        new("warszawa-wschodnia", "Warszawa Wschodnia", "place", new(52.2529, 21.0529)),
        new("warszawa-centralna", "Warszawa Centralna", "place", new(52.2289, 21.0037)),
        new("warszawa-zachodnia", "Warszawa Zachodnia", "place", new(52.2202, 20.9664))
    ];

    private static bool Matches(string name, string query) =>
        CultureInfo.GetCultureInfo("pl-PL").CompareInfo.IndexOf(name, query,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    public async Task<List<CorridorPoi>> SearchAsync(string query, JsonElement pack, CancellationToken cancellationToken)
    {
        var matches = WarsawStations.Where(place => Matches(place.Name, query) &&
            CorridorMapData.Contains(pack, place.Location)).ToList();
        foreach (var layer in new[] { "poi", "map" })
        {
            foreach (var feature in pack.GetProperty(layer).GetProperty("features").EnumerateArray())
            {
                var geometry = feature.GetProperty("geometry");
                var name = feature.GetProperty("properties").GetProperty("name").GetString();
                if (geometry.GetProperty("type").GetString() != "Point" || name is null ||
                    !Matches(name, query))
                    continue;

                var location = GeoPoint.Read(geometry.GetProperty("coordinates"));
                if (CorridorMapData.Contains(pack, location))
                    matches.Add(new($"local-{matches.Count}", name, "place", location));
            }
        }

<<<<<<< HEAD
        if (matches.Any(place => place.Name.Equals(query, StringComparison.OrdinalIgnoreCase)) ||
            query.Length < 3 || !Uri.TryCreate(config["Corridor:PhotonSearchUrl"], UriKind.Absolute, out var endpoint) ||
=======
        if (query.Length < 3 || !Uri.TryCreate(config["Corridor:PhotonSearchUrl"], UriKind.Absolute, out var endpoint) ||
>>>>>>> a28e3959b574d79f1ddb1cb656207e9b83ad6137
            !(endpoint.Scheme == "https" || endpoint.Scheme == "http" && endpoint.IsLoopback))
            return matches.Take(5).ToList();

        var box = pack.GetProperty("bbox").EnumerateArray().Select(value => value.GetRawText()).ToArray();
        var cacheKey = ("photon", endpoint, query.ToUpperInvariant(), string.Join(",", box));
        if (cache.TryGetValue(cacheKey, out CorridorPoi[]? cached) && cached is not null)
            return cached.Concat(matches).Take(5).ToList();

        var url = QueryHelpers.AddQueryString(endpoint.AbsoluteUri, new Dictionary<string, string?>
        {
            ["q"] = query,
            ["limit"] = "6",
            ["bbox"] = string.Join(",", box)
        });
        var addressMatches = new List<CorridorPoi>();
        try
        {
            var response = await http.GetFromJsonAsync<JsonElement>(url, cancellationToken);
            foreach (var feature in response.GetProperty("features").EnumerateArray())
            {
                var location = GeoPoint.Read(feature.GetProperty("geometry").GetProperty("coordinates"));
                if (!CorridorMapData.Contains(pack, location))
                    continue;

                var p = feature.GetProperty("properties");
                var street = string.Join(" ", new[] { Value(p, "street"), Value(p, "housenumber") }
                    .Where(part => !string.IsNullOrWhiteSpace(part)));
                var label = string.Join(", ", new[] { Value(p, "name"), street, Value(p, "district"), Value(p, "city") }
                    .Where(part => !string.IsNullOrWhiteSpace(part)).Distinct(StringComparer.OrdinalIgnoreCase));
                if (label.Length > 0 && !addressMatches.Any(place => place.Name == label && place.Location.DistanceTo(location) < 70))
                    addressMatches.Add(new($"photon-{addressMatches.Count}", label, "place", location));
            }
            cache.Set(cacheKey, addressMatches.ToArray(), TimeSpan.FromMinutes(10));
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or KeyNotFoundException ||
                                      error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            if (matches.Count == 0)
                throw;
        }
        return addressMatches.Concat(matches).Take(5).ToList();
    }

    private static string? Value(JsonElement properties, string key) =>
        properties.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
