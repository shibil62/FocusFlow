using FocusFlow.Data;
using FocusFlow.Models;
using FocusFlow.Utilities;

namespace FocusFlow.Services;

public enum FocusState { Idle, Running, Paused, Finished }

/// <summary>
/// Power Mode timer engine. The countdown is derived from wall-clock timestamps and the live state is persisted,
/// so a session survives minimising, sleeping or closing the app (same persisted format as the Java original).
/// Difference from the original, invisible to the user: instead of a 500 ms watchdog poll, one one-shot timer is armed
/// for the exact moment the session ends (and re-armed on resume); the host also calls Check() after system resume.
/// </summary>
public sealed class FocusService : Notifier
{
    private readonly FocusRepository _repo;
    private readonly SettingsService _settings;
    private readonly TaskService _tasks;
    private FocusState _state = FocusState.Idle;
    private long _plannedMs, _elapsedBefore, _resumedAt, _startedAt;
    private long? _taskId;
    private FocusSession? _last;
    private IDisposable? _finishTimer;

    /// <summary>Called when a session completes naturally (NotificationService.FocusFinished).</summary>
    public Action<FocusSession>? OnFinished;

    public FocusService(FocusRepository repo, SettingsService settings, TaskService tasks)
    {
        _repo = repo; _settings = settings; _tasks = tasks;
        Restore();
        ArmFinishTimer();
    }

    public FocusState State => _state;
    public long? TaskId => _taskId;
    public long PlannedMs => _plannedMs;
    public FocusSession? LastSession => _last;
    public bool IsActive => _state is FocusState.Running or FocusState.Paused;

    public long ElapsedMs()
    {
        long e = _elapsedBefore;
        if (_state == FocusState.Running) e += Time.Now() - _resumedAt;
        return Math.Max(0, Math.Min(e, _plannedMs));
    }
    public long RemainingMs() => Math.Max(0, _plannedMs - ElapsedMs());

    public void Start(int minutes, long? task)
    {
        _plannedMs = minutes * 60_000L;
        _elapsedBefore = 0;
        _startedAt = _resumedAt = Time.Now();
        _taskId = task;
        _state = FocusState.Running;
        _settings.SetQuiet(SettingKeys.FocusLastMinutes, minutes.ToString());
        if (task != null) _tasks.MarkInProgress(task.Value);
        Persist();
        ArmFinishTimer();
        Fire();
    }

    public void Pause()
    {
        if (_state != FocusState.Running) return;
        _elapsedBefore = ElapsedMs();
        _state = FocusState.Paused;
        Persist();
        ArmFinishTimer();
        Fire();
    }

    public void Resume()
    {
        if (_state != FocusState.Paused) return;
        _resumedAt = Time.Now();
        _state = FocusState.Running;
        Persist();
        ArmFinishTimer();
        Fire();
    }

    /// <summary>Restarts the countdown from the full duration and waits (paused) for the user to resume.</summary>
    public void Reset()
    {
        if (!IsActive) return;
        _elapsedBefore = 0;
        _startedAt = Time.Now();
        _state = FocusState.Paused;
        Persist();
        ArmFinishTimer();
        Fire();
    }

    /// <summary>Ends the session early. Anything focused for at least 30 seconds is saved.</summary>
    public void Stop()
    {
        if (!IsActive) return;
        long el = ElapsedMs();
        if (el >= 30_000) Record(el, false, Time.Now());
        _state = FocusState.Idle;
        ClearPersist();
        ArmFinishTimer();
        Fire();
    }

    public void Dismiss()
    {
        if (_state == FocusState.Finished) { _state = FocusState.Idle; Fire(); }
    }

    public void Reload()
    {
        _state = FocusState.Idle;
        ClearPersist();
        ArmFinishTimer();
        Fire();
    }

    /// <summary>Finishes the session if its time is up. Safe to call at any time (e.g. after waking from sleep).</summary>
    public void Check()
    {
        if (_state == FocusState.Running && RemainingMs() <= 0) Finish(Time.Now());
        else ArmFinishTimer();
    }

    private void ArmFinishTimer()
    {
        _finishTimer?.Dispose();
        _finishTimer = null;
        if (_state != FocusState.Running) return;
        long rem = RemainingMs();
        _finishTimer = Scheduler.After(TimeSpan.FromMilliseconds(rem + 5), () =>
        {
            void Run() => Check();
            if (Dispatch == null) Run(); else Dispatch(Run);
        });
    }

    private void Finish(long endedAt)
    {
        _finishTimer?.Dispose(); _finishTimer = null;
        _elapsedBefore = _plannedMs;
        Record(_plannedMs, true, endedAt);
        _state = FocusState.Finished;
        ClearPersist();
        Fire();
        if (_last != null) OnFinished?.Invoke(_last);
    }

    private void Record(long actualMs, bool completed, long endedAt)
    {
        var s = new FocusSession
        {
            TaskId = _taskId, StartedAt = _startedAt, EndedAt = endedAt,
            PlannedSeconds = (int)(_plannedMs / 1000), ActualSeconds = (int)(actualMs / 1000), Completed = completed
        };
        _repo.Insert(s);
        _last = s;
    }

    // ------------------------------------------------------------ persistence

    private static string StateName(FocusState s) => s.ToString().ToUpperInvariant();

    private void Persist() =>
        _settings.SetQuiet(SettingKeys.FocusActive, string.Join("|", StateName(_state), _plannedMs, _elapsedBefore, _resumedAt, _startedAt,
            _taskId == null ? "" : _taskId.Value.ToString()));

    private void ClearPersist() => _settings.RemoveQuiet(SettingKeys.FocusActive);

    private void Restore()
    {
        var v = _settings.GetOrNull(SettingKeys.FocusActive);
        if (string.IsNullOrWhiteSpace(v)) return;
        try
        {
            var p = v.Split('|');
            if (p.Length < 6) throw new FormatException();
            var st = Enum.Parse<FocusState>(p[0], ignoreCase: true);
            _plannedMs = long.Parse(p[1]);
            _elapsedBefore = long.Parse(p[2]);
            _resumedAt = long.Parse(p[3]);
            _startedAt = long.Parse(p[4]);
            _taskId = p[5].Length == 0 ? null : long.Parse(p[5]);
            if (st == FocusState.Running)
            {
                long total = _elapsedBefore + (Time.Now() - _resumedAt);
                if (total >= _plannedMs)
                {
                    // It ran out while the app was closed: record it and show the completion screen.
                    long origElapsed = long.Parse(p[2]);
                    _elapsedBefore = _plannedMs;
                    Record(_plannedMs, true, _resumedAt + (_plannedMs - origElapsed));
                    _state = FocusState.Finished;
                    ClearPersist();
                }
                else _state = FocusState.Running;
            }
            else if (st == FocusState.Paused) _state = FocusState.Paused;
            else ClearPersist();
        }
        catch
        {
            _state = FocusState.Idle;
            ClearPersist();
        }
    }

    // ---------------------------------------------------------------- queries

    public List<FocusSession> Sessions() => _repo.FindAll();
    public long SecondsBetween(DateTime from, DateTime to) => _repo.SecondsBetween(Time.Ms(from), Time.Ms(to));
}
