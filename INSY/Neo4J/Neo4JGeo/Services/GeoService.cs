using Neo4j.Driver;
using Neo4JGeo.Models;

namespace Neo4JGeo.Services;

public class GeoService(IConfiguration configuration)
{
    // Rounded city-center coordinates for the classroom example.
    private static readonly City[] ExampleCities =
    [
        new("Bregenz", 47.5031, 9.7471),
        new("Innsbruck", 47.2692, 11.4041),
        new("Salzburg", 47.8095, 13.0550),
        new("Linz", 48.3069, 14.2858),
        new("Wels", 48.1575, 14.0289),
        new("St. Pölten", 48.2047, 15.6256),
        new("Wien", 48.2082, 16.3738),
        new("Eisenstadt", 47.8457, 16.5233),
        new("Graz", 47.0707, 15.4395),
        new("Leoben", 47.3764, 15.0911),
        new("Klagenfurt", 46.6247, 14.3053),
        new("Villach", 46.6111, 13.8558)
    ];

    
    //Städte in Neo4j gespeichert
    public async Task<List<City>> LoadAsync()
    {
        var password = configuration["Neo4j:Password"]
            ?? throw new InvalidOperationException("Neo4j:Password fehlt in den User Secrets.");
        await using var driver = GraphDatabase.Driver(
            configuration["Neo4j:Uri"]!, AuthTokens.Basic(configuration["Neo4j:Username"]!, password),
            options => options.WithConnectionTimeout(TimeSpan.FromSeconds(5))
                .WithMaxTransactionRetryTime(TimeSpan.FromSeconds(3)));
        await using var session = driver.AsyncSession(options => options.WithDatabase(configuration["Neo4j:Database"]!));
        var constraint = await session.RunAsync("""
            CREATE CONSTRAINT geo_city_name IF NOT EXISTS
            FOR (city:GeoCity) REQUIRE city.name IS UNIQUE
            """);
        await constraint.ConsumeAsync();

        await session.ExecuteWriteAsync(async transaction =>
        {
            var cursor = await transaction.RunAsync("""
                UNWIND $cities AS row
                MERGE (city:GeoCity {name: row.name})
                ON CREATE SET city.location = point({latitude: row.latitude, longitude: row.longitude})
                """, new { cities = ExampleCities.Select(city => new
                {
                    name = city.Name, latitude = city.Latitude, longitude = city.Longitude
                }).ToArray() });
            await cursor.ConsumeAsync();
        });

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
}
