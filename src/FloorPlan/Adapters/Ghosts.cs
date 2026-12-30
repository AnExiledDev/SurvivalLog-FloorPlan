using System;
using System.Collections.Generic;
using FloorPlan.Core;
using GameCore.Scripts;
using UnityEngine;
using Object = UnityEngine.Object;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// The editor's own spot boxes on the Layout screen: one for every new or changed spot, one for each game spot still
/// locked (the game hides its box), and one for the selected spot,
/// each a copy of a game spot's box of the same type, so it looks like the game's. The selected one shows in the
/// game's hover look. They sit under one holder outside BuildingPos, so the game never counts them, and go away when
/// the editor closes.
/// </summary>
internal sealed class Ghosts
{
    private const string HolderName = "FloorPlan_ghosts";
    private const string PreviewName = "FloorPlan_preview";
    private const string NamePrefix = "FloorPlan_ghost:";
    private const string BaseState = "State01";
    private const string HoverState = "State03";

    private readonly Action<string> _log;
    private readonly HashSet<string> _reported = new();
    private readonly Dictionary<int, Footprint?> _footprints = new();
    private readonly WalkGrid _grid;
    private GameObject? _holder;
    private Boxes? _templates;
    private GameObject? _preview;
    private int _previewType;
    private int _layer;

    public Ghosts(Action<string> log)
    {
        _log = log;
        _grid = new WalkGrid(log);
    }

    /// <summary>The spot a ghost box stands for, by the box's object name, or null for any other object.</summary>
    public static string? SpotOf(string? objectName) => objectName != null && objectName.StartsWith(NamePrefix, StringComparison.Ordinal) ? objectName.Substring(NamePrefix.Length) : null;

    /// <summary>
    /// Draws the boxes again from scratch. Only the floor in view gets boxes when the game says which one that is. The
    /// floor in view also gets the grid around the selected spot and the red gaps; the number of red gaps is returned.
    /// </summary>
    public int Show(Editor editor, int viewFloor, WalkSettings walk) => Show(editor, viewFloor, walk, null, null);

    /// <summary>
    /// Draws the boxes as <see cref="Show(Editor, int, WalkSettings)"/> does. When the path check has a report on the
    /// floor drawn, it shows what the check found in place of the red gaps, and 0 gaps are returned. While the check
    /// waits, is not available or failed, the red gaps show as before.
    /// </summary>
    public int Show(Editor editor, int viewFloor, WalkSettings walk, PathReport? path, PathFloor? pathFloor)
    {
        ClearBoxes();

        Boxes? templates = null;

        try
        {
            if (GameHome.SpotRoot() is not { } root) return 0;

            templates = Templates(root, editor);
            _templates = templates;

            foreach (var box in templates.ByType.Values)
            {
                _layer = box.gameObject.layer;

                break;
            }

            var spots = new List<EditedSpot>(editor.Layout.Spots);

            if (editor.Current is { } current && editor.Layout.Find(current.Name) == null) spots.Add(current);

            var drawn = new HashSet<string>();

            foreach (var spot in spots) drawn.Add(spot.Name);

            spots.AddRange(HiddenSpots.ToDraw(editor.GameSpots, drawn, name => templates.ByName.TryGetValue(name, out var box) && box != null && box.gameObject.activeSelf));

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

        if (templates == null || _holder == null)
        {
            HidePaths();

            return 0;
        }

        try
        {
            return DrawWalk(templates, editor, viewFloor, walk, path, pathFloor);
        }
        catch (Exception ex)
        {
            ReportOnce("drawing the floor grid", ex);

            return 0;
        }
    }

    /// <summary>Takes everything away, what the path check drew too.</summary>
    public void Clear()
    {
        ClearBoxes();

        try
        {
            _grid.ReleasePaths();
        }
        catch (Exception ex)
        {
            ReportOnce("removing what the path check drew", ex);
        }
    }

    private void ClearBoxes()
    {
        try
        {
            if (_holder != null) Object.Destroy(_holder);

            _grid.Clear();
            ClearPreview();
        }
        catch (Exception ex)
        {
            ReportOnce("removing spot boxes", ex);
        }

        _holder = null;
    }

    private void HidePaths()
    {
        try
        {
            _grid.HidePaths();
        }
        catch (Exception ex)
        {
            ReportOnce("hiding what the path check drew", ex);
        }
    }

    /// <summary>The box a spot of that type covers: as measured from the game's box, else as Floor Plan knows it.</summary>
    public Footprint FootprintOf(int type) => _footprints.TryGetValue(type, out var measured) && measured is { } box ? box : FloorDump.FootprintOf(type);

    /// <summary>
    /// Shows where a click would put the spot being placed: a box of its type in the game's hover look, and the lines it
    /// lined up with. Null takes it away. The box is kept and moved while the type stays the same, and has no colliders,
    /// so clicks go through it to the floor.
    /// </summary>
    public void ShowPreview(Placement? place)
    {
        try
        {
            if (place == null || _holder == null || _templates == null)
            {
                ClearPreview();

                return;
            }

            if (_preview == null || _previewType != place.Type)
            {
                ClearPreview();

                if (Template(_templates, place.Type) is not { } template) return;

                _preview = Object.Instantiate(template.gameObject, _holder.transform);
                _preview.name = PreviewName;
                _previewType = place.Type;
                _preview.SetActive(true);

                for (var i = 0; i < _preview.transform.childCount; i++) _preview.transform.GetChild(i).gameObject.SetActive(true);
                foreach (var collider in _preview.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var state in _preview.GetComponentsInChildren<ShowState>(true)) state.ChangeState(HoverState);
            }

            var pose = place.Pose;

            _preview.transform.SetPositionAndRotation(new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z), Quaternion.Euler((float)pose.Rx, (float)pose.Ry, (float)pose.Rz));
            _grid.DrawGuides(_holder.transform, _preview.layer, place.Lines);
        }
        catch (Exception ex)
        {
            ReportOnce("drawing where the spot goes", ex);
        }
    }

    /// <summary>
    /// Outlines a piece of that size standing at that pose, on the floor, a wall or a ceiling, tilted as it stands, and
    /// red when the place is refused. The outline is kept and only moved while the size stays the same, so call it on
    /// every move of a drag. It works without the spot boxes too.
    /// </summary>
    public void ShowOutline(Pose pose, PieceSize size, bool isAllowed)
    {
        try
        {
            _grid.DrawOutline(Holder().transform, _layer, pose, size, isAllowed);
        }
        catch (Exception ex)
        {
            ReportOnce("drawing the piece outline", ex);
        }
    }

    /// <summary>The object everything drawn hangs under. Made here when no boxes were drawn, on the layer of the game's boxes.</summary>
    private GameObject Holder()
    {
        if (_holder != null) return _holder;
        if (GameHome.SpotRoot() is { childCount: > 0 } root) _layer = root.GetChild(0).gameObject.layer;

        return _holder = new GameObject(HolderName);
    }

    public void HideOutline()
    {
        try
        {
            _grid.ClearOutline();
        }
        catch (Exception ex)
        {
            ReportOnce("hiding the piece outline", ex);
        }
    }

    /// <summary>The lines a dragged piece lined up with, without a spot box. An empty list hides them.</summary>
    public void ShowGuides(IReadOnlyList<SurfaceGuide> guides)
    {
        try
        {
            _grid.DrawGuides(Holder().transform, _layer, guides);
        }
        catch (Exception ex)
        {
            ReportOnce("drawing the lines a piece lined up with", ex);
        }
    }

    private void ClearPreview()
    {
        if (_preview != null) Object.Destroy(_preview);

        _preview = null;
        _grid.ClearGuides();
    }

    /// <summary>
    /// The grid around the selected spot when it stands on the floor in view, and the red gaps of that floor. With the
    /// floor in view unknown, the selected spot's floor is used. With a path check report on that floor, what it found
    /// shows in place of the red gaps.
    /// </summary>
    private int DrawWalk(Boxes templates, Editor editor, int viewFloor, WalkSettings walk, PathReport? path, PathFloor? pathFloor)
    {
        var current = editor.Current;
        var floor = Floors.IsKnown(viewFloor) ? viewFloor : current?.Map ?? 0;
        var showsPaths = Floors.IsKnown(floor) && PathDraft.ShowsPaths(path, pathFloor, floor);

        if (!showsPaths) HidePaths();
        if (!Floors.IsKnown(floor)) return 0;

        var boxes = WalkGaps.Boxes(editor, floor, type => FootprintOf(templates, type));
        var gaps = walk.MinGap > 0 && !showsPaths ? WalkGaps.Narrow(boxes, walk.MinGap, editor.IsUntouched) : new List<NarrowGap>();
        var center = walk.ShowGrid && current != null && current.Map == floor ? current : null;
        var floorY = FloorHeight(center, boxes);
        var layer = templates.ByType.Count > 0 ? new List<Transform>(templates.ByType.Values)[0].gameObject.layer : 0;

        if (center != null && floorY == null) center = null;

        // The arrow shows on the selected spot whether or not the grid is on, at the spot's own height.
        var facing = current != null && current.Map == floor ? current : null;
        var arrow = facing == null ? new List<FloorTriangle>() : FacingArrow.Triangles(facing.Pose, FootprintOf(templates, facing.Type) is { } box ? -box.MinZ : null);

        _grid.Draw(_holder!.transform, layer, center, floorY ?? 0, gaps, arrow, facing?.Pose.Y ?? 0);

        if (showsPaths) _grid.DrawPaths(layer, path!, pathFloor!, editor.IsUntouched);

        return gaps.Count;
    }

    /// <summary>A spot that stands on the floor gives the floor's height; one on a wall or table takes the lowest box's.</summary>
    private static double? FloorHeight(EditedSpot? spot, List<WalkBox> boxes)
    {
        if (spot == null) return null;
        if (SlotTypes.StandsOnFloor(spot.Type)) return spot.Pose.Y;

        double? lowest = null;

        foreach (var box in boxes) lowest = lowest == null ? box.Y : Math.Min(lowest.Value, box.Y);

        return lowest;
    }

    /// <summary>
    /// The floor a box of that type covers, measured once from a copy of a game box standing unturned at the world's
    /// origin, in its base look. Null when the game has no box of that type to measure.
    /// </summary>
    private Footprint? FootprintOf(Boxes templates, int type)
    {
        if (_footprints.TryGetValue(type, out var known)) return known;
        if (!templates.ByType.TryGetValue(type, out var template)) return null;

        Footprint? footprint = null;
        var copy = Object.Instantiate(template.gameObject, _holder!.transform);

        try
        {
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            copy.SetActive(true);

            var look = copy.transform.Find(BaseState) ?? copy.transform;

            look.gameObject.SetActive(true);

            Bounds? all = null;

            foreach (var renderer in look.GetComponentsInChildren<Renderer>(true))
            {
                renderer.gameObject.SetActive(true);

                var bounds = renderer.bounds;

                if (bounds.size.x <= 0 && bounds.size.z <= 0) continue;
                all = all is { } sum ? Grow(sum, bounds) : bounds;
            }

            if (all is { } found) footprint = new Footprint(found.min.x, found.min.z, found.max.x, found.max.z);

            _log(footprint is { } f
                ? $"spot box of type {type} covers x {f.MinX:F2} to {f.MaxX:F2}, z {f.MinZ:F2} to {f.MaxZ:F2} from its point"
                : $"spot box of type {type} has nothing to measure; its spots are left out of the red gaps");
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }

        _footprints[type] = footprint;

        return footprint;
    }

    private static Bounds Grow(Bounds sum, Bounds more)
    {
        sum.Encapsulate(more);

        return sum;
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

        return Template(templates, spot.Type);
    }

    /// <summary>A box of that type, else any box.</summary>
    private static Transform? Template(Boxes templates, int type)
    {
        if (templates.ByType.TryGetValue(type, out var model)) return model;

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
            ReportOnce("showing which spot box is selected", ex);
        }
    }

    /// <summary>The game's spot boxes: one of each type, every one by name, and each one's type.</summary>
    private sealed record Boxes(Dictionary<int, Transform> ByType, Dictionary<string, Transform> ByName, Dictionary<string, int> Types);

    private void ReportOnce(string what, Exception ex)
    {
        if (_reported.Add(what)) _log($"{what} failed (reported once): {ex}");
    }
}
