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
    private static readonly Color Guide = new(0.3f, 0.85f, 1f, 0.9f);

    private const float GuideWidth = 0.025f;

    private readonly Action<string> _report;
    private readonly Dictionary<Color, Material> _materials = new();
    private readonly List<Mesh> _meshes = new();
    private readonly List<Mesh> _guideMeshes = new();
    private GameObject? _guides;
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

    /// <summary>The meshes go with the holder's objects; Unity keeps a mesh until it is destroyed itself.</summary>
    public void Clear()
    {
        foreach (var mesh in _meshes)
        {
            if (mesh != null) Object.Destroy(mesh);
        }

        _meshes.Clear();
        ClearGuides();
    }

    /// <summary>
    /// The lines a placed spot lined up with, at height y, under their own object so they are drawn again each frame
    /// without touching the grid.
    /// </summary>
    public void DrawGuides(Transform parent, int layer, IReadOnlyList<GuideLine> guides, double y)
    {
        ClearGuides();

        if (guides.Count == 0 || Shader() is null) return;

        _guides = new GameObject("FloorPlan_guides") { layer = layer };
        _guides.transform.SetParent(parent, false);

        var quads = new List<(FloorRect, double)>();
        var half = GuideWidth / 2.0;

        foreach (var line in guides)
        {
            quads.Add((new FloorRect(Math.Min(line.X1, line.X2) - half, Math.Min(line.Z1, line.Z2) - half, Math.Max(line.X1, line.X2) + half, Math.Max(line.Z1, line.Z2) + half), y));
        }

        Make(_guides.transform, layer, "FloorPlan_guide", Guide, quads, Lift * 2.5f, _guideMeshes);
    }

    public void ClearGuides()
    {
        foreach (var mesh in _guideMeshes)
        {
            if (mesh != null) Object.Destroy(mesh);
        }

        _guideMeshes.Clear();

        if (_guides != null) Object.Destroy(_guides);

        _guides = null;
    }

    private void Make(Transform parent, int layer, string name, Color color, List<(FloorRect Area, double Y)> quads, float lift, List<Mesh>? meshes = null)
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

        Build(parent, layer, name, color, vertices, triangles, meshes);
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

    private void Build(Transform parent, int layer, string name, Color color, Vector3[] vertices, int[] triangles, List<Mesh>? meshes = null)
    {
        var colors = new Color[vertices.Length];

        for (var i = 0; i < colors.Length; i++) colors[i] = color;

        var piece = new GameObject(name) { layer = layer };

        piece.transform.SetParent(parent, false);

        var mesh = new Mesh { name = name };

        (meshes ?? _meshes).Add(mesh);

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
