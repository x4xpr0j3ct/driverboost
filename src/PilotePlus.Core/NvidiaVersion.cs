namespace PilotePlus.Core;

/// <summary>Convertit entre la version Windows d'un pilote NVIDIA (32.0.15.7700) et sa version publique (577.00).</summary>
public static class NvidiaVersion
{
    public static string? ToPublic(string? windows)
    {
        var parts = windows?.Split('.');
        if (parts is not { Length: 4 } || parts[2].Length == 0 || !parts[3].All(char.IsAsciiDigit) || parts[3].Length > 4) return null;
        var digits = parts[2][^1] + parts[3].PadLeft(4, '0');
        return digits.All(char.IsAsciiDigit) ? $"{digits[..3]}.{digits[3..]}" : null;
    }

    /// <summary>Écrit une version publique sous la forme Windows, avec le préfixe du pilote installé.</summary>
    public static string? ToWindows(string? published, string installed)
    {
        var digits = published?.Replace(".", "");
        var parts = installed.Split('.');
        if (digits is not { Length: 5 } || !digits.All(char.IsAsciiDigit) || parts.Length != 4 || parts[2].Length == 0) return null;
        return $"{parts[0]}.{parts[1]}.{parts[2][..^1]}{digits[0]}.{int.Parse(digits[1..], System.Globalization.CultureInfo.InvariantCulture)}";
    }

    /// <summary>« NVIDIA GeForce RTX 3060 Laptop GPU » devient « GeForce RTX 3060 Laptop GPU », nom utilisé par NVIDIA.</summary>
    public static string ProductName(string device) =>
        device.StartsWith("NVIDIA ", StringComparison.OrdinalIgnoreCase) ? device[7..].Trim() : device.Trim();
}
