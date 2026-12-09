using System.Diagnostics;
using System.Windows.Media;
using FocusFlow.Animation;

namespace FocusFlow.App.Ui;

/// <summary>
/// Drives the shared Animator from WPF's render loop. Frames are only requested while something is animating:
/// Animator.Wake hooks CompositionTarget.Rendering, Animator.Sleep unhooks it, so an idle app receives no frame callbacks
/// (the same zero-CPU-when-idle behaviour as the Java Animator's self-stopping timer).
/// </summary>
internal static class AnimationHost
{
    private static bool _hooked;
    private static long _last;

    public static void Install()
    {
        Animator.Wake = Start;
        Animator.Sleep = Stop;
    }

    private static void Start()
    {
        if (_hooked) return;
        _hooked = true;
        _last = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += OnFrame;
    }

    private static void Stop()
    {
        if (!_hooked) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private static void OnFrame(object? sender, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        double dt = (now - _last) / (double)Stopwatch.Frequency;
        _last = now;
        if (dt <= 0) return;
        Animator.Step(dt);
    }
}
