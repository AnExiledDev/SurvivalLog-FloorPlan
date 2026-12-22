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
    [InlineData("""{ "format": 99, "spots": [] }""")]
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

    private IEnumerable<string> OtherFiles() => Directory.GetFiles(_folder).Where(path => path != LayoutPath);
}
