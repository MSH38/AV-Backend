using System.Windows.Interop;
using AVSystem.Core.Timers;
namespace AVSystem.Desktop.Timers;

public sealed class LocalTimerOutputs(Func<IReadOnlyList<TimerDisplayInfo>>? enumerate = null) : IDisposable
{
    private readonly Func<IReadOnlyList<TimerDisplayInfo>> inventory = enumerate ?? PhysicalDisplays.Enumerate;
    private readonly Dictionary<string,(TimerDisplayInfo Display, TimerOutputWindow Window)> windows = [];
    private readonly HashSet<string> blocked = [];
    public string Status { get; private set; } = "No physical outputs assigned.";
    public int Count => windows.Count;
    public void Rearm(string id) => blocked.Remove(id);
    public void KeepOnly(IReadOnlySet<string> ids) { foreach (var pair in windows.Where(p => !ids.Contains(p.Key)).ToArray()) { pair.Value.Window.Close(); windows.Remove(pair.Key); } }
    public void Open(string id, bool presenter)
    {
        var display = inventory().SingleOrDefault(d => d.Id == id) ?? throw new InvalidOperationException("Assigned display is unavailable.");
        if (blocked.Contains(id)) throw new InvalidOperationException("Display changed or became occupied. Reauthorize this physical display explicitly.");
        if (display.Mirrored) throw new InvalidOperationException("Mirrored or unknown display topology: output is blocked.");
        if (PhysicalDisplays.ContainsOperatorControls(display)) throw new InvalidOperationException("Operator or receiver controls occupy this display. Move those controls elsewhere before assigning a dedicated timer output.");
        if (windows.ContainsKey(id)) return;
        var handles = windows.Values.Select(v => new WindowInteropHelper(v.Window).Handle).ToHashSet();
        if (PhysicalDisplays.HasCoveringWindow(display, handles)) throw new InvalidOperationException("A fullscreen application already occupies this display. It will not be covered or interrupted.");
        var window = new TimerOutputWindow(display, presenter); windows[id] = (display,window); window.Show();
        Status = $"{windows.Count} assigned renderer(s) opened. Physical visibility/capture isolation not independently verified.";
    }
    public void Update(TimerProjection state)
    {
        if (windows.Count == 0) return;
        var displays = inventory();
        var handles = windows.Values.Select(v => new WindowInteropHelper(v.Window).Handle).ToHashSet();
        foreach (var pair in windows.ToArray()) {
            var current = displays.SingleOrDefault(d => d.Id == pair.Key);
            var original = pair.Value.Display;
            if (current == null || current.Mirrored || current.Left != original.Left || current.Top != original.Top || current.Width != original.Width || current.Height != original.Height
                || PhysicalDisplays.HasCoveringWindow(current, handles)) {
                pair.Value.Window.Close(); windows.Remove(pair.Key); blocked.Add(pair.Key); Status = "Assigned display disconnected, changed or became occupied. Output stopped; no fallback. Reassign explicitly."; continue;
            }
            pair.Value.Window.Render(state);
        }
    }
    public void Stop() { foreach (var pair in windows.Values) pair.Window.Close(); windows.Clear(); Status = "Physical outputs stopped."; }
    public void Dispose() => Stop();
}
