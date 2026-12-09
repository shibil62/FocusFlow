namespace FocusFlow.Animation;

public interface ITickable { bool Tick(double dt); }

/// <summary>
/// One shared animation clock, ported from the Java Animator. It only asks the host for frames while something
/// is animating (Wake/Sleep), so an idle app uses no CPU. The WPF layer hooks Wake/Sleep to
/// CompositionTarget.Rendering and calls Step(). dt is clamped to 50 ms like the original.
/// </summary>
public static class Animator
{
    public static volatile bool ReduceMotion;
    private static readonly List<ITickable> Active = new();
    private static readonly List<ITickable> Pending = new();
    private static bool _running;

    /// <summary>Host hooks: start / stop delivering frames.</summary>
    public static Action? Wake;
    public static Action? Sleep;

    public static bool IsRunning => _running;

    public static void Run(ITickable t)
    {
        Pending.Add(t);
        if (!_running) { _running = true; Wake?.Invoke(); }
    }

    /// <summary>Advance all animations by dt seconds. Returns false (and puts the host to sleep) when nothing is left.</summary>
    public static bool Step(double rawDt)
    {
        double dt = Math.Min(0.05, rawDt);
        Active.AddRange(Pending);
        Pending.Clear();
        for (int i = Active.Count - 1; i >= 0; i--)
            if (!Active[i].Tick(dt)) Active.RemoveAt(i);
        if (Active.Count == 0 && Pending.Count == 0) { _running = false; Sleep?.Invoke(); return false; }
        return true;
    }

    /// <summary>Time-based tween with ease-out (cubic). progress goes 0..1.</summary>
    public static void Tween(int ms, Action<double> onProgress, Action? done = null)
    {
        if (ReduceMotion || ms <= 0) { onProgress(1); done?.Invoke(); return; }
        double t = 0;
        Run(new Lambda(dt =>
        {
            t += dt * 1000.0 / ms;
            bool end = t >= 1;
            onProgress(EaseOut(Math.Min(1, t)));
            if (end) done?.Invoke();
            return !end;
        }));
    }

    public static double EaseOut(double t) { double u = 1 - t; return 1 - u * u * u; }

    private sealed class Lambda : ITickable
    {
        private readonly Func<double, bool> _f;
        public Lambda(Func<double, bool> f) => _f = f;
        public bool Tick(double dt) => _f(dt);
    }
}
