using System;
using System.Globalization;

namespace FloorPlan.Core;

/// <summary>
/// A spot made for one piece placed freely: which home, its type, floor and surface, where it is, and how it is turned
/// and tilted. Copy tells apart two pieces put at the same place, which would otherwise get the same name.
/// </summary>
public sealed record FreeSpot(string HomeKey, int Type, int Map, Surface Surface, Pose Pose, int Copy = 0);

/// <summary>
/// A one-piece spot's name holds all of it, so a save carries its own free pieces: the game saves a piece with its
/// spot's name only. The name is FloorPlanPiece_(home)_(type)_(floor)_(surface)_(x)_(y)_(z)_(turn)_(tilt)_(copy), with
/// x, y and z in centimeters ("m" for minus) and the turn and tilt in whole degrees. The marker matches no game spot,
/// no FloorPlan_ spot and no free spot of the older kind, which had no surface or tilt.
/// </summary>
public static class FreeSpotName
{
    public const string Marker = "FloorPlanPiece_";

    private const char Separator = '_';

    /// <summary>How many parts follow the marker.</summary>
    private const int Parts = 10;

    /// <summary>The highest copy number a name may have.</summary>
    public const int MaxCopy = 999;

    /// <summary>The spot's name, after <see cref="Rounded"/>.</summary>
    public static string Write(FreeSpot spot)
    {
        var rounded = Rounded(spot);
        var pose = rounded.Pose;

        return Marker + string.Join(Separator,
            rounded.HomeKey,
            Number(rounded.Type),
            Number(rounded.Map),
            Letter(rounded.Surface).ToString(),
            Centimeters(pose.X),
            Centimeters(pose.Y),
            Centimeters(pose.Z),
            Number(Degrees(pose.Ry)),
            Number(Degrees(pose.Rx)),
            Number(rounded.Copy));
    }

    /// <summary>
    /// The name for a new spot: the first copy number whose name is not taken yet, or null when even the last one is.
    /// </summary>
    public static string? NewName(FreeSpot spot, Func<string, bool> isTaken)
    {
        for (var copy = 0; copy <= MaxCopy; copy++)
        {
            var name = Write(spot with { Copy = copy });

            if (!isTaken(name)) return name;
        }

        return null;
    }

    /// <summary>
    /// The spot a name stands for, or null for any name that is not one. Only a name exactly as Write makes it reads
    /// back, so a game spot, an older name or a name changed by hand is refused.
    /// </summary>
    public static FreeSpot? Read(string? name)
    {
        if (name == null || !name.StartsWith(Marker, StringComparison.Ordinal)) return null;

        var parts = name.Substring(Marker.Length).Split(Separator);

        if (parts.Length != Parts || !IsHome(parts[0])) return null;
        if (!TryNumber(parts[1], out var type) || !SlotTypes.IsEditable(type)) return null;
        if (!TryNumber(parts[2], out var map) || !Floors.IsKnown(map)) return null;
        if (parts[3].Length != 1 || SurfaceOf(parts[3][0]) is not { } surface) return null;
        if (!TryCentimeters(parts[4], out var x) || !TryCentimeters(parts[5], out var y) || !TryCentimeters(parts[6], out var z)) return null;
        if (!TryNumber(parts[7], out var turn) || turn >= 360 || !TryNumber(parts[8], out var tilt) || tilt >= 360) return null;
        if (!TryNumber(parts[9], out var copy) || copy > MaxCopy) return null;

        var spot = new FreeSpot(parts[0], type, map, surface, new Pose(x / 100.0, y / 100.0, z / 100.0, tilt, turn, 0), copy);

        return Write(spot) == name ? spot : null;
    }

    public static bool IsFree(string? name) => Read(name) != null;

    /// <summary>
    /// The spot as its name keeps it: to the centimeter and the whole degree, with no roll. On a wall the place is
    /// rounded away from the wall and under a ceiling down from it, so rounding never pushes a piece into either.
    /// </summary>
    public static FreeSpot Rounded(FreeSpot spot)
    {
        var pose = spot.Pose;
        var (outX, outY, outZ) = spot.Surface switch
        {
            Surface.Wall => (-Math.Sin(pose.Ry * Math.PI / 180.0), 0.0, -Math.Cos(pose.Ry * Math.PI / 180.0)),
            Surface.Ceiling => (0.0, -1.0, 0.0),
            _ => (0.0, 0.0, 0.0),
        };
        var rounded = new Pose(
            ToCentimeters(pose.X, outX) / 100.0,
            ToCentimeters(pose.Y, outY) / 100.0,
            ToCentimeters(pose.Z, outZ) / 100.0,
            Degrees(pose.Rx),
            Degrees(pose.Ry),
            0);

        return spot with { Pose = rounded };
    }

    /// <summary>The surface's letter in a name.</summary>
    public static char Letter(Surface surface) => surface switch
    {
        Surface.Wall => 'w',
        Surface.Ceiling => 'c',
        _ => 'f',
    };

    private static Surface? SurfaceOf(char letter) => letter switch
    {
        'f' => Surface.Floor,
        'w' => Surface.Wall,
        'c' => Surface.Ceiling,
        _ => null,
    };

    private static bool IsHome(string key)
    {
        foreach (var home in Homes.All)
        {
            if (home.Key == key) return true;
        }

        return false;
    }

    /// <summary>Meters to whole centimeters, rounded outward when the outward way runs along this axis, else to the nearest.</summary>
    private static long ToCentimeters(double meters, double outward)
    {
        var cm = meters * 100.0;

        // The slack keeps a value that is already whole, give or take a float, from going up or down a step.
        if (outward > 1e-9) return (long)Math.Ceiling(cm - 1e-6);
        if (outward < -1e-9) return (long)Math.Floor(cm + 1e-6);

        return (long)Math.Round(cm, MidpointRounding.AwayFromZero);
    }

    private static int Degrees(double angle)
    {
        var degrees = (int)Math.Round(Pose.Angle(angle), MidpointRounding.AwayFromZero);

        return degrees >= 360 ? 0 : degrees;
    }

    private static string Centimeters(double meters)
    {
        var cm = (long)Math.Round(meters * 100.0, MidpointRounding.AwayFromZero);

        return cm < 0 ? "m" + (-cm).ToString(CultureInfo.InvariantCulture) : cm.ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryCentimeters(string text, out long cm)
    {
        var isMinus = text.StartsWith("m", StringComparison.Ordinal);

        if (!long.TryParse(isMinus ? text.Substring(1) : text, NumberStyles.None, CultureInfo.InvariantCulture, out cm)) return false;

        if (isMinus) cm = -cm;

        return true;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static bool TryNumber(string text, out int value) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
