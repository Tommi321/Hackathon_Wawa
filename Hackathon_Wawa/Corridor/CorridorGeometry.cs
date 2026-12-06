namespace Hackathon_Wawa.Api.Corridor;

public static class CorridorGeometry
{
    private const double MetersPerDegree = 111_195;

    public static double[][] CreateBuffer(GeoPoint center, string kind, WindReading? wind)
    {
        var radius = kind switch { "chemical" => 500, "fire" => 300, "flood" => 120, _ => 50 };
        var strength = wind is null ? 0 : Math.Clamp(wind.SpeedKmh / 35, 0, 2);
        // Weather direction tells where the wind comes from. The extension points the other way.
        var bearing = ((wind?.FromDegrees ?? 0) + 180) * Math.PI / 180;
        var extension = radius * strength;
        var eastScale = MetersPerDegree * Math.Cos(center.Lat * Math.PI / 180);
        var ring = new double[49][];
        for (var index = 0; index < ring.Length - 1; index++)
        {
            var angle = index * 2 * Math.PI / (ring.Length - 1);
            var forward = extension / 2 + (radius + extension / 2) * Math.Cos(angle);
            var sideways = radius * Math.Sin(angle);
            var east = forward * Math.Sin(bearing) - sideways * Math.Cos(bearing);
            var north = forward * Math.Cos(bearing) + sideways * Math.Sin(bearing);
            ring[index] = [center.Lon + east / eastScale, center.Lat + north / MetersPerDegree];
        }

        ring[^1] = ring[0];
        return ring;
    }

    public static bool Intersects(IReadOnlyList<GeoPoint> path, double[][] ring)
    {
        for (var index = 0; index < path.Count; index++)
        {
            if (Contains(path[index], ring))
                return true;
            if (index == 0)
                continue;

            var start = path[index - 1].Position;
            var end = path[index].Position;
            for (var edge = 1; edge < ring.Length; edge++)
            {
                if (SegmentsMeet(start, end, ring[edge - 1], ring[edge]))
                    return true;
            }
        }

        return false;
    }

    public static bool Contains(GeoPoint point, double[][] ring)
    {
        var inside = false;
        var position = point.Position;
        for (var edge = 1; edge < ring.Length; edge++)
        {
            var a = ring[edge - 1];
            var b = ring[edge];
            if (OnSegment(a, b, position))
                return true;

            if ((a[1] > point.Lat) != (b[1] > point.Lat) &&
                point.Lon < (b[0] - a[0]) * (point.Lat - a[1]) / (b[1] - a[1]) + a[0])
                inside = !inside;
        }
        return inside;
    }

    private static double Cross(double[] a, double[] b, double[] p) =>
        (b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0]);

    private static bool OnSegment(double[] a, double[] b, double[] p)
    {
        const double epsilon = 1e-10;
        return Math.Abs(Cross(a, b, p)) <= epsilon &&
            p[0] >= Math.Min(a[0], b[0]) - epsilon && p[0] <= Math.Max(a[0], b[0]) + epsilon &&
            p[1] >= Math.Min(a[1], b[1]) - epsilon && p[1] <= Math.Max(a[1], b[1]) + epsilon;
    }

    private static bool SegmentsMeet(double[] a, double[] b, double[] c, double[] d) =>
        OnSegment(a, b, c) || OnSegment(a, b, d) || OnSegment(c, d, a) || OnSegment(c, d, b) ||
        (Cross(a, b, c) > 0) != (Cross(a, b, d) > 0) &&
        (Cross(c, d, a) > 0) != (Cross(c, d, b) > 0);
}
