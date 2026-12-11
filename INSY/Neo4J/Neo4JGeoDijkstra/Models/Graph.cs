namespace Neo4JGeoDijkstra.Models;

public record City(string Name, double Latitude, double Longitude);
public record Connection(int From, int To, double Kilometers);
public record GeoRoute(List<int> Stops, double Kilometers);


