using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using FloorPlan.Core;

namespace FloorPlan.Adapters;

/// <summary>
/// The layout files, one per home, in BepInEx/config/FloorPlan. A save writes a new file beside the old one and then
/// swaps it in, so a crash mid-save leaves the last good file. A file that could not be read whole stays where it is until
/// a save replaces it, and that save first puts it aside under a new name.
/// </summary>
internal sealed class LayoutStore
{
    private readonly string _folder;
    private readonly Action<string> _log;

    /// <summary>The files on disk that hold something the loaded layout does not.</summary>
    private readonly HashSet<string> _notReadWhole = new();

    public LayoutStore(string folder, Action<string> log)
    {
        _folder = folder;
        _log = log;
    }

    /// <summary>Where a home's file is, as the player finds it from the game folder.</summary>
    public static string ShownPath(Home home) => "BepInEx/config/FloorPlan/" + home.FileName;

    public FloorLayout Load(Home home)
    {
        var path = PathOf(home);

        try
        {
            if (!File.Exists(path)) return new FloorLayout(home);

            var read = LayoutFile.Read(File.ReadAllText(path));

            if (read.Error != null)
            {
                _notReadWhole.Add(path);
                _log($"{home.FileName} could not be read ({read.Error}), starting an empty layout");

                return new FloorLayout(home);
            }

            if (read.Skipped > 0)
            {
                _notReadWhole.Add(path);
                _log($"{home.FileName}: {read.Skipped} spot(s) could not be read and were left out");
            }

            _log($"{home.FileName}: {read.Spots.Count} spot(s) loaded");

            return new FloorLayout(home, read.Spots, read.HighestNumber);
        }
        catch (Exception ex)
        {
            _notReadWhole.Add(path);
            _log($"loading {home.FileName} failed, starting an empty layout: {ex}");

            return new FloorLayout(home);
        }
    }

    public bool Save(FloorLayout layout)
    {
        var path = PathOf(layout.Home);
        var temporary = path + ".tmp";

        try
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(temporary, LayoutFile.Write(layout));
            PutAside(path);
            File.Move(temporary, path, true);

            return true;
        }
        catch (Exception ex)
        {
            _log($"saving {layout.Home.FileName} failed: {ex.Message}");

            return false;
        }
    }

    /// <summary>Moves a file that was not read whole out of the way. When that fails it throws, so the save does too.</summary>
    private void PutAside(string path)
    {
        if (!_notReadWhole.Contains(path)) return;

        if (File.Exists(path))
        {
            var kept = path + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

            File.Move(path, kept);
            _log($"the {Path.GetFileName(path)} that could not be read whole is kept as {Path.GetFileName(kept)}");
        }

        _notReadWhole.Remove(path);
    }

    private string PathOf(Home home) => Path.Combine(_folder, home.FileName);
}
