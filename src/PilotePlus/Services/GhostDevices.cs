using System.Runtime.InteropServices;

namespace PilotePlus.Services;

/// <summary>Trouve les périphériques débranchés dont Windows garde la configuration.</summary>
internal static partial class GhostDevices
{
    // Matériel seulement. Le Bluetooth est exclu : effacer un appareil casserait son jumelage.
    private static readonly string[] Buses = [@"USB\", @"USBSTOR\", @"HID\", @"DISPLAY\", @"HDAUDIO\", @"PCI\"];
    private const uint PropDescription = 1, PropClass = 8, PropFriendlyName = 13;

    public static IReadOnlyList<GhostDevice> GetAll()
    {
        if (CM_Get_Device_ID_List_Size(out var size, null, 0) != 0 || size == 0) return [];
        var buffer = new char[size];
        if (CM_Get_Device_ID_List(null, buffer, size, 0) != 0) return [];

        var list = new List<GhostDevice>();
        foreach (var id in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Buses.Any(b => id.StartsWith(b, StringComparison.OrdinalIgnoreCase))) continue;
            if (CM_Locate_DevNode(out _, id, 0) == 0) continue;               // branché
            if (CM_Locate_DevNode(out var node, id, 1 /* débranché */) != 0) continue;
            var name = Read(node, PropFriendlyName) ?? Read(node, PropDescription) ?? id;
            list.Add(new GhostDevice(id, name, Read(node, PropClass) ?? ""));
        }
        return [.. list.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static string? Read(uint node, uint property)
    {
        var buffer = new char[512];
        var bytes = (uint)buffer.Length * 2;
        if (CM_Get_DevNode_Registry_Property(node, property, out _, buffer, ref bytes, 0) != 0) return null;
        var text = new string(buffer, 0, (int)bytes / 2).TrimEnd('\0');
        // Certains noms sont de la forme « @fichier.inf,%clé%;Nom lisible ».
        if (text.StartsWith('@')) text = text[(text.LastIndexOf(';') + 1)..];
        return text.Length > 0 ? text : null;
    }

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_ID_List_SizeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CM_Get_Device_ID_List_Size(out uint size, string? filter, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_ID_ListW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CM_Get_Device_ID_List(string? filter, [Out] char[] buffer, uint size, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Locate_DevNodeW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CM_Locate_DevNode(out uint node, string id, uint flags);

    [LibraryImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_Registry_PropertyW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CM_Get_DevNode_Registry_Property(uint node, uint property, out uint type, [Out] char[] buffer, ref uint length, uint flags);
}
