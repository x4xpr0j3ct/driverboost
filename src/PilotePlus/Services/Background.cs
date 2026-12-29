using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace PilotePlus.Services;

/// <summary>Icône près de l'horloge et notifications.</summary>
public sealed class Tray : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly DispatcherTimer _retry = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly Settings _settings;
    private (string Title, string Text, Action? Click)? _pending;
    private Action? _click;

    public Tray(Settings settings, Action open, Action scan, Action quit)
    {
        _settings = settings;
        using var stream = Application.GetResourceStream(new Uri("/PilotePlus;component/Assets/PilotePlus.ico", UriKind.Relative)).Stream;
        _icon = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream), Text = "PilotePlus " + AppInfo.Version, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
        _icon.BalloonTipClicked += (_, _) => _click?.Invoke();
        _icon.ContextMenuStrip = new Forms.ContextMenuStrip();
        // Rempli à l'ouverture, pour suivre la langue choisie.
        _icon.ContextMenuStrip.Opening += (_, e) =>
        {
            var items = _icon.ContextMenuStrip.Items;
            items.Clear();
            items.Add(Loc.T("tray.open"), null, (_, _) => open());
            items.Add(Loc.T("btn.scan"), null, (_, _) => scan());
            items.Add(new Forms.ToolStripSeparator());
            items.Add(Loc.T("tray.quit"), null, (_, _) => quit());
            e.Cancel = false;
        };
        _retry.Tick += (_, _) => { if (_pending is { } p) Notify(p.Title, p.Text, p.Click); };
    }

    /// <summary>Affiche une notification, ou la garde pour plus tard pendant un jeu ou une présentation.</summary>
    public void Notify(string title, string text, Action? click = null)
    {
        if (SilentMode.IsActive(_settings))
        {
            _pending = (title, text, click);
            _retry.Start();
            return;
        }
        _pending = null;
        _retry.Stop();
        _click = click;
        _icon.ShowBalloonTip(8000, title, text, Forms.ToolTipIcon.None);
    }

    public void Dispose() { _retry.Stop(); _icon.Visible = false; _icon.Dispose(); }
}

public static partial class SilentMode
{
    public static bool IsActive(Settings settings)
    {
        // États Windows : 2 occupé, 3 jeu en plein écran, 4 présentation, 6 heures calmes, 7 application plein écran.
        if (settings.SilentFullScreen && SHQueryUserNotificationState(out var state) == 0 && state is 2 or 3 or 4 or 6 or 7) return true;
        foreach (var program in settings.SilentPrograms)
        {
            var found = System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(program));
            foreach (var p in found) p.Dispose();
            if (found.Length > 0) return true;
        }
        return false;
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);
}

/// <summary>Repère les périphériques branchés pendant que PilotePlus est ouvert et qui n'ont pas de pilote.</summary>
public sealed class DeviceWatcher
{
    private readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly ITools _tools;
    private readonly Settings _settings;
    private readonly Action<string> _found;
    private HashSet<string>? _known;
    private bool _busy;

    public DeviceWatcher(ITools tools, Settings settings, Action<string> found)
    {
        (_tools, _settings, _found) = (tools, settings, found);
        _delay.Tick += async (_, _) => { _delay.Stop(); await CheckAsync(); };
        _delay.Start(); // première lecture : elle sert de référence
    }

    /// <summary>Windows envoie de nombreux signaux par branchement : on attend le calme avant de regarder.</summary>
    public void OnDevicesChanged() { _delay.Stop(); _delay.Start(); }

    private async Task CheckAsync()
    {
        if (_busy || !_settings.WatchDevices) return;
        _busy = true;
        try
        {
            var devices = await _tools.GetDevicesAsync();
            var added = _known is null ? [] : devices.Where(d => d.HasProblem && !_known.Contains(d.DeviceId)).ToList();
            _known = [.. devices.Select(d => d.DeviceId)];
            if (added.Count > 0) _found(added[0].Name);
        }
        catch (Exception e) { Log.Error("Surveillance des périphériques", e); }
        finally { _busy = false; }
    }
}

/// <summary>Signaux reçus d'une seconde instance, de la tâche planifiée ou de l'installateur.</summary>
public sealed class Signals : IDisposable
{
    private readonly List<(EventWaitHandle Handle, RegisteredWaitHandle Wait)> _all = [];

    public void On(string name, Action action)
    {
        var handle = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PilotePlus." + name);
        _all.Add((handle, ThreadPool.RegisterWaitForSingleObject(handle,
            (_, _) => Application.Current?.Dispatcher.BeginInvoke(action), null, Timeout.Infinite, false)));
    }

    public static void Send(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(@"Local\PilotePlus." + name, out var handle)) return;
        using (handle) handle.Set();
    }

    public void Dispose() { foreach (var (h, w) in _all) { w.Unregister(null); h.Dispose(); } }
}
