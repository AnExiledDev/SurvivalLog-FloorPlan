using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// Runs the path check on the editor's draft. A check starts once the draft has rested for a moment, runs a little each
/// frame, and is dropped when the draft changes again, so only the newest draft is reported. While nothing changed
/// and while the editor is closed it does no work.
/// </summary>
/// <remarks>
/// When the copy of the floor can't be made or never settles, or a check throws, it reports "not available" once and
/// logs one line, and the caller keeps its own check. It stays that way until it is closed and opened again. It never
/// reports a floor as clear because the check failed.
/// </remarks>
public sealed class PathRunner
{
    /// <summary>How long the draft must stay the same before a check starts.</summary>
    public const double RestSeconds = 0.25;

    /// <summary>The most time a check takes in one frame.</summary>
    public const double FrameBudgetSeconds = 0.002;

    /// <summary>How many frames the copy may take to settle before the check gives up.</summary>
    public const int SettleFrameLimit = 120;

    private enum Stage
    {
        Closed,
        Idle,
        Resting,
        Settling,
        Checking,
        Failed,
    }

    private readonly Func<IPathCopy?> _open;
    private readonly Func<double> _clock;
    private readonly Action<string> _log;
    private readonly Action<PathReport> _report;
    private readonly HashSet<string> _logged = new();
    private Stage _stage = Stage.Closed;
    private IPathCopy? _copy;
    private PathFloor? _floor;
    private double _changedAt;
    private int _frames;
    private IEnumerator<PathReport?>? _steps;

    /// <param name="open">Makes the copy of the current home's floor, or gives null when it can't.</param>
    /// <param name="clock">Seconds, from any start.</param>
    /// <param name="log">Writes one line to the log.</param>
    /// <param name="report">Takes each finished check.</param>
    public PathRunner(Func<IPathCopy?> open, Func<double> clock, Action<string> log, Action<PathReport> report)
    {
        _open = open;
        _clock = clock;
        _log = log;
        _report = report;
    }

    public bool IsOpen => _stage != Stage.Closed;

    /// <summary>Whether a check is waiting or running.</summary>
    public bool IsBusy => _stage is Stage.Resting or Stage.Settling or Stage.Checking;

    /// <summary>Whether the check gave up until the next open.</summary>
    public bool HasFailed => _stage == Stage.Failed;

    /// <summary>Starts taking drafts. The copy is made when the first check needs it.</summary>
    public void Open()
    {
        if (_stage == Stage.Closed) _stage = Stage.Idle;
    }

    /// <summary>Gives the newest draft of the floor. The same draft again is ignored.</summary>
    public void DraftChanged(PathFloor floor)
    {
        if (_stage is Stage.Closed or Stage.Failed) return;
        if (_floor != null && _floor.SameAs(floor)) return;

        DropCheck();
        _floor = floor;
        _changedAt = _clock();
        _stage = Stage.Resting;
    }

    /// <summary>Called once a frame.</summary>
    public void Tick()
    {
        if (_stage is Stage.Closed or Stage.Idle or Stage.Failed) return;

        try
        {
            Step();
        }
        catch (Exception ex)
        {
            Fail("the check failed: " + ex.Message);
        }
    }

    /// <summary>Drops any check and removes the copy. Opening again starts fresh.</summary>
    public void Close()
    {
        DropCheck();
        CloseCopy();
        _floor = null;
        _logged.Clear();
        _stage = Stage.Closed;
    }

    private void Step()
    {
        if (_copy != null && !_copy.IsAlive)
        {
            // The home changed under the copy. The draft belongs to the old home, so wait for the next one.
            _log("the home changed, the path check starts over");
            DropCheck();
            CloseCopy();
            _floor = null;
            _stage = Stage.Idle;

            return;
        }

        switch (_stage)
        {
            case Stage.Resting:
                if (_clock() - _changedAt >= RestSeconds) StartCheck();

                break;
            case Stage.Settling:
                Settle();

                break;
            case Stage.Checking:
                RunSteps();

                break;
        }
    }

    private void StartCheck()
    {
        _copy ??= _open();

        if (_copy == null)
        {
            Fail("the home's walkable floor could not be copied");

            return;
        }

        _copy.Apply(_floor!);
        _frames = 0;
        _stage = Stage.Settling;
    }

    private void Settle()
    {
        var copy = _copy!;
        var state = copy.Settle();

        _frames++;

        switch (state)
        {
            case PathSettle.Failed:
                Fail("the copied floor could not take the draft");

                return;
            case PathSettle.Waiting when _frames >= SettleFrameLimit:
                Fail($"the copied floor did not settle in {SettleFrameLimit} frames");

                return;
            case PathSettle.Ready:
                _steps = new PathCheck(_floor!, copy.Game, copy.Draft, copy.Blockers).Run().GetEnumerator();
                _stage = Stage.Checking;
                RunSteps();

                return;
        }
    }

    private void RunSteps()
    {
        var steps = _steps!;
        var start = _clock();

        while (true)
        {
            if (!steps.MoveNext())
            {
                Fail("the check ended with no result");

                return;
            }

            if (steps.Current is { } report)
            {
                DropCheck();
                _stage = Stage.Idle;

                if (!report.Available) LogOnce(report.Reason ?? "the check could not run");

                _report(report);

                return;
            }

            if (_clock() - start >= FrameBudgetSeconds) return;
        }
    }

    private void Fail(string reason)
    {
        LogOnce(reason);
        DropCheck();
        CloseCopy();
        _stage = Stage.Failed;
        _report(PathReport.NotAvailable(reason));
    }

    private void LogOnce(string reason)
    {
        if (_logged.Add(reason)) _log("path check not available, the plain floor check is used: " + reason);
    }

    private void DropCheck()
    {
        _steps?.Dispose();
        _steps = null;
    }

    private void CloseCopy()
    {
        if (_copy == null) return;

        try
        {
            _copy.Close();
        }
        catch (Exception ex)
        {
            _log("closing the path check's copy of the floor failed: " + ex.Message);
        }

        _copy = null;
    }
}
