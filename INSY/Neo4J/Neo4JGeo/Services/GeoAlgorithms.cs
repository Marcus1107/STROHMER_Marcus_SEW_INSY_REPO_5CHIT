using Neo4JGeo.Models;

namespace Neo4JGeo.Services;

public static class GeoAlgorithms
{
    public static double Distance(City a, City b)
    {
        const double radians = Math.PI / 180;
        var latitude = (b.Latitude - a.Latitude) * radians;
        var longitude = (b.Longitude - a.Longitude) * radians;
        var haversine = Math.Pow(Math.Sin(latitude / 2), 2)
            + Math.Cos(a.Latitude * radians) * Math.Cos(b.Latitude * radians)
            * Math.Pow(Math.Sin(longitude / 2), 2);
        return 6371.0088 * 2 * Math.Asin(Math.Sqrt(Math.Clamp(haversine, 0, 1)));
    }

    // Exact k-nearest neighbors by great-circle distance. Each selected edge is usable both ways.
    public static List<Connection> BuildKnn(IReadOnlyList<City> cities, int k)
    {
        if (k < 1) throw new ArgumentOutOfRangeException(nameof(k));
        var edges = new Dictionary<(int, int), Connection>();
        for (var from = 0; from < cities.Count; from++)
        {
            var origin = from;
            var neighbors = Enumerable.Range(0, cities.Count)
                .Where(to => to != origin)
                .Select(to => new Connection(origin, to, Distance(cities[origin], cities[to])))
                .OrderBy(edge => edge.Kilometers).ThenBy(edge => cities[edge.To].Name)
                .Take(k);
            foreach (var edge in neighbors)
            {
                var low = Math.Min(edge.From, edge.To);
                var high = Math.Max(edge.From, edge.To);
                edges.TryAdd((low, high), new Connection(low, high, edge.Kilometers));
            }
        }
        return edges.Values.ToList();
    }

    public static GeoRoute? FindRoute(int count, IReadOnlyList<Connection> edges, int from, int to)
    {
        if (from < 0 || to < 0 || from >= count || to >= count)
            return null;

        var adjacency = Enumerable.Range(0, count).Select(_ => new List<(int City, double Distance)>()).ToArray();
        foreach (var edge in edges)
        {
            adjacency[edge.From].Add((edge.To, edge.Kilometers));
            adjacency[edge.To].Add((edge.From, edge.Kilometers));
        }

        var distances = Enumerable.Repeat(double.PositiveInfinity, count).ToArray();
        var previous = Enumerable.Repeat(-1, count).ToArray();
        var queue = new PriorityQueue<int, double>();
        distances[from] = 0;
        queue.Enqueue(from, 0);

        while (queue.TryDequeue(out var city, out var distance))
        {
            if (distance > distances[city]) continue;
            if (city == to) break;
            foreach (var neighbor in adjacency[city])
            {
                var candidate = distance + neighbor.Distance;
                if (candidate >= distances[neighbor.City]) continue;
                distances[neighbor.City] = candidate;
                previous[neighbor.City] = city;
                queue.Enqueue(neighbor.City, candidate);
            }
        }

        if (double.IsPositiveInfinity(distances[to])) return null;
        var stops = new List<int>();
        for (var current = to; current != -1; current = previous[current])
            stops.Add(current);
        stops.Reverse();
        return new GeoRoute(stops, distances[to]);
    }
}

