using System;
using System.Collections.Generic;
using FloorPlan.Core;
using GameCore.Scripts;
using UnityEngine;
using Object = UnityEngine.Object;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// The editor's own spot boxes on the Layout screen: one for every new or changed spot, and one for the selected spot,
/// each a copy of a game spot's box of the same type, so it looks like the game's own. The selected one shows in the
/// game's hover look. They sit under one holder outside BuildingPos, so the game never counts them, and go away when
/// the editor closes.
/// </summary>
internal sealed class Ghosts
{
    private const string HolderName = "FloorPlan_ghosts";
    private const string NamePrefix = "FloorPlan_ghost:";
    private const string BaseState = "State01";
    private const string HoverState = "State03";

    private readonly Action<string> _log;
    private readonly HashSet<string> _reported = new();
    private GameObject? _holder;

    public Ghosts(Action<string> log)
    {
        _log = log;
    }

    /// <summary>The spot a ghost box stands for, by the box's object name, or null for any other object.</summary>
    public static string? SpotOf(string? objectName) => objectName != null && objectName.StartsWith(NamePrefix, StringComparison.Ordinal) ? objectName.Substring(NamePrefix.Length) : null;

    /// <summary>Draws the boxes again from scratch. Only the floor in view gets boxes when the game says which one that is.</summary>
    public void Show(Editor editor, int viewFloor)
    {
        Clear();

        try
        {
            if (GameHome.SpotRoot() is not { } root) return;

            var templates = Templates(root, editor);
            var spots = new List<EditedSpot>(editor.Layout.Spots);

            if (editor.Current is { } current && editor.Layout.Find(current.Name) == null) spots.Add(current);

            _holder = new GameObject(HolderName);

            foreach (var spot in spots)
            {
                if (Floors.IsKnown(viewFloor) && spot.Map != viewFloor) continue;
                if (Template(templates, spot) is not { } template) continue;

                Place(template, spot, spot.Name == editor.Selected);
            }
        }
        catch (Exception ex)
        {
            ReportOnce("drawing spot boxes", ex);
        }
    }

    public void Clear()
    {
        try
        {
            if (_holder != null) Object.Destroy(_holder);
        }
        catch (Exception ex)
        {
            ReportOnce("removing spot boxes", ex);
        }

        _holder = null;
    }

    /// <summary>A game spot of each type to copy the box from, and every game spot by name.</summary>
    private static Boxes Templates(Transform root, Editor editor)
    {
        var byName = new Dictionary<string, Transform>();
        var byType = new Dictionary<int, Transform>();
        var types = new Dictionary<string, int>();

        foreach (var spot in editor.GameSpots) types[spot.Name] = spot.Type;

        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);

            if (!types.TryGetValue(child.name, out var type)) continue;

            byName[child.name] = child;

            if (!byType.ContainsKey(type)) byType[type] = child;
        }

        return new Boxes(byType, byName, types);
    }

    /// <summary>The spot's own box while its type is unchanged, else a box of its type, else any box.</summary>
    private static Transform? Template(Boxes templates, EditedSpot spot)
    {
        if (templates.ByName.TryGetValue(spot.Name, out var own) && templates.Types[spot.Name] == spot.Type) return own;
        if (templates.ByType.TryGetValue(spot.Type, out var model)) return model;

        foreach (var any in templates.ByType.Values) return any;

        return null;
    }

    private void Place(Transform template, EditedSpot spot, bool isSelected)
    {
        var copy = Object.Instantiate(template.gameObject, _holder!.transform);
        var pose = spot.Pose;

        copy.name = NamePrefix + spot.Name;
        copy.transform.SetPositionAndRotation(new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z), Quaternion.Euler((float)pose.Rx, (float)pose.Ry, (float)pose.Rz));
        copy.SetActive(true);

        for (var i = 0; i < copy.transform.childCount; i++) copy.transform.GetChild(i).gameObject.SetActive(true);

        try
        {
            foreach (var state in copy.GetComponentsInChildren<ShowState>(true)) state.ChangeState(isSelected ? HoverState : BaseState);
        }
        catch (Exception ex)
        {
            ReportOnce("spot box look", ex);
        }
    }

    /// <summary>The game's spot boxes: one of each type, every one by name, and each one's type.</summary>
    private sealed record Boxes(Dictionary<int, Transform> ByType, Dictionary<string, Transform> ByName, Dictionary<string, int> Types);

    private void ReportOnce(string what, Exception ex)
    {
        if (_reported.Add(what)) _log($"{what} failed (reported once): {ex}");
    }
}
