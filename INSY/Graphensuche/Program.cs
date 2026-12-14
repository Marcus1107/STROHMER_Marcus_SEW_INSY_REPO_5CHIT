// Jede Verbindung gilt in beide Richtungen und zählt als ein Schritt.
// Die Reihenfolge der Nachbarn bestimmt, welcher Zweig zuerst drankommt.
Dictionary<char, char[]> graph = new()
{
    ['A'] = ['B', 'C'],
    ['B'] = ['A', 'E', 'D'],
    ['C'] = ['A', 'G'],
    ['D'] = ['B', 'F'],
    ['E'] = ['B'],
    ['F'] = ['D', 'G'],
    ['G'] = ['C', 'F']
};

char start = 'A';
char ziel = 'G';

Console.WriteLine("""
        A
       / \
      B   C
     / \   \
    E   D   G
         \ /
          F
    """);
Console.WriteLine($"Start: {start}    Ziel: {ziel}");

Console.WriteLine("\nBreitensuche (BFS) - Ebene für Ebene");
ZeigeWeg(Breitensuche(start, ziel));

Console.WriteLine("\nTiefensuche (DFS) - einen Zweig entlang");
ZeigeWeg(Tiefensuche(start, ziel));

List<char> Breitensuche(char start, char ziel)
{
    // Eine Queue gibt den Knoten zurück, der am längsten wartet.
    Queue<char> warteschlange = new();
    HashSet<char> besucht = new();
    Dictionary<char, char> vorgaenger = new();

    warteschlange.Enqueue(start);
    besucht.Add(start);

    while (warteschlange.Count > 0)
    {
        char aktuell = warteschlange.Dequeue();
        Console.WriteLine($"Prüfe {aktuell}");

        if (aktuell == ziel)
        {
            // Vom Ziel über die Vorgänger zurück zum Start gehen.
            List<char> weg = [ziel];
            while (aktuell != start)
            {
                aktuell = vorgaenger[aktuell];
                weg.Add(aktuell);
            }
            weg.Reverse();
            return weg;
        }

        foreach (char nachbar in graph[aktuell])
        {
            if (besucht.Contains(nachbar))
                continue;

            // Gleich markieren, damit der Knoten nur einmal in die Queue kommt.
            besucht.Add(nachbar);
            vorgaenger[nachbar] = aktuell;
            warteschlange.Enqueue(nachbar);
        }
        Console.WriteLine($"  Warteschlange: {string.Join(", ", warteschlange)}");
    }

    return [];
}

List<char> Tiefensuche(char start, char ziel)
{
    HashSet<char> besucht = new();
    List<char> weg = new();

    Suche(start);
    return weg;

    bool Suche(char aktuell)
    {
        besucht.Add(aktuell);
        weg.Add(aktuell);
        Console.WriteLine($"Prüfe {aktuell}   Pfad: {string.Join(" -> ", weg)}");

        if (aktuell == ziel)
            return true;

        foreach (char nachbar in graph[aktuell])
        {
            if (besucht.Contains(nachbar))
                continue;

            // Rekursion: Erst diesen Zweig durchsuchen, dann den nächsten.
            if (Suche(nachbar))
                return true;
        }

        // Sackgasse: einen Schritt zurück. Der Knoten bleibt besucht.
        weg.RemoveAt(weg.Count - 1);
        Console.WriteLine($"  Verlasse {aktuell} und gehe zurück.");
        return false;
    }
}

void ZeigeWeg(List<char> weg)
{
    if (weg.Count == 0)
        Console.WriteLine("Kein Weg gefunden.");
    else
        Console.WriteLine($"Weg: {string.Join(" -> ", weg)} ({weg.Count - 1} Kanten)");
}
