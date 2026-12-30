namespace Deco.Tmp;

public static class PortSelection
{
    public static int Choose(int low, int high, IEnumerable<string> occupied, Func<int,int> index)
    {
        if (low < 1024 || high > 65535 || low > high) throw new ArgumentOutOfRangeException(nameof(low));
        var ranges = occupied.ToArray();
        var choices = Enumerable.Range(low, high - low + 1).Where(p => p != 3389 && !ranges.Any(x => Covers(x, p))).ToArray();
        if (choices.Length == 0) throw new InvalidOperationException("Sin puertos libres");
        return choices[index(choices.Length)];
    }

    static bool Covers(string value, int port)
    {
        foreach (var text in value.Split(','))
        {
            var bounds = text.Split('-');
            if (bounds.Length > 2 || !ushort.TryParse(bounds[0], out var a) || !ushort.TryParse(bounds[^1], out var b) || a > b)
                throw new InvalidDataException("Rango de puertos desconocido");
            if (port >= a && port <= b) return true;
        }
        return false;
    }
}
