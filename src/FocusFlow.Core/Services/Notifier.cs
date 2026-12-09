namespace FocusFlow.Services;

/// <summary>Minimal observable base class. The WPF host sets Dispatch so listeners always run on the UI thread.</summary>
public class Notifier
{
    private readonly List<Action> _listeners = new();
    /// <summary>Marshals an action onto the UI thread (set by the app). Null = invoke inline.</summary>
    public static Action<Action>? Dispatch;

    public void AddListener(Action r) { lock (_listeners) _listeners.Add(r); }
    public void RemoveListener(Action r) { lock (_listeners) _listeners.Remove(r); }

    protected void Fire()
    {
        Action[] snapshot;
        lock (_listeners) snapshot = _listeners.ToArray();
        void Run() { foreach (var r in snapshot) r(); }
        if (Dispatch == null) Run(); else Dispatch(Run);
    }
}

/// <summary>
/// One-shot timers for event-driven wake-ups (no polling). The WPF host replaces this with DispatcherTimer;
/// the default uses System.Threading.Timer (tests / headless).
/// </summary>
public static class Scheduler
{
    public static Func<TimeSpan, Action, IDisposable> After = (delay, action) =>
    {
        if (delay < TimeSpan.Zero) delay = TimeSpan.Zero;
        var t = new System.Threading.Timer(_ => action(), null, delay, Timeout.InfiniteTimeSpan);
        return t;
    };
}
