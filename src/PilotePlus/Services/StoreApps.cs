using System.Management;

namespace PilotePlus.Services;

internal static class StoreApps
{
    /// <summary>Demande au Microsoft Store de chercher et d'installer ses mises à jour, en arrière-plan.</summary>
    public static bool StartUpdate()
    {
        try
        {
            foreach (var o in DeviceScanner.Query("SELECT * FROM MDM_EnterpriseModernAppManagement_AppManagement01", @"root\cimv2\mdm\dmmap"))
                using (o)
                {
                    using var result = o.InvokeMethod("UpdateScanMethod", null, null);
                    return Convert.ToUInt32(result?["ReturnValue"] ?? 1u) == 0;
                }
        }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException) { Log.Error("Microsoft Store", e); }
        return false;
    }
}
