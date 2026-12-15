using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Straight lines between PAD points in the <see cref="PadCube"/>, drawn as one mesh: solid or dashed, in a colour and a width
/// in panel pixels. Each line is a flat strip facing the viewer at the depth of its points, so the cube stays real 3D
/// geometry in front of the settings window (#281: a <see cref="Mesh"/> on a <see cref="MeshRenderer"/>, no longer a uGUI graphic).
/// <see cref="ToPlot"/> places the PAD points; the mesh is made again in <see cref="LateUpdate"/> after a change or <see cref="Redraw"/>.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class PadLines : MonoBehaviour
{
    struct Line
    {
        public Vector3 from, to;
        public Color color;
        public float width, dash, gap;
        public bool continues;   // the dashes run on from the line before
    }

    readonly List<Line> lines = new List<Line>();
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Color> colors = new List<Color>();
    readonly List<int> triangles = new List<int>();
    Mesh mesh;
    bool dirty = true;

    /// <summary>The material of the lines: unlit, the vertex colours with their alpha, drawn over the window's panel.</summary>
    public static Material CreateMaterial() => new Material(Shader.Find("Sprites/Default"));

    /// <summary>Where a PAD point is in the local space of this graphic.</summary>
    public Func<Vector3, Vector3> ToPlot = p => p;

    /// <summary>How many lines there are.</summary>
    public int Count => lines.Count;

    /// <summary>The line at <paramref name="index"/>: its PAD points, its colour and its dash (0 for solid).</summary>
    public (Vector3 From, Vector3 To, Color Color, float Dash) this[int index]
    {
        get
        {
            var line = lines[index];
            return (line.from, line.to, line.color, line.dash);
        }
    }

    /// <summary>Removes all lines.</summary>
    public void Clear()
    {
        lines.Clear();
        dirty = true;
    }

    /// <summary>
    /// Adds a line from <paramref name="from"/> to <paramref name="to"/> (PAD points), <paramref name="width"/> pixels wide;
    /// with a <paramref name="dash"/> above 0 dashed: <paramref name="dash"/> pixels drawn, <paramref name="gap"/> left out.
    /// With <paramref name="continues"/> the dashes run on from where the line added before ended, so that a path of many short
    /// lines is dashed as a whole, not restarted in every one.
    /// </summary>
    public void Add(Vector3 from, Vector3 to, Color color, float width, float dash = 0, float gap = 0, bool continues = false)
    {
        lines.Add(new Line { from = from, to = to, color = color, width = width, dash = dash, gap = gap, continues = continues });
        dirty = true;
    }

    /// <summary>Draws the lines again where <see cref="ToPlot"/> puts them now.</summary>
    public void Redraw() => dirty = true;

    void LateUpdate()
    {
        if (dirty)
            Rebuild();
    }

    void OnDestroy() => Destroy(mesh);

    /// <summary>Makes the mesh of the lines now.</summary>
    public Mesh Rebuild()
    {
        dirty = false;
        if (mesh == null)
        {
            mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }
        vertices.Clear();
        colors.Clear();
        triangles.Clear();
        var travelled = 0f;   // how far along the path of continued lines this one starts, in pixels
        foreach (var line in lines)
        {
            var a = ToPlot(line.from);
            var b = ToPlot(line.to);
            var length = ((Vector2)(b - a)).magnitude;   // on the canvas, in pixels
            if (!line.continues)
                travelled = 0;
            if (length < 1e-3f)
                continue;
            var along = (Vector2)(b - a) / length;
            var side = (Vector3)(new Vector2(-along.y, along.x) * line.width / 2);
            if (line.dash <= 0)
            {
                Quad(a, b, side, line.color);
                continue;
            }
            // Dash k covers k · period to k · period + dash along the whole path; draw the part of each inside this line.
            var period = line.dash + line.gap;
            for (var k = Mathf.Floor(travelled / period); k * period < travelled + length; k++)
            {
                var from = Mathf.Max(k * period, travelled) - travelled;
                var to = Mathf.Min(k * period + line.dash, travelled + length) - travelled;
                if (to > from)
                    Quad(Vector3.Lerp(a, b, from / length), Vector3.Lerp(a, b, to / length), side, line.color);
            }
            travelled += length;
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // The material draws both faces: the strip is seen whichever way it runs.
    void Quad(Vector3 a, Vector3 b, Vector3 side, Color color)
    {
        var i = vertices.Count;
        vertices.Add(a - side);
        vertices.Add(a + side);
        vertices.Add(b + side);
        vertices.Add(b - side);
        for (var c = 0; c < 4; c++)
            colors.Add(color);
        triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
    }
}
