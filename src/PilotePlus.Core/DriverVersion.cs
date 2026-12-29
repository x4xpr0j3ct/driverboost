using System.Text.RegularExpressions;

namespace PilotePlus.Core;

public static partial class DriverVersion
{
    [GeneratedRegex(@"\d+(?:\.\d+){1,3}(?![\d.]*\d)", RegexOptions.RightToLeft)]
    private static partial Regex LastVersion();

    /// <summary>Extrait la version d'un titre Windows Update, ex. « Intel - Net - 12.19.2.65 ».</summary>
    public static string? FromTitle(string title)
    {
        var m = LastVersion().Match(title);
        return m.Success ? m.Value : null;
    }

    /// <summary>Compare deux versions, nombre par nombre. Renvoie null si l'une est illisible.</summary>
    public static int? Compare(string? a, string? b)
    {
        if (Parse(a) is not { } x || Parse(b) is not { } y) return null;
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var c = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
            if (c != 0) return c;
        }
        return 0;
    }

    private static long[]? Parse(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var parts = v.Trim().TrimStart('v', 'V').Split('.');
        var result = new long[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            if (!long.TryParse(parts[i], System.Globalization.NumberStyles.None, null, out result[i])) return null;
        return result;
    }
}
