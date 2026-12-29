using System;
using System.Collections.Generic;
using FloorPlan.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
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
    private const float OutlineWidth = 0.02f;

    /// <summary>How far outside the piece the outline sits, so the piece does not hide it.</summary>
    private const float OutlineGap = 0.01f;

    /// <summary>Twelve edges, two strips each, four corners a strip.</summary>
    private const int OutlineVertices = 12 * 2 * 4;

    private readonly Action<string> _report;
    private readonly Dictionary<Color, Material> _materials = new();
    private readonly List<Mesh> _meshes = new();
    private GameObject? _outline;
    private Mesh? _outlineMesh;
    private Il2CppStructArray<Vector3>? _outlineVertices;
    private Il2CppStructArray<int>? _outlineTriangles;
    private Il2CppStructArray<Color>? _outlineColors;
    private PieceSize? _outlineSize;
    private Color? _outlineColor;
    private Mesh? _guideMesh;
    private Il2CppStructArray<Vector3>? _guideVertices;
    private Il2CppStructArray<int>? _guideTriangles;
    private int _guideCapacity;
    private GameObject? _guides;
    private Shader? _shader;
    private bool _isShaderLooked;
    private GameObject? _paths;
    private FlatMesh? _joined;
    private FlatMesh? _cutOff;
    private FlatMesh? _unusable;
    private PathReport? _drawnReport;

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
        ReleaseGuides();
        ReleaseOutline();
    }

    /// <summary>
    /// What the path check found on a floor: the floor a character can walk on, faint; the floor the draft cuts off, in
    /// red; and the spots nobody can walk up to, in red. They keep their own objects and meshes, apart from the spot
    /// boxes, and are filled again only for a new report; showing the same report again only shows them.
    /// </summary>
    public void DrawPaths(int layer, PathReport report, PathFloor floor)
    {
        if (Shader() is null) return;

        if (_paths == null)
        {
            // The objects may have gone with a scene change; their meshes have not.
            ReleasePaths();

            _paths = new GameObject("FloorPlan_paths") { layer = layer };
            _joined = new FlatMesh(MakeHolder(_paths.transform, layer, "FloorPlan_paths_joined", Minor, out var joined), joined);
            _cutOff = new FlatMesh(MakeHolder(_paths.transform, layer, "FloorPlan_paths_cut_off", Red, out var cutOff), cutOff);
            _unusable = new FlatMesh(MakeHolder(_paths.transform, layer, "FloorPlan_paths_unusable", Red, out var unusable), unusable);
        }

        if (!ReferenceEquals(report, _drawnReport))
        {
            var half = floor.GridStep * 0.4;

            _joined!.Fill(Squares(report.Joined, half), Lift, Minor);
            _cutOff!.Fill(Squares(report.CutOff, half), Lift * 1.5f, Red);
            _unusable!.Fill(Bodies(PathDraft.UnusableBodies(report, floor), (float)floor.FloorY), Lift * 2f, Red);
            _drawnReport = report;
        }

        _paths.SetActive(true);
    }

    /// <summary>Hides what the path check found. Its objects are kept for the next report.</summary>
    public void HidePaths()
    {
        if (_paths != null) _paths.SetActive(false);
    }

    /// <summary>Removes what the path check drew, objects, meshes and all.</summary>
    public void ReleasePaths()
    {
        _joined?.Release();
        _cutOff?.Release();
        _unusable?.Release();

        if (_paths != null) Object.Destroy(_paths);

        _paths = null;
        _joined = null;
        _cutOff = null;
        _unusable = null;
        _drawnReport = null;
    }

    private static List<Quad> Squares(IReadOnlyList<Point3> points, double half)
    {
        var quads = new List<Quad>(points.Count);

        foreach (var p in points)
        {
            quads.Add(new Quad(new Vector3((float)(p.X - half), (float)p.Y, (float)(p.Z - half)), new Vector3((float)(p.X - half), (float)p.Y, (float)(p.Z + half)),
                new Vector3((float)(p.X + half), (float)p.Y, (float)(p.Z + half)), new Vector3((float)(p.X + half), (float)p.Y, (float)(p.Z - half))));
        }

        return quads;
    }

    /// <summary>Each box's outline on the floor at height y, filled in.</summary>
    private static List<Quad> Bodies(List<TurnedBox> boxes, float y)
    {
        var quads = new List<Quad>(boxes.Count);

        foreach (var box in boxes)
        {
            var corners = box.Corners();

            quads.Add(new Quad(Corner(corners[0], y), Corner(corners[1], y), Corner(corners[2], y), Corner(corners[3], y)));
        }

        return quads;
    }

    private static Vector3 Corner((double X, double Z) corner, float y) => new((float)corner.X, y, (float)corner.Z);

    /// <summary>
    /// The lines a placed spot lined up with, at height y. They keep one object and one mesh, filled again in place on
    /// each call, so moving the mouse makes nothing new. The mesh only grows when there are more lines than ever before.
    /// </summary>
    public void DrawGuides(Transform parent, int layer, IReadOnlyList<GuideLine> guides, double y)
    {
        if (guides.Count == 0 || Shader() is null)
        {
            ClearGuides();

            return;
        }

        if (_guides == null || _guides.transform.parent != parent)
        {
            ReleaseGuides();
            _guides = MakeHolder(parent, layer, "FloorPlan_guides", Guide, out _guideMesh);
        }

        if (_guideCapacity < guides.Count)
        {
            _guideCapacity = Math.Max(4, guides.Count * 2);
            _guideVertices = new Il2CppStructArray<Vector3>(_guideCapacity * 4);
            _guideTriangles = new Il2CppStructArray<int>(_guideCapacity * 6);

            var colors = new Il2CppStructArray<Color>(_guideCapacity * 4);

            for (var i = 0; i < colors.Length; i++) colors[i] = Guide;

            _guideMesh!.Clear();
            _guideMesh.vertices = _guideVertices;
            _guideMesh.colors = colors;
        }

        var vertices = _guideVertices!;
        var triangles = _guideTriangles!;
        var half = GuideWidth / 2.0;
        var h = (float)y + Lift * 2.5f;

        for (var i = 0; i < _guideCapacity; i++)
        {
            var v = i * 4;
            var t = i * 6;

            if (i >= guides.Count)
            {
                // A line not in use folds to nothing.
                for (var k = 0; k < 6; k++) triangles[t + k] = 0;

                continue;
            }

            var line = guides[i];
            var (minX, minZ) = ((float)(Math.Min(line.X1, line.X2) - half), (float)(Math.Min(line.Z1, line.Z2) - half));
            var (maxX, maxZ) = ((float)(Math.Max(line.X1, line.X2) + half), (float)(Math.Max(line.Z1, line.Z2) + half));

            vertices[v] = new Vector3(minX, h, minZ);
            vertices[v + 1] = new Vector3(minX, h, maxZ);
            vertices[v + 2] = new Vector3(maxX, h, maxZ);
            vertices[v + 3] = new Vector3(maxX, h, minZ);
            triangles[t] = v;
            triangles[t + 1] = v + 1;
            triangles[t + 2] = v + 2;
            triangles[t + 3] = v;
            triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }

        _guideMesh!.vertices = vertices;
        _guideMesh.triangles = triangles;
        _guideMesh.RecalculateBounds();
        _guides.SetActive(true);
    }

    /// <summary>Hides the lines. Their object is kept for the next ones.</summary>
    public void ClearGuides()
    {
        if (_guides != null) _guides.SetActive(false);
    }

    /// <summary>
    /// The outline of a piece of that size standing at that pose, on the floor, a wall or a ceiling, tilt and all: the
    /// twelve edges of its box. Its mesh is made again only when the size or the look changes; a move only moves it.
    /// A refused place shows in red.
    /// </summary>
    public void DrawOutline(Transform parent, int layer, FloorPlan.Core.Pose pose, PieceSize size, bool isAllowed)
    {
        if (Shader() is null) return;

        if (_outline == null || _outline.transform.parent != parent)
        {
            ReleaseOutline();
            _outline = MakeHolder(parent, layer, "FloorPlan_outline", Guide, out _outlineMesh);
            _outlineSize = null;
        }

        var color = isAllowed ? Guide : Red;

        if (_outlineSize != size)
        {
            FillOutline(_outlineMesh!, size);
            _outlineSize = size;
            _outlineColor = null;
        }

        if (_outlineColor != color)
        {
            var colors = _outlineColors ??= new Il2CppStructArray<Color>(OutlineVertices);

            for (var i = 0; i < colors.Length; i++) colors[i] = color;

            _outlineMesh!.colors = colors;
            _outline.GetComponent<MeshRenderer>().sharedMaterial = Material(color);
            _outlineColor = color;
        }

        _outline.transform.SetPositionAndRotation(
            new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z),
            Quaternion.Euler((float)pose.Rx, (float)pose.Ry, (float)pose.Rz));
        _outline.SetActive(true);
    }

    /// <summary>Hides the outline. Its object is kept for the next one.</summary>
    public void ClearOutline()
    {
        if (_outline != null) _outline.SetActive(false);
    }

    /// <summary>
    /// Each edge is two thin strips at right angles, both drawn from either side, so it shows from any angle. The
    /// strips sit just outside the box so the piece itself does not cover them.
    /// </summary>
    private void FillOutline(Mesh mesh, PieceSize size)
    {
        var vertices = _outlineVertices ??= new Il2CppStructArray<Vector3>(OutlineVertices);
        var triangles = _outlineTriangles ??= new Il2CppStructArray<int>(OutlineVertices / 4 * 12);
        var (x0, y0, z0) = ((float)size.MinX - OutlineGap, (float)size.MinY - OutlineGap, (float)size.MinZ - OutlineGap);
        var (x1, y1, z1) = ((float)size.MaxX + OutlineGap, (float)size.MaxY + OutlineGap, (float)size.MaxZ + OutlineGap);
        var half = OutlineWidth / 2f;
        var quad = 0;

        for (var a = 0; a < 2; a++)
        {
            for (var b = 0; b < 2; b++)
            {
                var (y, z) = (a == 0 ? y0 : y1, b == 0 ? z0 : z1);
                var (x, z2) = (a == 0 ? x0 : x1, b == 0 ? z0 : z1);
                var (x2, y2) = (a == 0 ? x0 : x1, b == 0 ? y0 : y1);

                // Along x at (y, z), along y at (x, z2), along z at (x2, y2).
                Strip(vertices, triangles, ref quad, new Vector3(x0, y, z), new Vector3(x1, y, z), Vector3.up * half);
                Strip(vertices, triangles, ref quad, new Vector3(x0, y, z), new Vector3(x1, y, z), Vector3.forward * half);
                Strip(vertices, triangles, ref quad, new Vector3(x, y0, z2), new Vector3(x, y1, z2), Vector3.right * half);
                Strip(vertices, triangles, ref quad, new Vector3(x, y0, z2), new Vector3(x, y1, z2), Vector3.forward * half);
                Strip(vertices, triangles, ref quad, new Vector3(x2, y2, z0), new Vector3(x2, y2, z1), Vector3.right * half);
                Strip(vertices, triangles, ref quad, new Vector3(x2, y2, z0), new Vector3(x2, y2, z1), Vector3.up * half);
            }
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
    }

    /// <summary>One strip from a to b, as wide as twice the side, with both faces.</summary>
    private static void Strip(Il2CppStructArray<Vector3> vertices, Il2CppStructArray<int> triangles, ref int quad, Vector3 a, Vector3 b, Vector3 side)
    {
        var v = quad * 4;
        var t = quad * 12;

        vertices[v] = a - side;
        vertices[v + 1] = a + side;
        vertices[v + 2] = b + side;
        vertices[v + 3] = b - side;
        triangles[t] = v;
        triangles[t + 1] = v + 1;
        triangles[t + 2] = v + 2;
        triangles[t + 3] = v;
        triangles[t + 4] = v + 2;
        triangles[t + 5] = v + 3;
        triangles[t + 6] = v;
        triangles[t + 7] = v + 2;
        triangles[t + 8] = v + 1;
        triangles[t + 9] = v;
        triangles[t + 10] = v + 3;
        triangles[t + 11] = v + 2;
        quad++;
    }

    /// <summary>An object with an empty mesh of its own, for the parts that are filled again in place.</summary>
    private GameObject MakeHolder(Transform parent, int layer, string name, Color color, out Mesh mesh)
    {
        var holder = new GameObject(name) { layer = layer };

        holder.transform.SetParent(parent, false);
        mesh = new Mesh { name = name };
        mesh.MarkDynamic();
        holder.AddComponent<MeshFilter>().sharedMesh = mesh;

        var renderer = holder.AddComponent<MeshRenderer>();

        renderer.sharedMaterial = Material(color);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        return holder;
    }

    private void ReleaseGuides()
    {
        if (_guideMesh != null) Object.Destroy(_guideMesh);
        if (_guides != null) Object.Destroy(_guides);

        _guides = null;
        _guideMesh = null;
        _guideCapacity = 0;
        _guideVertices = null;
        _guideTriangles = null;
    }

    private void ReleaseOutline()
    {
        if (_outlineMesh != null) Object.Destroy(_outlineMesh);
        if (_outline != null) Object.Destroy(_outline);

        _outline = null;
        _outlineMesh = null;
        _outlineSize = null;
        _outlineColor = null;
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

        // URP's Unlit shader ignores vertex colors; it takes _BaseColor, and needs its transparent mode for the alpha.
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

    /// <summary>Four corners on the floor, in order round the quad.</summary>
    private readonly record struct Quad(Vector3 A, Vector3 B, Vector3 C, Vector3 D);

    /// <summary>
    /// One object with a mesh of flat quads, filled again in place. Its buffers only grow when there are more quads than
    /// ever before, and the quads not in use fold to nothing.
    /// </summary>
    private sealed class FlatMesh
    {
        /// <summary>A mesh takes at most 65535 corners with the default index size.</summary>
        private const int MostQuads = 65535 / 4;

        private readonly GameObject _holder;
        private readonly Mesh _mesh;
        private Il2CppStructArray<Vector3>? _vertices;
        private Il2CppStructArray<int>? _triangles;
        private int _capacity;

        public FlatMesh(GameObject holder, Mesh mesh)
        {
            _holder = holder;
            _mesh = mesh;
        }

        public void Fill(List<Quad> quads, float lift, Color color)
        {
            var count = Math.Min(quads.Count, MostQuads);

            if (_capacity < count) Grow(Math.Min(Math.Max(16, count * 2), MostQuads), color);

            var vertices = _vertices;
            var triangles = _triangles;

            if (vertices == null || triangles == null)
            {
                _holder.SetActive(false);

                return;
            }

            for (var i = 0; i < _capacity; i++)
            {
                var v = i * 4;
                var t = i * 6;

                if (i >= count)
                {
                    for (var k = 0; k < 6; k++) triangles[t + k] = 0;

                    continue;
                }

                var quad = quads[i];
                var up = new Vector3(0, lift, 0);

                vertices[v] = quad.A + up;
                vertices[v + 1] = quad.B + up;
                vertices[v + 2] = quad.C + up;
                vertices[v + 3] = quad.D + up;
                triangles[t] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }

            _mesh.vertices = vertices;
            _mesh.triangles = triangles;
            _mesh.RecalculateBounds();
            _holder.SetActive(count > 0);
        }

        public void Release()
        {
            if (_mesh != null) Object.Destroy(_mesh);
            if (_holder != null) Object.Destroy(_holder);
        }

        private void Grow(int capacity, Color color)
        {
            _capacity = capacity;
            _vertices = new Il2CppStructArray<Vector3>(capacity * 4);
            _triangles = new Il2CppStructArray<int>(capacity * 6);

            var colors = new Il2CppStructArray<Color>(capacity * 4);

            for (var i = 0; i < colors.Length; i++) colors[i] = color;

            _mesh.Clear();
            _mesh.vertices = _vertices;
            _mesh.colors = colors;
        }
    }
}
