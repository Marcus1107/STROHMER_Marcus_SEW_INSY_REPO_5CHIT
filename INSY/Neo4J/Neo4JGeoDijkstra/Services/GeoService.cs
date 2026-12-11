using Neo4j.Driver;
using Neo4JGeoDijkstra.Models;

namespace Neo4JGeoDijkstra.Services;

public class GeoService(IDriver driver, IConfiguration configuration, ILogger<GeoService> logger)
{
    // Neo4j berechnet die Luftlinie und wählt pro Stadt die k nächsten Nachbarn.
    // Eine Stadt ohne Nachbarn bleibt durch den null-Eintrag im GDS-Graphen erhalten.
    private const string NeighborsQuery = """
        MATCH (source:GeoCity)
        CALL {
            WITH source
            MATCH (target:GeoCity)
            WHERE source <> target
            WITH target, point.distance(source.location, target.location) / 1000.0 AS kilometers
            ORDER BY kilometers, target.name
            RETURN collect({node: target, kilometers: kilometers})[0..$k] AS neighbors
        }
        UNWIND CASE WHEN size(neighbors) = 0
            THEN [{node: null, kilometers: 0.0}] ELSE neighbors END AS neighbor
        WITH source, neighbor.node AS target, neighbor.kilometers AS kilometers
        """;

    private IAsyncSession OpenSession() => driver.AsyncSession(options =>
        options.WithDatabase(configuration["Neo4j:Database"]!));

    public async Task<List<City>> LoadAsync()
    {
        await using var session = OpenSession();
        var version = await session.RunAsync("RETURN gds.version() AS version");
        await version.ConsumeAsync();

        return await session.ExecuteReadAsync(async transaction =>
        {
            var cursor = await transaction.RunAsync("""
                MATCH (city:GeoCity)
                RETURN city.name AS name, city.location.latitude AS latitude,
                       city.location.longitude AS longitude
                ORDER BY city.name
                """);
            var cities = await cursor.ToListAsync(row => new City(
                row["name"].As<string>(), row["latitude"].As<double>(), row["longitude"].As<double>()));
            if (cities.Any(city => !double.IsFinite(city.Latitude) || !double.IsFinite(city.Longitude)
                || Math.Abs(city.Latitude) > 90 || Math.Abs(city.Longitude) > 180))
                throw new InvalidOperationException("Ungültige geografische Koordinaten.");
            return cities;
        });
    }

    public async Task<List<Connection>> GetConnectionsAsync(IReadOnlyList<City> cities, int k)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(k, 1);
        var indices = cities.Select((city, index) => (city.Name, index))
            .ToDictionary(item => item.Name, item => item.index);
        await using var session = OpenSession();
        return await session.ExecuteReadAsync(async transaction =>
        {
            var cursor = await transaction.RunAsync(NeighborsQuery + """
                
                WHERE target IS NOT NULL
                RETURN DISTINCT
                    CASE WHEN source.name < target.name THEN source.name ELSE target.name END AS fromName,
                    CASE WHEN source.name < target.name THEN target.name ELSE source.name END AS toName,
                    kilometers
                """, new { k });
            return await cursor.ToListAsync(row => new Connection(
                indices[row["fromName"].As<string>()], indices[row["toName"].As<string>()],
                row["kilometers"].As<double>()));
        });
    }

    public async Task<GeoRoute?> FindRouteAsync(IReadOnlyList<City> cities, int k, string from, string to)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(k, 1);
        // Jede Anfrage verwendet einen eigenen Graphen, damit verschiedene k-Werte
        // und gleichzeitig geöffnete Browser sich gegenseitig nicht beeinflussen.
        var graphName = "geo_dijkstra_" + Guid.NewGuid().ToString("N");
        await using var session = OpenSession();
        try
        {
            // Der temporäre Graph entsteht im Arbeitsspeicher von Neo4j.
            // UNDIRECTED erlaubt wie bisher beide Fahrtrichtungen.
            var projection = await session.RunAsync(NeighborsQuery + """
                
                WITH gds.graph.project(
                    $graphName, source, target,
                    {relationshipProperties: {kilometers: kilometers}},
                    {undirectedRelationshipTypes: ['*']}
                ) AS graph
                RETURN graph.graphName AS graphName
                """, new { graphName, k });
            await projection.ConsumeAsync();

            // Hier führt das GDS-Plugin Dijkstra direkt in Neo4j aus.
            // kilometers ist das Kantengewicht, totalCost die gesamte Weglänge.
            var cursor = await session.RunAsync("""
                MATCH (start:GeoCity {name: $from}), (destination:GeoCity {name: $to})
                CALL gds.shortestPath.dijkstra.stream($graphName, {
                    sourceNode: start,
                    targetNodes: [destination],
                    relationshipWeightProperty: 'kilometers'
                })
                YIELD nodeIds, totalCost
                RETURN [nodeId IN nodeIds | gds.util.asNode(nodeId).name] AS stops, totalCost
                """, new { graphName, from, to });
            var rows = await cursor.ToListAsync();
            if (rows.Count == 0 || !double.IsFinite(rows[0]["totalCost"].As<double>()))
                return null;

            // Die zurückgegebenen Städtenamen werden nur den sichtbaren Knoten zugeordnet.
            var indices = cities.Select((city, index) => (city.Name, index))
                .ToDictionary(item => item.Name, item => item.index);
            return new GeoRoute(
                rows[0]["stops"].As<List<string>>().Select(name => indices[name]).ToList(),
                rows[0]["totalCost"].As<double>());
        }
        finally
        {
            // Auch nach einer fehlgeschlagenen Suche den temporären Graphen freigeben.
            try
            {
                await using var cleanupSession = OpenSession();
                var cleanup = await cleanupSession.RunAsync(
                    "CALL gds.graph.drop($graphName, false) YIELD graphName RETURN graphName",
                    new { graphName });
                await cleanup.ConsumeAsync();
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Temporärer GDS-Graph {GraphName} konnte nicht freigegeben werden.", graphName);
            }
        }
    }
}
