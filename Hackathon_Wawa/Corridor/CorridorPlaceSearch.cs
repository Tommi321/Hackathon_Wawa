using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace Hackathon_Wawa.Api.Corridor;

public sealed class CorridorPlaceSearch(HttpClient http, IConfiguration config)
{
    public async Task<List<CorridorPoi>> SearchAsync(string query, JsonElement pack, CancellationToken cancellationToken)
    {
        var matches = new List<CorridorPoi>();
        foreach (var layer in new[] { "poi", "map" })
        {
            foreach (var feature in pack.GetProperty(layer).GetProperty("features").EnumerateArray())
            {
                var geometry = feature.GetProperty("geometry");
                var name = feature.GetProperty("properties").GetProperty("name").GetString();
                if (geometry.GetProperty("type").GetString() != "Point" || name is null ||
                    CultureInfo.GetCultureInfo("pl-PL").CompareInfo.IndexOf(name, query,
                        CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) < 0)
                    continue;

                var location = GeoPoint.Read(geometry.GetProperty("coordinates"));
                if (CorridorMapData.Contains(pack, location))
                    matches.Add(new($"local-{matches.Count}", name, "place", location));
            }
        }

        if (matches.Count > 0 || !Uri.TryCreate(config["Corridor:GeocoderSearchUrl"], UriKind.Absolute, out var endpoint) ||
            !(endpoint.Scheme == "https" || endpoint.Scheme == "http" && endpoint.IsLoopback))
            return matches.Take(5).ToList();

        var box = pack.GetProperty("bbox").EnumerateArray().Select(value => value.GetRawText()).ToArray();
        var url = QueryHelpers.AddQueryString(endpoint.AbsoluteUri, new Dictionary<string, string?>
        {
            ["q"] = query,
            ["format"] = "jsonv2",
            ["limit"] = "5",
            ["bounded"] = "1",
            ["viewbox"] = string.Join(",", box[0], box[3], box[2], box[1])
        });
        var response = await http.GetFromJsonAsync<JsonElement>(url, cancellationToken);
        foreach (var item in response.EnumerateArray())
        {
            if (!double.TryParse(item.GetProperty("lat").GetString(), CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(item.GetProperty("lon").GetString(), CultureInfo.InvariantCulture, out var lon))
                continue;

            var location = new GeoPoint(lat, lon);
            if (CorridorMapData.Contains(pack, location))
                matches.Add(new($"address-{matches.Count}", item.GetProperty("display_name").GetString()!, "place", location));
        }
        return matches;
    }
}
