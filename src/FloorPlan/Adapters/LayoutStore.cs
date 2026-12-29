using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using FloorPlan.Core;

namespace FloorPlan.Adapters;

/// <summary>
/// The layout files, one per home, in BepInEx/config/FloorPlan. A save writes a new file beside the old one and then
/// swaps it in, so a crash mid-save leaves the last good file. A file that could not be read whole stays where it is until
/// a save replaces it, and that save first puts it aside under a new name. A file from a newer Floor Plan is never
/// touched, and that home's layout is not saved.
/// </summary>
/// <remarks>
/// While the player drags, a change asks for a save soon (<see cref="SaveSoon"/>): the file is written once, a moment
/// after the last change, by a worker thread from a copy of the text, so the game never waits on the disk. Done, leaving
/// and quitting call <see cref="Flush"/>, which writes at once. A failed write is logged and tried again.
/// </remarks>
internal sealed class LayoutStore
{
    /// <summary>A save asked for with <see cref="SaveSoon"/> is written this many seconds after the last change.</summary>
    public const double Delay = 1.0;

    /// <summary>A write that failed is tried again after this many seconds.</summary>
    public const double RetryDelay = 5.0;

    /// <summary>How long a save that must happen now waits for a write already under way, in milliseconds.</summary>
    private const int WriteWait = 3000;

    private readonly string _folder;
    private readonly Action<string> _log;

    /// <summary>The files on disk that hold something the loaded layout does not.</summary>
    private readonly HashSet<string> _notReadWhole = new();

    /// <summary>The files of a format this version does not know. They are left exactly as they are.</summary>
    private readonly HashSet<string> _refused = new();

    private readonly HashSet<string> _toldRefused = new();
    private readonly Dictionary<string, Waiting> _waiting = new();
    private readonly HashSet<string> _failing = new();
    private InFlight? _inFlight;

    /// <summary>The clock as last given, for the time of a retry after a save that was not given one.</summary>
    private double _lastNow;

    public LayoutStore(string folder, Action<string> log)
    {
        _folder = folder;
        _log = log;
    }

    /// <summary>Whether a save waits to be written or is being written: only then does <see cref="Tick"/> need calling.</summary>
    public bool IsWaiting => _waiting.Count > 0 || _inFlight != null;

    /// <summary>Whether the last write of some home failed and has not worked since.</summary>
    public bool HasFailed => _failing.Count > 0;

    /// <summary>Where a home's file is, as the player finds it from the game folder.</summary>
    public static string ShownPath(Home home) => "BepInEx/config/FloorPlan/" + home.FileName;

    /// <summary>Whether the home's file is of a format this version does not know, so its layout is never saved.</summary>
    public bool IsRefused(Home home) => _refused.Contains(PathOf(home));

    public FloorLayout Load(Home home)
    {
        var path = PathOf(home);

        try
        {
            if (!File.Exists(path)) return new FloorLayout(home);

            var read = LayoutFile.Read(File.ReadAllText(path));

            if (read.IsUnknownFormat && read.FileFormat is { } format)
            {
                _refused.Add(path);
                _log($"{home.FileName} is format {format}, which this version does not know. It is left as it is, and this home's layout will not be saved");

                return new FloorLayout(home);
            }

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

    /// <summary>Writes the layout now, after any write under way. A save waiting for the same home is no longer needed.</summary>
    public bool Save(FloorLayout layout)
    {
        var path = PathOf(layout.Home);

        _waiting.Remove(path);

        if (IsRefusedTold(path, layout.Home)) return false;

        FinishWrite(WriteWait);

        var result = Write(_folder, path, LayoutFile.Write(layout), _notReadWhole.Contains(path));

        return Finish(path, layout, result, now: null);
    }

    /// <summary>
    /// Asks for the layout to be saved <see cref="Delay"/> seconds from now. Each change moves that time on, so a drag
    /// writes the file once, after it ends. Now is any clock in seconds, the same one <see cref="Tick"/> is given.
    /// </summary>
    public void SaveSoon(FloorLayout layout, double now)
    {
        var path = PathOf(layout.Home);

        _lastNow = now;

        if (IsRefusedTold(path, layout.Home)) return;

        _waiting[path] = new Waiting(layout, now + Delay);
    }

    /// <summary>
    /// Writes what is due. Call it every frame while <see cref="IsWaiting"/>, and not otherwise. One write runs at a time,
    /// on a worker; its result is taken here, so the log is only ever written from the game's thread.
    /// </summary>
    public void Tick(double now)
    {
        _lastNow = now;

        if (_inFlight is { } running)
        {
            if (!running.Task.IsCompleted) return;

            _inFlight = null;
            Finish(running.Path, running.Layout, running.Task.Result, now);
        }

        foreach (var (path, waiting) in _waiting)
        {
            if (waiting.Due > now) continue;

            var text = LayoutFile.Write(waiting.Layout);
            var putAside = _notReadWhole.Contains(path);

            _waiting.Remove(path);
            _inFlight = new InFlight(path, waiting.Layout, Task.Run(() => Write(_folder, path, text, putAside)));

            return;
        }
    }

    /// <summary>
    /// Writes every save that waits, now, after any write under way. For Done, leaving the home and quitting. False when
    /// any of them failed; those are tried again later.
    /// </summary>
    public bool Flush()
    {
        var isSaved = FinishWrite(WriteWait);

        foreach (var waiting in new List<Waiting>(_waiting.Values))
        {
            if (!Save(waiting.Layout)) isSaved = false;
        }

        return isSaved;
    }

    /// <summary>Waits up to that long for a write under way and takes its result. False when it failed or is still going.</summary>
    public bool FinishWrite(int milliseconds)
    {
        if (_inFlight is not { } running) return true;

        try
        {
            if (!running.Task.Wait(milliseconds)) return false;
        }
        catch (AggregateException)
        {
            // Write catches everything itself; a fault here still counts as a failed write below.
        }

        _inFlight = null;

        return Finish(running.Path, running.Layout, running.Task.IsCompletedSuccessfully ? running.Task.Result : new WriteResult(false, null, "the write did not finish"), now: null);
    }

    /// <summary>Takes a write's result on the game's thread: logs it, and on a failure has the layout written again later.</summary>
    private bool Finish(string path, FloorLayout layout, WriteResult result, double? now)
    {
        var name = Path.GetFileName(path);

        if (result.KeptAs != null)
        {
            _notReadWhole.Remove(path);
            _log($"the {name} that could not be read whole is kept as {result.KeptAs}");
        }

        if (result.IsSaved)
        {
            if (_failing.Remove(path)) _log($"{name} saved after an earlier failure");

            return true;
        }

        if (_failing.Add(path)) _log($"saving {name} failed, trying again in {RetryDelay:0} seconds: {result.Error}");

        if (!_waiting.ContainsKey(path)) _waiting[path] = new Waiting(layout, (now ?? _lastNow) + RetryDelay);

        return false;
    }

    private bool IsRefusedTold(string path, Home home)
    {
        if (!_refused.Contains(path)) return false;

        if (_toldRefused.Add(path)) _log($"{home.FileName} is of a format this version does not know, so the layout is not saved");

        return true;
    }

    /// <summary>
    /// Writes the text to the file. It runs on a worker, so it logs nothing and changes nothing but the files: it says
    /// what happened instead. A file that was not read whole is first moved aside, and when that fails nothing is written.
    /// </summary>
    private static WriteResult Write(string folder, string path, string text, bool putAside)
    {
        var temporary = path + ".tmp";
        string? keptAs = null;

        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(temporary, text);

            if (putAside && File.Exists(path))
            {
                var kept = path + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

                File.Move(path, kept);
                keptAs = Path.GetFileName(kept);
            }

            File.Move(temporary, path, true);

            return new WriteResult(true, keptAs, null);
        }
        catch (Exception ex)
        {
            return new WriteResult(false, keptAs, ex.Message);
        }
    }

    private string PathOf(Home home) => Path.Combine(_folder, home.FileName);

    private sealed record Waiting(FloorLayout Layout, double Due);

    private sealed record InFlight(string Path, FloorLayout Layout, Task<WriteResult> Task);

    private sealed record WriteResult(bool IsSaved, string? KeptAs, string? Error);
}
