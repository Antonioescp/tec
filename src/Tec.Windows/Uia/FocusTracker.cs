using System.Threading.Channels;
using System.Windows.Automation;
using Tec.Core.Abstractions;
using Tec.Core.Diagnostics;
using Tec.Core.Services;
using Tec.Windows.Native;
using static Tec.Windows.Native.NativeMethods;

namespace Tec.Windows.Uia;

/// <summary>
/// Records recent focus history of the followed applications to know which element had
/// focus at the moment of a keyboard interaction, even if focus changed before it is processed.
/// </summary>
/// <remarks>
/// It does not use <c>Automation.AddAutomationFocusChangedEventHandler</c>: that handler follows
/// focus in every window of the system and resolves each change on an internal thread, where an
/// error cannot be caught. With Alt+Tab its client-side proxies throw a
/// <see cref="NullReferenceException"/> (<c>NonClientArea.CreateSystemMenu</c>) that ends the process
/// while the input hooks are still installed. Instead, a WinEvent hook of its own only notes that
/// focus changed in a followed application, and a worker asks UI Automation for the focused
/// element, catching any error.
/// </remarks>
public sealed class FocusTracker : IDisposable
{
    private const string LogName = "foco";

    private readonly IClock _clock;
    private readonly HashSet<int> _processIds;
    private readonly FocusHistory<AutomationElement> _history = new();
    private readonly MessageLoopThread _loop;
    private readonly Channel<DateTimeOffset> _changes = Channel.CreateBounded<DateTimeOffset>(
        new BoundedChannelOptions(16) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    private WinEventProc? _proc;
    private nint _hook;
    private Task? _worker;

    /// <param name="clock">Clock that dates each focus change.</param>
    /// <param name="processIds">Followed applications: focus changes in any other process are ignored.</param>
    public FocusTracker(IClock clock, IEnumerable<int> processIds)
    {
        _clock = clock;
        _processIds = [.. processIds];
        _loop = new MessageLoopThread("TEC foco", Install, Uninstall);
    }

    public void Start()
    {
        if (_worker is not null) return;
        _worker = Task.Run(ResolveChangesAsync);
        _loop.Start();
    }

    public void Stop()
    {
        if (_worker is null) return;
        _loop.Stop();
        _changes.Writer.TryComplete();
        try { _worker.Wait(TimeSpan.FromSeconds(3)); }
        catch { /* the worker never throws; the process may be shutting down */ }
        _worker = null;
    }

    /// <summary>Element focused at <paramref name="at"/> (or the last one known before that moment).</summary>
    public AutomationElement? GetFocusedAt(DateTimeOffset at) => _history.GetAt(at);

    public void Dispose() => Stop();

    private void Install()
    {
        _proc = OnWinEvent;
        _hook = SetWinEventHook(EVENT_OBJECT_FOCUS, EVENT_OBJECT_FOCUS, 0, _proc, 0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        if (_hook == 0) throw new InvalidOperationException("SetWinEventHook falló.");
    }

    private void Uninstall()
    {
        if (_hook != 0) UnhookWinEvent(_hook);
        _hook = 0;
    }

    private void OnWinEvent(nint hook, uint eventType, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            // Only a cheap check here: system menus, the Alt+Tab switcher and other
            // applications are discarded without touching UI Automation.
            if (Win32Window.GetProcessId(hwnd) is not { } pid || !_processIds.Contains(pid)) return;
            _changes.Writer.TryWrite(_clock.Now);
        }
        catch (Exception ex)
        {
            // Never propagate exceptions to a native callback.
            Log.Error(LogName, $"Error al procesar el cambio de foco en 0x{hwnd:X}.", ex);
        }
    }

    private async Task ResolveChangesAsync()
    {
        try
        {
            await foreach (var at in _changes.Reader.ReadAllAsync())
                Resolve(at);
        }
        catch (Exception ex)
        {
            Log.Error(LogName, "El seguimiento del foco terminó por un error.", ex);
        }
    }

    private void Resolve(DateTimeOffset at)
    {
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element is null) return;
            // Focus may already be elsewhere (e.g. after Alt+Tab): only followed applications count.
            if (UiaElements.GetProcessId(element) is not { } pid || !_processIds.Contains(pid)) return;
            _history.Add(at, element);
        }
        catch (Exception ex)
        {
            // The element may disappear or the application may not respond: this change is skipped.
            Log.Debug(LogName, $"No se pudo leer el elemento con el foco: {ex.Message}");
        }
    }
}
