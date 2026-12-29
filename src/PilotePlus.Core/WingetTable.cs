using System.Text.RegularExpressions;

namespace PilotePlus.Core;

public sealed record WingetUpgrade(string Name, string Id, string Current, string Available);

/// <summary>Lit le tableau affiché par « winget upgrade ». Les titres sont traduits : seules leurs positions comptent.</summary>
public static partial class WingetTable
{
    [GeneratedRegex(@"\S+")] private static partial Regex Word();
    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9.\-+_]*\z")] private static partial Regex SafeId();

    /// <summary>Un identifiant passe en argument de commande : on refuse tout caractère inattendu.</summary>
    public static bool IsValidId(string? id) => id is { Length: < 200 } && SafeId().IsMatch(id);

    public static IReadOnlyList<WingetUpgrade> Parse(string output)
    {
        // winget réécrit la même ligne pour animer sa progression : seul le dernier état compte.
        var lines = output.Split('\n').Select(l => l.TrimEnd('\r').Split('\r')[^1].TrimEnd()).ToList();
        var result = new List<WingetUpgrade>();
        for (var i = 1; i < lines.Count; i++)
        {
            if (lines[i].Length < 10 || lines[i].Any(c => c != '-')) continue;
            var columns = Word().Matches(lines[i - 1]).Select(m => m.Index).ToArray();
            if (columns.Length < 4) continue;
            for (i++; i < lines.Count; i++)
            {
                var line = lines[i];
                // Une ligne qui n'est pas alignée sur les colonnes termine le tableau (« 5 mises à niveau disponibles. »).
                if (line.Length <= columns[3] || line[columns[1] - 1] != ' ' || line[columns[2] - 1] != ' ' || line[columns[3] - 1] != ' ') break;
                string Cell(int n) => line[columns[n]..(n + 1 < columns.Length ? Math.Min(columns[n + 1], line.Length) : line.Length)].Trim();
                if (IsValidId(Cell(1)) && Cell(3).Length > 0)
                    result.Add(new WingetUpgrade(Cell(0), Cell(1), Cell(2), Cell(3)));
            }
            i--;
        }
        return [.. result.DistinctBy(r => r.Id)];
    }
}
