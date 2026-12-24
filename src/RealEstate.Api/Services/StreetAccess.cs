using RealEstate.Api.Extensions;

namespace RealEstate.Api.Services;

// One OpenStreetMap street near a lot, with its node-by-node shape.
public record Street(string Highway, string? Access, IReadOnlyList<(double Lat, double Lng)> Points);

public record StreetAccessResult(bool? IsDeadEnd);

// Is the street in front of a lot closed to through traffic? Its segment is "closed" when, without
// it, either of its two ends can no longer get out of the neighborhood (reach a point farther than
// ExitRadiusMeters). That covers a plain dead end, a cul-de-sac with a turning loop and a whole
// private street network hanging from a single entrance.
public static class StreetAccess
{
    public const int ExitRadiusMeters = 350;
    // Farther than this from any street, there's no telling which one the lot faces.
    private const int FrontageMaxMeters = 60;

    // Driveways and parking aisles are never "the lot's street".
    private static bool CanBeFrontage(Street s) => s.Highway != "service";
    // A private street can be the frontage, but it's no way through for anyone else.
    private static bool IsPublic(Street s) => s.Access is not ("private" or "no");

    // Null when no street is close enough to judge.
    public static bool? IsDeadEnd(IReadOnlyList<Street> streets, double lat, double lng)
    {
        Street? frontage = null;
        var segment = 0;
        var nearest = (double)FrontageMaxMeters;
        foreach (var street in streets.Where(CanBeFrontage))
        {
            for (var i = 1; i < street.Points.Count; i++)
            {
                var distance = DistanceToSegment(lat, lng, street.Points[i - 1], street.Points[i]);
                if (distance <= nearest) (frontage, segment, nearest) = (street, i, distance);
            }
        }
        if (frontage is null) return null;

        var (from, to) = (frontage.Points[segment - 1], frontage.Points[segment]);
        var links = new Dictionary<(double, double), List<(double Lat, double Lng)>>();
        foreach (var street in streets.Where(s => IsPublic(s) || s == frontage))
        {
            for (var i = 1; i < street.Points.Count; i++)
            {
                if (street == frontage && i == segment) continue;
                Link(street.Points[i - 1], street.Points[i]);
                Link(street.Points[i], street.Points[i - 1]);
            }
        }

        return !CanLeave(from) || !CanLeave(to);

        void Link((double Lat, double Lng) a, (double Lat, double Lng) b)
        {
            if (!links.TryGetValue(a, out var list)) links[a] = list = new();
            list.Add(b);
        }

        bool CanLeave((double Lat, double Lng) start)
        {
            var seen = new HashSet<(double, double)> { start };
            var pending = new Stack<(double Lat, double Lng)>();
            pending.Push(start);
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                if (GeoFactory.DistanceMeters(lat, lng, node.Lat, node.Lng) > ExitRadiusMeters) return true;
                if (!links.TryGetValue(node, out var next)) continue;
                foreach (var n in next)
                    if (seen.Add(n)) pending.Push(n);
            }
            return false;
        }
    }

    // Flat-earth projection around the point: exact enough over a few dozen meters.
    private static double DistanceToSegment(double lat, double lng, (double Lat, double Lng) a, (double Lat, double Lng) b)
    {
        const double MetersPerDegree = 111_320;
        var lngScale = MetersPerDegree * Math.Cos(lat * Math.PI / 180);
        double ax = (a.Lng - lng) * lngScale, ay = (a.Lat - lat) * MetersPerDegree;
        double dx = (b.Lng - a.Lng) * lngScale, dy = (b.Lat - a.Lat) * MetersPerDegree;
        var length = dx * dx + dy * dy;
        var t = length == 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / length, 0, 1);
        return Math.Sqrt(Math.Pow(ax + t * dx, 2) + Math.Pow(ay + t * dy, 2));
    }
}
