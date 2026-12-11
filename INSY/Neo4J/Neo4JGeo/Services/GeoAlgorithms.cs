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

    // Dijkstra sucht den Weg mit der kleinsten Summe der Kilometer im KNN-Netz.
    // Voraussetzung: Alle Kantengewichte sind nicht negativ, wie unsere Entfernungen.
    // from und to sind die Indizes der Start- und Zielstadt in der Städteliste.
    public static GeoRoute? FindRoute(int count, IReadOnlyList<Connection> edges, int from, int to)
    {
        // Ungültige Stadtindizes können keinem Weg zugeordnet werden.
        if (from < 0 || to < 0 || from >= count || to >= count)
            return null;

        // Für jede Stadt eine Liste ihrer direkten Nachbarn samt Entfernung erstellen.
        // Jede Verbindung wird in beide Richtungen eingetragen.
        var adjacency = Enumerable.Range(0, count).Select(_ => new List<(int City, double Distance)>()).ToArray();
        foreach (var edge in edges)
        {
            adjacency[edge.From].Add((edge.To, edge.Kilometers));
            adjacency[edge.To].Add((edge.From, edge.Kilometers));
        }

        // distances speichert die bisher kürzeste bekannte Gesamtstrecke ab dem Start.
        // Unendlich bedeutet, dass bisher kein Weg zu dieser Stadt gefunden wurde.
        var distances = Enumerable.Repeat(double.PositiveInfinity, count).ToArray();
        // previous merkt sich den Vorgänger auf diesem Weg. -1 bedeutet kein Vorgänger.
        var previous = Enumerable.Repeat(-1, count).ToArray();
        // Die PriorityQueue liefert zuerst die Stadt mit der kleinsten Gesamtstrecke.
        var queue = new PriorityQueue<int, double>();
        // Die Startstadt erreichen wir mit 0 km und untersuchen sie als Erstes.
        distances[from] = 0;
        queue.Enqueue(from, 0);

        while (queue.TryDequeue(out var city, out var distance))
        {
            // Für dieselbe Stadt können ältere Einträge in der Queue liegen.
            // Überspringen, wenn inzwischen ein kürzerer Weg zu ihr bekannt ist.
            if (distance > distances[city]) continue;
            // Wird das Ziel mit der kleinsten offenen Entfernung entnommen,
            // steht seine kürzeste Strecke bei nicht negativen Gewichten fest.
            if (city == to) break;
            foreach (var neighbor in adjacency[city])
            {
                // Gesamtstrecke zum Nachbarn über die gerade untersuchte Stadt.
                var candidate = distance + neighbor.Distance;
                // Nur ein kürzerer Weg verbessert den bisherigen Eintrag.
                if (candidate >= distances[neighbor.City]) continue;
                distances[neighbor.City] = candidate;
                previous[neighbor.City] = city;
                // Den Nachbarn mit der verbesserten Entfernung erneut einplanen.
                queue.Enqueue(neighbor.City, candidate);
            }
        }

        // Bleibt die Zielentfernung unendlich, ist das Ziel im KNN-Netz unerreichbar.
        if (double.IsPositiveInfinity(distances[to])) return null;
        // Vom Ziel über die gespeicherten Vorgänger bis zur Startstadt zurückgehen.
        var stops = new List<int>();
        for (var current = to; current != -1; current = previous[current])
            stops.Add(current);
        // Die rückwärts gesammelten Städte in die Reihenfolge Start -> Ziel bringen.
        stops.Reverse();
        // Den vollständigen Pfad und seine Gesamtstrecke an die Blazor-Seite liefern.
        return new GeoRoute(stops, distances[to]);
    }
}

