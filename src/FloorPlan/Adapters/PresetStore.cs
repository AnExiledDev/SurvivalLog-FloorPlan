using System;
using System.Collections.Generic;
using System.IO;
using FloorPlan.Core;

namespace FloorPlan.Adapters;

/// <summary>
/// The presets, one folder per home in BepInEx/config/FloorPlan/presets, one file per preset in the same shape as a
/// home's layout file. A save writes a new file beside the old one and then swaps it in.
/// </summary>
internal sealed class PresetStore
{
    private readonly string _folder;
    private readonly Action<string> _log;

    public PresetStore(string folder, Action<string> log)
    {
        _folder = folder;
        _log = log;
    }

    /// <summary>Where a home's presets are, as the player finds them from the game folder.</summary>
    public static string ShownFolder(Home home) => "BepInEx/config/FloorPlan/presets/" + home.Key;

    /// <summary>The home's presets by name, in order; a file whose name can't be a preset's is skipped.</summary>
    public List<string> Names(Home home)
    {
        var names = new List<string>();

        try
        {
            var folder = FolderOf(home);

            if (!Directory.Exists(folder)) return names;

            foreach (var path in Directory.GetFiles(folder, "*.json"))
            {
                if (Presets.Clean(Path.GetFileNameWithoutExtension(path)) is { } name) names.Add(name);
            }
        }
        catch (Exception ex)
        {
            _log($"listing the presets for {home.English} failed: {ex.Message}");
        }

        names.Sort(StringComparer.CurrentCultureIgnoreCase);

        return names;
    }

    /// <summary>A preset's spots, or null when it can't be read.</summary>
    public IReadOnlyList<EditedSpot>? Read(Home home, string name)
    {
        try
        {
            var read = LayoutFile.Read(File.ReadAllText(PathOf(home, name)));

            if (read.Error != null)
            {
                _log($"preset {name} for {home.English} could not be read: {read.Error}");

                return null;
            }

            if (read.Skipped > 0) _log($"preset {name}: {read.Skipped} spot(s) could not be read and were left out");

            return read.Spots;
        }
        catch (Exception ex)
        {
            _log($"reading preset {name} for {home.English} failed: {ex.Message}");

            return null;
        }
    }

    public bool Save(FloorLayout layout, string name)
    {
        var path = PathOf(layout.Home, name);
        var temporary = path + ".tmp";

        try
        {
            Directory.CreateDirectory(FolderOf(layout.Home));
            File.WriteAllText(temporary, LayoutFile.Write(layout));
            File.Move(temporary, path, true);
            _log($"preset {name} saved for {layout.Home.English}: {layout.NewCount} new and {layout.ChangedCount} changed");

            return true;
        }
        catch (Exception ex)
        {
            _log($"saving preset {name} for {layout.Home.English} failed: {ex.Message}");

            return false;
        }
    }

    private string FolderOf(Home home) => Path.Combine(_folder, home.Key);

    private string PathOf(Home home, string name) => Path.Combine(FolderOf(home), name + ".json");
}
