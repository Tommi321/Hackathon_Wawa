using System.Text.Json;

namespace Hackathon_Wawa.Api.Corridor;

public sealed record GeoPoint(double Lat, double Lon)
{
    public double[] Position => [Lon, Lat];

    public static GeoPoint Read(JsonElement position) => new(position[1].GetDouble(), position[0].GetDouble());

    public double DistanceTo(GeoPoint other)
    {
        const double radians = Math.PI / 180;
        var a = Math.Pow(Math.Sin((Lat - other.Lat) * radians / 2), 2) +
                Math.Cos(Lat * radians) * Math.Cos(other.Lat * radians) *
                Math.Pow(Math.Sin((Lon - other.Lon) * radians / 2), 2);
        return 12_742_000 * Math.Asin(Math.Sqrt(Math.Clamp(a, 0, 1)));
    }
}

public sealed record CorridorPoi(string Id, string Name, string Kind, GeoPoint Location);
public sealed record WindReading(double SpeedKmh, double FromDegrees);
public sealed record HazardZone(Guid Id, string Kind, DateTime ExpiresAt, bool WindUnavailable, double[][] Ring,
    GeoPoint Location, int? ReportId = null, bool Confirmed = false);
public sealed record CorridorRoute(CorridorPoi Destination, IReadOnlyList<GeoPoint> Shape, double DistanceMeters);
