using FloorPlan.Adapters;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>A layout file that can't be read, or only in part, is still the player's work: no save may be the end of it.</summary>
public sealed class LayoutStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("floor-plan-tests-").FullName;
    private readonly List<string> _log = new();
    private readonly LayoutStore _store;

    public LayoutStoreTests()
    {
        _store = new LayoutStore(_folder, _log.Add);
    }

    private string LayoutPath => Path.Combine(_folder, Homes.WageSlave.FileName);

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "format": "1", "spots": [] }""")]
    [InlineData("""{ "format": 1, "spots": [{ "name": "one bad spot" }] }""")]
    public void A_file_that_was_not_read_whole_is_kept_when_a_save_replaces_it(string text)
    {
        File.WriteAllText(LayoutPath, text);

        var layout = _store.Load(Homes.WageSlave);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));

        Assert.True(_store.Save(layout));
        Assert.Single(_store.Load(Homes.WageSlave).Spots);
        Assert.Contains(OtherFiles(), path => File.ReadAllText(path) == text);
    }

    [Fact]
    public void A_file_that_could_not_be_opened_is_kept_when_a_save_replaces_it()
    {
        const string text = """{ "format": 1, "spots": [] }""";

        File.WriteAllText(LayoutPath, text);

        FloorLayout layout;

        using (new FileStream(LayoutPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            layout = _store.Load(Homes.WageSlave);
        }

        Assert.True(_store.Save(layout));
        Assert.Contains(OtherFiles(), path => File.ReadAllText(path) == text);
    }

    [Fact]
    public void A_file_that_was_read_whole_is_replaced_with_no_copy_kept()
    {
        var layout = _store.Load(Homes.WageSlave);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));

        Assert.True(_store.Save(layout));
        Assert.True(_store.Save(_store.Load(Homes.WageSlave)));
        Assert.Empty(OtherFiles());
    }

    [Fact]
    public void A_file_from_a_newer_version_is_never_touched_and_its_layout_never_saved()
    {
        const string text = """{ "format": 99, "spots": [{ "what": "a newer version's spot" }] }""";

        File.WriteAllText(LayoutPath, text);

        var layout = _store.Load(Homes.WageSlave);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));

        Assert.True(_store.IsRefused(Homes.WageSlave));
        Assert.False(_store.Save(layout));

        _store.SaveSoon(layout, 0);
        _store.Tick(10);

        Assert.True(_store.FinishWrite(5000));
        Assert.False(_store.IsWaiting);
        Assert.Equal(text, File.ReadAllText(LayoutPath));
        Assert.Empty(OtherFiles());
    }

    [Fact]
    public void Ten_quick_changes_write_the_file_once_after_the_last()
    {
        var layout = _store.Load(Homes.WageSlave);

        for (var i = 0; i < 10; i++)
        {
            layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(i, 0, 0, 0, 0, 0));
            _store.SaveSoon(layout, i / 10.0);
            _store.Tick(i / 10.0);
        }

        // Not yet: the last change was at 0.9.
        _store.Tick(0.9 + LayoutStore.Delay - 0.01);

        Assert.False(File.Exists(LayoutPath));

        _store.Tick(0.9 + LayoutStore.Delay);

        Assert.True(_store.FinishWrite(5000));
        Assert.Equal(10, _store.Load(Homes.WageSlave).Spots.Count);

        // Nothing more is written: a file taken away stays away.
        File.Delete(LayoutPath);
        _store.Tick(100);
        _store.FinishWrite(5000);
        _store.Tick(200);

        Assert.False(_store.IsWaiting);
        Assert.False(File.Exists(LayoutPath));
    }

    [Fact]
    public void Done_writes_at_once()
    {
        var layout = _store.Load(Homes.WageSlave);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));
        _store.SaveSoon(layout, 0);

        Assert.True(_store.Flush());
        Assert.False(_store.IsWaiting);
        Assert.Single(_store.Load(Homes.WageSlave).Spots);
    }

    [Fact]
    public void A_change_made_while_a_write_runs_is_saved_too()
    {
        var layout = _store.Load(Homes.WageSlave);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));
        _store.SaveSoon(layout, 0);
        _store.Tick(LayoutStore.Delay);
        layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(1, 0, 0, 0, 0, 0));
        _store.SaveSoon(layout, LayoutStore.Delay);

        Assert.True(_store.Flush());
        Assert.Equal(2, _store.Load(Homes.WageSlave).Spots.Count);
    }

    [Fact]
    public void A_failed_write_is_reported_and_tried_again()
    {
        var layout = _store.Load(Homes.WageSlave);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));

        // A folder where the file belongs: the file cannot go in.
        Directory.CreateDirectory(LayoutPath);
        _store.SaveSoon(layout, 0);
        _store.Tick(LayoutStore.Delay);
        _store.FinishWrite(5000);

        Assert.True(_store.HasFailed);
        Assert.True(_store.IsWaiting);
        Assert.Contains(_log, line => line.Contains("failed", StringComparison.Ordinal));

        Directory.Delete(LayoutPath);
        _store.Tick(LayoutStore.Delay + LayoutStore.RetryDelay - 0.01);

        Assert.False(File.Exists(LayoutPath));

        _store.Tick(LayoutStore.Delay + LayoutStore.RetryDelay);
        _store.FinishWrite(5000);

        Assert.False(_store.HasFailed);
        Assert.False(_store.IsWaiting);
        Assert.Single(_store.Load(Homes.WageSlave).Spots);
    }

    [Fact]
    public void A_failed_save_on_Done_says_so_and_is_tried_again_later()
    {
        var layout = _store.Load(Homes.WageSlave);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));
        Directory.CreateDirectory(LayoutPath);
        _store.SaveSoon(layout, 0);

        Assert.False(_store.Flush());
        Assert.True(_store.IsWaiting);

        Directory.Delete(LayoutPath);
        _store.Tick(LayoutStore.RetryDelay);
        _store.FinishWrite(5000);

        Assert.False(_store.HasFailed);
        Assert.Single(_store.Load(Homes.WageSlave).Spots);
    }

    private IEnumerable<string> OtherFiles() => Directory.GetFiles(_folder).Where(path => path != LayoutPath);
}
