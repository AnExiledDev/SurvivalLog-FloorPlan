using System;
using System.Collections.Generic;
using FloorPlan.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FloorPlan.Adapters;

/// <summary>The grid and red gaps settings, read from the config.</summary>
internal sealed record WalkSettings(bool ShowGrid, double MinGap)
{
    public static readonly WalkSettings Default = new(true, WalkGaps.DefaultMinGap);
}

/// <summary>
/// A piece placed freely as drawn on the floor: the area it covers (green when it fits), at floor height Y, with the
/// grid's squares around it (red where nothing may go), the red gaps beside it, its stand point, its facing arrow, and
/// the stand point in the way (Taken, red) when that is why it does not fit.
/// </summary>
internal sealed record FreeDrawing(FloorQuad Area, bool IsOk, double Y, IReadOnlyList<FreeCell> Cells, IReadOnlyList<NarrowGap> Gaps, FloorSpot? Stand, IReadOnlyList<FloorTriangle> Arrow, FloorSpot? Taken = null);

/// <summary>
/// Draws the editor's floor grid and the red strips between spots that are too close to walk between, as flat meshes
/// just above the floor under the spot box holder. The material is made from a plain shader the game ships; when none
/// is found nothing is drawn and the log says so.
/// </summary>
internal sealed class WalkGrid
{
    /// <summary>How far the grid reaches from the selected spot each way.</summary>
    private const double Reach = 3.0;

    /// <summary>How high above the floor the grid floats, so the floor does not hide it.</summary>
    private const float Lift = 0.02f;

    private const float MinorWidth = 0.008f;
    private const float MajorWidth = 0.02f;

    private static readonly string[] Shaders = { "Sprites/Default", "UI/Default", "Universal Render Pipeline/Unlit", "Hidden/Internal-Colored" };
    private static readonly Color Minor = new(1f, 1f, 1f, 0.22f);
    private static readonly Color Major = new(1f, 1f, 1f, 0.5f);
    private static readonly Color Red = new(1f, 0.12f, 0.08f, 0.55f);
    private static readonly Color Arrow = new(1f, 0.78f, 0.25f, 0.9f);
    private static readonly Color Green = new(0.3f, 1f, 0.4f, 0.45f);
    private static readonly Color StandMark = new(0.35f, 0.75f, 1f, 0.8f);
    private static readonly Color TakenMark = new(1f, 0.12f, 0.08f, 0.9f);

    /// <summary>How wide each side of a free placement square is drawn: the line between two squares is twice this.</summary>
    public const double FreeLineWidth = 0.02;

    /// <summary>A refused square's red stops this far inside its lines, so the lines still show.</summary>
    private const double RefusedInset = 0.03;

    private static readonly Color FreeLine = new(1f, 1f, 1f, 0.42f);
    private static readonly Color Refused = new(1f, 0.15f, 0.1f, 0.28f);

    private readonly Action<string> _report;
    private readonly Dictionary<Color, Material> _materials = new();
    private readonly List<Mesh> _meshes = new();
    private Shader? _shader;
    private bool _isShaderLooked;

    public WalkGrid(Action<string> report)
    {
        _report = report;
    }

    /// <summary>
    /// Draws the grid around the spot (when it is given), the gaps, and the facing arrow (when it is given, at height
    /// arrowY) under that parent, on that layer.
    /// </summary>
    public void Draw(Transform parent, int layer, EditedSpot? center, double floorY, IReadOnlyList<NarrowGap> gaps, IReadOnlyList<FloorTriangle> arrow, double arrowY)
    {
        if (Shader() is null) return;

        if (arrow.Count > 0) MakeArrow(parent, layer, arrow, arrowY);

        var red = new List<(FloorRect Area, double Y)>();

        foreach (var gap in gaps) red.Add((gap.Area, gap.Y));

        if (red.Count > 0) Make(parent, layer, "FloorPlan_gaps", Red, red, Lift * 1.5f);
        if (center is not { } spot) return;

        var minor = new List<(FloorRect, double)>();
        var major = new List<(FloorRect, double)>();

        foreach (var line in FloorGrid.Lines(spot.Pose.X, spot.Pose.Z, Reach))
        {
            var half = (line.IsMajor ? MajorWidth : MinorWidth) / 2.0;
            var area = line.AlongX ? new FloorRect(line.From, line.At - half, line.To, line.At + half) : new FloorRect(line.At - half, line.From, line.At + half, line.To);

            (line.IsMajor ? major : minor).Add((area, floorY));
        }

        Make(parent, layer, "FloorPlan_grid", Minor, minor, Lift);
        Make(parent, layer, "FloorPlan_grid_major", Major, major, Lift * 1.2f);
    }

    /// <summary>
    /// Draws a piece placed freely under that parent: the floor it covers in green when it fits and red when not, the
    /// room's grid around it, the red gaps beside it, where a character stands to use it and which way it faces.
    /// </summary>
    public void DrawFree(Transform parent, int layer, FreeDrawing drawing)
    {
        if (Shader() is null) return;

        var lines = new List<(FloorQuad, double)>();
        var refused = new List<(FloorQuad, double)>();

        foreach (var cell in drawing.Cells)
        {
            var box = cell.Box;
            var half = Math.Min(box.MaxX - box.MinX, box.MaxZ - box.MinZ) / 2;
            var width = Math.Min(FreeLineWidth, half / 5);

            foreach (var line in FreeGrid.Outline(cell.Pose, box, width)) lines.Add((line, cell.Pose.Y));

            if (cell.IsOk) continue;

            var inset = width + Math.Min(RefusedInset, half / 4);

            refused.Add((FloorQuad.Of(new Footprint(box.MinX + inset, box.MinZ + inset, box.MaxX - inset, box.MaxZ - inset), cell.Pose), cell.Pose.Y));
        }

        if (refused.Count > 0) MakeTurned(parent, layer, "FloorPlan_free_refused", Refused, refused, Lift * 0.8f);
        if (lines.Count > 0) MakeTurned(parent, layer, "FloorPlan_free_grid", FreeLine, lines, Lift);

        var red = new List<(FloorRect Area, double Y)>();

        foreach (var gap in drawing.Gaps) red.Add((gap.Area, gap.Y));

        if (red.Count > 0) Make(parent, layer, "FloorPlan_free_gaps", Red, red, Lift * 1.5f);

        MakeTurned(parent, layer, "FloorPlan_free_piece", drawing.IsOk ? Green : Red, new List<(FloorQuad, double)> { (drawing.Area, drawing.Y) }, Lift * 1.3f);

        if (drawing.Stand is { } stand) MakeTurned(parent, layer, "FloorPlan_free_stand", StandMark, new List<(FloorQuad, double)> { (FloorQuad.Square(stand.X, stand.Z, 0.12, 45), stand.Y) }, Lift * 1.8f);
        if (drawing.Taken is { } taken) MakeTurned(parent, layer, "FloorPlan_free_taken", TakenMark, new List<(FloorQuad, double)> { (FloorQuad.Square(taken.X, taken.Z, 0.18, 45), taken.Y) }, Lift * 2.1f);
        if (drawing.Arrow.Count > 0) MakeArrow(parent, layer, drawing.Arrow, drawing.Y);
    }

    /// <summary>The meshes go with the holder's objects; Unity keeps a mesh until it is destroyed itself.</summary>
    public void Clear()
    {
        foreach (var mesh in _meshes)
        {
            if (mesh != null) Object.Destroy(mesh);
        }

        _meshes.Clear();
    }

    private void Make(Transform parent, int layer, string name, Color color, List<(FloorRect Area, double Y)> quads, float lift)
    {
        var vertices = new Vector3[quads.Count * 4];
        var triangles = new int[quads.Count * 6];

        for (var i = 0; i < quads.Count; i++)
        {
            var (area, y) = quads[i];
            var h = (float)y + lift;
            var v = i * 4;

            vertices[v] = new Vector3((float)area.MinX, h, (float)area.MinZ);
            vertices[v + 1] = new Vector3((float)area.MinX, h, (float)area.MaxZ);
            vertices[v + 2] = new Vector3((float)area.MaxX, h, (float)area.MaxZ);
            vertices[v + 3] = new Vector3((float)area.MaxX, h, (float)area.MinZ);

            // Clockwise seen from above, so the quad faces up.
            var t = i * 6;

            triangles[t] = v;
            triangles[t + 1] = v + 1;
            triangles[t + 2] = v + 2;
            triangles[t + 3] = v;
            triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }

        Build(parent, layer, name, color, vertices, triangles);
    }

    /// <summary>Turned rectangles, each given by its corners in order around it.</summary>
    private void MakeTurned(Transform parent, int layer, string name, Color color, List<(FloorQuad Area, double Y)> quads, float lift)
    {
        var vertices = new Vector3[quads.Count * 4];
        var triangles = new int[quads.Count * 6];

        for (var i = 0; i < quads.Count; i++)
        {
            var (area, y) = quads[i];
            var h = (float)y + lift;
            var v = i * 4;

            // A, D, C, B: the same turn as Make's corners, so the quad faces up the same way.
            vertices[v] = new Vector3((float)area.A.X, h, (float)area.A.Z);
            vertices[v + 1] = new Vector3((float)area.D.X, h, (float)area.D.Z);
            vertices[v + 2] = new Vector3((float)area.C.X, h, (float)area.C.Z);
            vertices[v + 3] = new Vector3((float)area.B.X, h, (float)area.B.Z);

            var t = i * 6;

            triangles[t] = v;
            triangles[t + 1] = v + 1;
            triangles[t + 2] = v + 2;
            triangles[t + 3] = v;
            triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }

        Build(parent, layer, name, color, vertices, triangles);
    }

    /// <summary>The arrow sits above the grid and the red so neither hides it.</summary>
    private void MakeArrow(Transform parent, int layer, IReadOnlyList<FloorTriangle> arrow, double y)
    {
        var h = (float)y + Lift * 2f;
        var vertices = new Vector3[arrow.Count * 3];
        var triangles = new int[arrow.Count * 3];

        for (var i = 0; i < arrow.Count; i++)
        {
            var (a, b, c) = (arrow[i].A, arrow[i].B, arrow[i].C);

            vertices[i * 3] = new Vector3((float)a.X, h, (float)a.Z);
            vertices[i * 3 + 1] = new Vector3((float)b.X, h, (float)b.Z);
            vertices[i * 3 + 2] = new Vector3((float)c.X, h, (float)c.Z);
            triangles[i * 3] = i * 3;
            triangles[i * 3 + 1] = i * 3 + 1;
            triangles[i * 3 + 2] = i * 3 + 2;
        }

        Build(parent, layer, "FloorPlan_facing", Arrow, vertices, triangles);
    }

    private void Build(Transform parent, int layer, string name, Color color, Vector3[] vertices, int[] triangles)
    {
        var colors = new Color[vertices.Length];

        for (var i = 0; i < colors.Length; i++) colors[i] = color;

        var piece = new GameObject(name) { layer = layer };

        piece.transform.SetParent(parent, false);

        var mesh = new Mesh { name = name };

        _meshes.Add(mesh);

        if (vertices.Length > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();

        piece.AddComponent<MeshFilter>().sharedMesh = mesh;

        var renderer = piece.AddComponent<MeshRenderer>();

        renderer.sharedMaterial = Material(color);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private Shader? Shader()
    {
        if (_isShaderLooked) return _shader;

        _isShaderLooked = true;

        foreach (var name in Shaders)
        {
            _shader = UnityEngine.Shader.Find(name);

            if (_shader == null) continue;

            _report($"floor grid drawn with shader {name}");

            return _shader;
        }

        _report($"no shader for the floor grid found (looked for {string.Join(", ", Shaders)}); the grid and red gaps are not drawn");

        return null;
    }

    private Material Material(Color color)
    {
        if (_materials.TryGetValue(color, out var made) && made != null) return made;

        var material = new Material(_shader!) { name = "FloorPlan_grid", renderQueue = 3100 };

        foreach (var property in new[] { "_Color", "_BaseColor" })
        {
            if (material.HasProperty(property)) material.SetColor(property, property == "_Color" ? Color.white : color);
        }

        // URP's Unlit shader ignores vertex colours; it takes _BaseColor, and needs its transparent mode for the alpha.
        if (_shader!.name.StartsWith("Universal", StringComparison.Ordinal))
        {
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }

        material.hideFlags = HideFlags.DontUnloadUnusedAsset;
        _materials[color] = material;

        return material;
    }
}
