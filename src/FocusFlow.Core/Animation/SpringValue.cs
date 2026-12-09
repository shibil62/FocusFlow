namespace FocusFlow.Animation;

/// <summary>
/// Spring-driven number described the Apple way: "response" (seconds) and "damping" (1.0 = no overshoot).
/// Direct port of the Java SpringValue, including the sub-stepped integrator and settle thresholds, so every
/// spring (hover, press, toggle, sheet, charts, widget lens...) moves exactly as before. Retargeting keeps
/// value and velocity, so motion is always interruptible.
/// </summary>
public sealed class SpringValue : ITickable
{
    public double Value, Target, Velocity;
    private readonly double _omega, _zeta;
    private readonly Action _onChange;
    private bool _running;
    private Action? _onSettled;

    public SpringValue(double initial, double response, double damping, Action onChange)
    {
        Value = Target = initial;
        _omega = 2 * Math.PI / response;
        _zeta = damping;
        _onChange = onChange;
    }

    public SpringValue OnSettled(Action r) { _onSettled = r; return this; }

    public void To(double t)
    {
        Target = t;
        if (Animator.ReduceMotion)
        {
            Value = t; Velocity = 0;
            _onChange();
            _onSettled?.Invoke();
            return;
        }
        if (!_running) { _running = true; Animator.Run(this); }
    }

    public void Snap(double v) { Value = Target = v; Velocity = 0; }
    public bool IsAnimating => _running;

    public bool Tick(double dt)
    {
        double k = _omega * _omega, c = 2 * _zeta * _omega;
        int steps = Math.Max(1, (int)Math.Ceiling(dt / 0.004));
        double h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            double a = -k * (Value - Target) - c * Velocity;
            Velocity += a * h;
            Value += Velocity * h;
        }
        bool settled = Math.Abs(Value - Target) < 0.0008 && Math.Abs(Velocity) < 0.0008;
        if (settled) { Value = Target; Velocity = 0; _running = false; }
        _onChange();
        if (settled) _onSettled?.Invoke();
        return !settled;
    }
}
