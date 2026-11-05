using System;
using System.Globalization;

namespace FloorPlan.Core;

/// <summary>
/// A spot made for one piece of furniture placed freely on the floor: which home, its type, floor and room, and where
/// it stands, to the centimeter and the degree.
/// </summary>
public sealed record FreeSpot(string HomeKey, int Type, int Map, int Room, Pose Pose);

/// <summary>
/// A free spot's name carries all of it, FloorPlan_(home key)_f(type)_(floor)_(room)_(x)_(y)_(z)_(turn), with x, y and z
/// in centimeters ("m" for minus) and the turn in whole degrees. The game saves a piece of furniture with its spot's
/// name only, so a save read back gives every free spot again without a file of its own.
/// </summary>
public static class FreeSpotName
{
    private const char Separator = '_';
    private const int Parts = 9;

    public static string Encode(FreeSpot spot)
    {
        var pose = spot.Pose;

        return string.Join(Separator,
            FloorLayout.NewNamePrefix.TrimEnd(Separator),
            spot.HomeKey,
            "f" + Number(spot.Type),
            Number(spot.Map),
            Number(spot.Room),
            Centimeters(pose.X),
            Centimeters(pose.Y),
            Centimeters(pose.Z),
            Number(Degrees(pose.Ry)));
    }

    /// <summary>
    /// The spot a free spot's name stands for. Only a name exactly as Encode writes it reads back, so a name another
    /// version or mod made never passes for one.
    /// </summary>
    public static bool TryParse(string? name, out FreeSpot spot)
    {
        spot = null!;

        if (name == null || !name.StartsWith(FloorLayout.NewNamePrefix, StringComparison.Ordinal)) return false;

        var parts = name.Split(Separator);

        if (parts.Length != Parts || parts[1].Length == 0 || parts[2].Length < 2 || parts[2][0] != 'f') return false;
        if (!TryNumber(parts[2].Substring(1), out var type) || !TryNumber(parts[3], out var map) || !TryNumber(parts[4], out var room)) return false;
        if (!TryCentimeters(parts[5], out var x) || !TryCentimeters(parts[6], out var y) || !TryCentimeters(parts[7], out var z)) return false;
        if (!TryNumber(parts[8], out var turn) || turn >= 360) return false;

        var parsed = new FreeSpot(parts[1], type, map, room, new Pose(x / 100.0, y / 100.0, z / 100.0, 0, turn, 0));

        if (Encode(parsed) != name) return false;

        spot = parsed;

        return true;
    }

    public static bool IsFree(string? name) => TryParse(name, out _);

    /// <summary>The spot a sub-spot belongs to: the part of its name before the first separator, or the name itself.</summary>
    public static string Root(string name)
    {
        var cut = name.IndexOfAny(new[] { '/', ':' });

        return cut < 0 ? name : name.Substring(0, cut);
    }

    /// <summary>The pose a spot gets when it goes through a name: rounded to the centimeter and the degree.</summary>
    public static Pose Rounded(Pose pose) => new(Math.Round(pose.X, 2), Math.Round(pose.Y, 2), Math.Round(pose.Z, 2), 0, Degrees(pose.Ry), 0);

    private static int Degrees(double angle)
    {
        var turn = (int)Math.Round(Pose.Angle(angle));

        return turn >= 360 ? 0 : turn;
    }

    private static string Centimeters(double meters)
    {
        var cm = (long)Math.Round(meters * 100.0);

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
