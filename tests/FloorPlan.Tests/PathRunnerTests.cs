using System;
using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// The runner checks the editor's draft once it has rested, a little each frame, and only ever reports the newest
/// draft. When the copy of the floor can't be had it says the check is not available, once, and never that the floor is
/// clear.
/// </summary>
public class PathRunnerTests
{
    private const double Frame = 1.0 / 60;

    /// <summary>What one pathfinder question costs on the fake clock. The fourth uses up a frame's budget.</summary>
    private const double QuestionCost = 0.0006;

    private static readonly FloorRect Room = new(0, 0, 4, 4);
    private static readonly PathAnchor Door = new("Door", new Point3(2, 0, 0.3));

    /// <summary>A closed pen in the north east corner of the room.</summary>
    private static readonly TurnedBox[] Pen = { TurnedBox.Of(new FloorRect(2.9, 2.9, 3.1, 4), 0, 2.5), TurnedBox.Of(new FloorRect(3.1, 2.9, 4, 3.1), 0, 2.5) };

    private static readonly PathFloor OpenDraft = Draft(Piece("A", 1, 1));
    private static readonly PathFloor PenDraft = Draft(Piece("B", 3.55, 3.55));

    [Fact]
    public void A_check_waits_until_the_draft_has_rested()
    {
        var run = new Run();

        run.Runner.DraftChanged(OpenDraft);
        run.TickFor(PathRunner.RestSeconds - 0.05);

        Assert.Equal(0, run.Opens);
        Assert.Empty(run.Reports);

        run.TickUntilReport();

        Assert.Equal(new[] { OpenDraft }, run.Copies.Select(c => c.Applied));
        Assert.True(Assert.Single(run.Reports).Available);
    }

    [Fact]
    public void A_draft_that_keeps_changing_is_not_checked_until_it_stops()
    {
        var run = new Run();

        for (var i = 0; i < 10; i++)
        {
            run.Runner.DraftChanged(i % 2 == 0 ? PenDraft : OpenDraft);
            run.TickFor(0.1);
        }

        Assert.Equal(0, run.Opens);

        run.TickUntilReport();

        Assert.Empty(Assert.Single(run.Reports).Unusable);
    }

    [Fact]
    public void A_check_is_spread_over_frames_within_the_budget()
    {
        var run = new Run();
        var mostInOneFrame = 0;
        var framesChecking = 0;

        run.Runner.DraftChanged(OpenDraft);

        while (run.Reports.Count == 0 && run.Clock.Now < 60)
        {
            var before = run.Questions;

            run.Tick();

            var asked = run.Questions - before;

            mostInOneFrame = Math.Max(mostInOneFrame, asked);

            if (asked > 0) framesChecking++;
        }

        Assert.Single(run.Reports);
        Assert.InRange(mostInOneFrame, 1, (int)Math.Ceiling(PathRunner.FrameBudgetSeconds / QuestionCost));
        Assert.True(framesChecking > 10);
    }

    [Fact]
    public void A_new_draft_drops_the_running_check_and_only_the_new_one_is_reported()
    {
        var run = new Run();

        run.Runner.DraftChanged(OpenDraft);
        run.TickUntil(() => run.Questions > 20);

        Assert.True(run.Runner.IsBusy);
        Assert.Empty(run.Reports);

        run.Runner.DraftChanged(PenDraft);
        run.TickUntilReport();
        run.TickFor(2);

        var report = Assert.Single(run.Reports);

        Assert.Equal(new[] { "B" }, report.Unusable);
        Assert.Same(PenDraft, run.Copies.Last().Applied);
    }

    [Fact]
    public void The_same_draft_again_does_no_work()
    {
        var run = new Run();

        run.Runner.DraftChanged(OpenDraft);
        run.TickUntilReport();

        var asked = run.Questions;

        run.Runner.DraftChanged(OpenDraft with { });
        run.TickFor(2);

        Assert.Single(run.Reports);
        Assert.Equal(asked, run.Questions);
        Assert.False(run.Runner.IsBusy);
    }

    [Fact]
    public void A_closed_editor_does_no_work()
    {
        var run = new Run(open: false);

        run.Runner.DraftChanged(OpenDraft);
        run.TickFor(2);

        Assert.Equal(0, run.Opens);
        Assert.Empty(run.Reports);
        Assert.False(run.Runner.IsOpen);
    }

    [Fact]
    public void A_copy_that_cannot_be_made_reports_not_available_with_one_log_line()
    {
        var run = new Run(makeCopy: _ => null);

        run.Runner.DraftChanged(OpenDraft);
        run.TickUntilReport();
        run.Runner.DraftChanged(PenDraft);
        run.TickFor(2);

        var report = Assert.Single(run.Reports);

        Assert.False(report.Available);
        Assert.Empty(report.Unusable);
        Assert.Single(run.Log);
        Assert.True(run.Runner.HasFailed);
    }

    [Fact]
    public void A_copy_that_never_settles_reports_not_available_and_is_removed()
    {
        var run = new Run(makeCopy: world => new FakeCopy(world) { SettleFrames = int.MaxValue });

        run.Runner.DraftChanged(OpenDraft);
        run.TickFor(PathRunner.RestSeconds + (PathRunner.SettleFrameLimit - 2) * Frame);

        Assert.Empty(run.Reports);

        run.TickFor(1);

        Assert.False(Assert.Single(run.Reports).Available);
        Assert.Single(run.Log);
        Assert.True(Assert.Single(run.Copies).IsClosed);
    }

    [Fact]
    public void A_copy_that_fails_to_settle_reports_not_available_and_is_removed()
    {
        var run = new Run(makeCopy: world => new FakeCopy(world) { FailsToSettle = true });

        run.Runner.DraftChanged(OpenDraft);
        run.TickUntilReport();

        Assert.False(Assert.Single(run.Reports).Available);
        Assert.Single(run.Log);
        Assert.True(Assert.Single(run.Copies).IsClosed);
    }

    [Fact]
    public void A_check_that_throws_reports_not_available_and_removes_the_copy()
    {
        var run = new Run();

        run.Runner.DraftChanged(OpenDraft);
        run.TickUntil(() => run.Questions > 5);
        run.Copies.Single().Throws = true;
        run.TickUntilReport();

        Assert.False(Assert.Single(run.Reports).Available);
        Assert.Single(run.Log);
        Assert.True(run.Copies.Single().IsClosed);
    }

    [Fact]
    public void A_copy_of_a_home_that_is_gone_is_removed_and_a_new_one_made_for_the_next_draft()
    {
        var run = new Run();

        run.Runner.DraftChanged(OpenDraft);
        run.TickUntilReport();
        run.Copies[0].IsAlive = false;
        run.Runner.DraftChanged(PenDraft);
        run.TickFor(1);

        Assert.True(run.Copies[0].IsClosed);
        Assert.Single(run.Reports);
        Assert.False(run.Runner.IsBusy);

        run.Runner.DraftChanged(PenDraft);
        run.TickUntilReport();

        Assert.Equal(2, run.Copies.Count);
        Assert.False(run.Copies[1].IsClosed);
        Assert.Equal(new[] { "B" }, run.Reports.Last().Unusable);
    }

    [Fact]
    public void Closing_removes_the_copy_and_opening_again_checks_from_scratch()
    {
        var run = new Run();

        run.Runner.DraftChanged(OpenDraft);
        run.TickUntilReport();
        run.Runner.Close();

        Assert.True(run.Copies[0].IsClosed);

        run.Runner.Open();
        run.Runner.DraftChanged(OpenDraft);
        run.TickUntilReport();

        Assert.Equal(2, run.Reports.Count);
        Assert.True(run.Reports[1].Available);
        Assert.False(run.Copies[1].IsClosed);
    }

    [Fact]
    public void Closing_twice_removes_the_copy_once_and_leaves_the_runner_closed()
    {
        var run = new Run();

        run.Runner.DraftChanged(OpenDraft);
        run.TickUntilReport();
        run.Runner.Close();
        run.Runner.Close();
        run.Runner.DraftChanged(PenDraft);
        run.TickFor(2);

        Assert.Equal(1, run.Copies[0].Closes);
        Assert.Single(run.Copies);
        Assert.Single(run.Reports);
        Assert.False(run.Runner.IsOpen);
    }

    [Fact]
    public void Closing_after_a_failure_lets_the_next_open_try_again()
    {
        var failing = true;
        var run = new Run(makeCopy: world => failing ? null : new FakeCopy(world));

        run.Runner.DraftChanged(OpenDraft);
        run.TickUntilReport();
        run.Runner.Close();
        failing = false;
        run.Runner.Open();
        run.Runner.DraftChanged(OpenDraft);
        run.TickUntilReport();

        Assert.False(run.Reports[0].Available);
        Assert.True(run.Reports[1].Available);
    }

    private static PathPiece Piece(string spot, double x, double z)
    {
        var pose = new Pose(x, 0, z, 0, 0, 0);

        return new PathPiece(spot, SlotTypes.Medium, pose, pose, new TurnedBox(x, 0.5, z, 0.1, 0.5, 0.1, 0), null, true);
    }

    private static PathFloor Draft(PathPiece piece) => new(1, 0, Room, new[] { piece }, new[] { Door });

    /// <summary>A runner over fake copies of one room, with a fake clock that each frame and each question moves on.</summary>
    private sealed class Run
    {
        private readonly Func<PathWorld, FakeCopy?> _makeCopy;
        private readonly PathWorld _world = new(Room, 0, 0.05, Pen);

        public Run(Func<PathWorld, FakeCopy?>? makeCopy = null, bool open = true)
        {
            _makeCopy = makeCopy ?? (world => new FakeCopy(world));
            Runner = new PathRunner(OpenCopy, () => Clock.Now, Log.Add, Reports.Add);

            if (open) Runner.Open();
        }

        public PathRunner Runner { get; }
        public FakeClock Clock { get; } = new();
        public List<string> Log { get; } = new();
        public List<PathReport> Reports { get; } = new();
        public List<FakeCopy> Copies { get; } = new();
        public int Opens { get; private set; }
        public int Questions => Copies.Sum(c => c.Questions);

        public void Tick()
        {
            Clock.Now += Frame;
            Runner.Tick();
        }

        public void TickFor(double seconds)
        {
            var end = Clock.Now + seconds;

            while (Clock.Now < end) Tick();
        }

        public void TickUntilReport()
        {
            var reports = Reports.Count;

            TickUntil(() => Reports.Count > reports);
        }

        public void TickUntil(Func<bool> done)
        {
            var end = Clock.Now + 60;

            while (!done())
            {
                Assert.True(Clock.Now < end, "the runner never got there");
                Tick();
            }
        }

        private IPathCopy? OpenCopy()
        {
            Opens++;

            var copy = _makeCopy(_world);

            if (copy == null) return null;

            copy.Clock = Clock;
            Copies.Add(copy);

            return copy;
        }
    }

    private sealed class FakeClock
    {
        public double Now { get; set; }
    }

    /// <summary>A copy over a fixed world, whose questions take time on the clock and can be made to throw.</summary>
    private sealed class FakeCopy : IPathCopy
    {
        private readonly Finder _finder;
        private int _frames;

        public FakeCopy(PathWorld world)
        {
            _finder = new Finder(this, world);
            Blockers = Pen.Select(box => new PathBlocker(null, box)).ToList();
        }

        public FakeClock Clock { get; set; } = new();
        public int SettleFrames { get; init; } = 3;
        public bool FailsToSettle { get; init; }
        public bool Throws { get; set; }
        public bool IsClosed { get; private set; }
        public PathFloor? Applied { get; private set; }
        public int Questions { get; set; }
        public IPathfinder Game => _finder;
        public IPathfinder Draft => _finder;
        public IReadOnlyList<PathBlocker> Blockers { get; }
        public bool IsAlive { get; set; } = true;

        public void Apply(PathFloor floor)
        {
            Applied = floor;
            _frames = 0;
        }

        public PathSettle Settle()
        {
            if (FailsToSettle) return PathSettle.Failed;

            return ++_frames >= SettleFrames ? PathSettle.Ready : PathSettle.Waiting;
        }

        public int Closes { get; private set; }

        public void Close()
        {
            IsClosed = true;
            Closes++;
        }

        private sealed class Finder : IPathfinder
        {
            private readonly FakeCopy _copy;
            private readonly PathWorld _world;

            public Finder(FakeCopy copy, PathWorld world)
            {
                _copy = copy;
                _world = world;
            }

            public Point3? Sample(Point3 near, double radius)
            {
                Ask();

                return _world.Sample(near, radius);
            }

            public PathEnd? Walk(Point3 from, Point3 to)
            {
                Ask();

                return _world.Walk(from, to);
            }

            private void Ask()
            {
                if (_copy.IsClosed) throw new InvalidOperationException("the copy is closed");
                if (_copy.Throws) throw new InvalidOperationException("the copy broke");

                _copy.Questions++;
                _copy.Clock.Now += QuestionCost;
            }
        }
    }
}
