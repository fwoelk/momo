using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Draws a smiley face into a pixel buffer laid out as an equirectangular sphere texture
/// (width = 2 * height, face centred at u = 0.25). Port of face_svg in tools/smiley/smiley.py;
/// keep both in sync. Shapes are anti-aliased using the distance to their outline.
/// </summary>
public static class SmileyRasterizer
{
    // Layout in units of a 2048x1024 texture, as in smiley.py.
    const float RefWidth = 2048, CX = 512, CY = 512;
    const float Line = 18, EyeLine = 14, PupilRadius = 17;
    const int Segments = 24;

    // Slight asymmetries, the same for every emotion, make the face imperfect and more human
    // (values as in smiley.py). Index 0 = left side of the texture, 1 = right side.
    static readonly float[] BrowRaise = { 6, -4 }, BrowTilt = { 0.08f, -0.06f };
    static readonly float[] EyeSize = { 1, 0.94f }, EyeDrop = { 0, 3 }, EyeOpening = { 1, 0.92f };
    const float MouthSlant = 5, MouthSkew = 10;

    public static readonly Color32 Background = new Color32(255, 214, 0, 255);
    public static readonly Color32 Ink = new Color32(30, 20, 0, 255);
    public static readonly Color32 White = new Color32(255, 255, 255, 255);

    /// <summary>Draw <paramref name="p"/> into <paramref name="pixels"/> (row 0 = bottom, as in Texture2D).</summary>
    public static void Draw(FaceParams p, Color32[] pixels, int width, int height)
    {
        var canvas = new PixelCanvas(pixels, width, height, width / RefWidth);
        for (var i = 0; i < pixels.Length; i++)
            pixels[i] = Background;

        // eyebrows: quadratic stroke from inner to outer end
        foreach (var side in new[] { -1, 1 })
        {
            var i = (side + 1) / 2;
            var b = CY - 185 - p.brow_raise - BrowRaise[i];
            var tilt = 28 * (p.brow_tilt + BrowTilt[i]);
            var inner = new Vector2(CX + side * 50, b - tilt);
            var outer = new Vector2(CX + side * 140, b + tilt);
            var ctrl = (inner + outer) / 2 - new Vector2(0, 2 * p.brow_arch);
            var brow = new Path(inner, canvas.Scale).Quad(ctrl, outer);
            canvas.Draw(brow, Line / 2, (x, y) => canvas.Blend(x, y, Ink, brow.Stroke(x, y, Line)));
        }

        // eyes: white region between upper and lower lid with a pupil clipped to it, then the outline
        foreach (var side in new[] { -1, 1 })
        {
            var i = (side + 1) / 2;
            float ex = CX + side * 92, ey = CY - 80 + EyeDrop[i], ew = 40 * EyeSize[i], k = 0.6f * ew;
            float top = ey - 0.67f * EyeOpening[i] * p.eye_top, bot = ey - 0.67f * EyeOpening[i] * p.eye_bottom;
            var eye = new Path(new Vector2(ex - ew, ey), canvas.Scale)
                .Cubic(new Vector2(ex - k, top), new Vector2(ex + k, top), new Vector2(ex + ew, ey))
                .Cubic(new Vector2(ex + k, bot), new Vector2(ex - k, bot), new Vector2(ex - ew, ey));
            var pupil = new Vector2(ex, ey - 0.25f * EyeOpening[i] * (p.eye_top + p.eye_bottom));
            canvas.Draw(eye, EyeLine / 2, (x, y) =>
            {
                var fill = eye.Fill(x, y);
                canvas.Blend(x, y, White, fill);
                canvas.Blend(x, y, Ink, fill * Circle(x, y, pupil, PupilRadius, canvas.Scale));
                canvas.Blend(x, y, Ink, eye.Stroke(x, y, EyeLine));
            });
        }

        // mouth: upper and lower lip curves between the corners; upper teeth clipped to the mouth. Each lip is the
        // quadratic curve through its middle, written as a cubic; mouth_round moves its control points out to the
        // corners, which turns the mouth from two arcs into an oval, and hides the teeth.
        float mw = p.mouth_width, curve = p.mouth_curve, gap = p.mouth_open;
        var my = CY + 90 - curve / 2 + 0.25f * gap;   // an opening mouth moves down, away from the eyes
        var slant = MouthSlant + p.mouth_slant;   // mouth_slant pulls the right corner up and the left one down
        Vector2 left = new Vector2(CX - mw, my + slant), right = new Vector2(CX + mw, my - slant);
        var mx = CX + MouthSkew;
        var spread = (1 - p.mouth_round) * 2 / 3;
        // control point of a lip next to a corner, for the lip through (mx, my + c)
        Vector2 Ctrl(Vector2 corner, float c) =>
            new Vector2(corner.x + spread * (mx - corner.x), corner.y + 2f / 3 * (my + c - corner.y));
        var mouth = new Path(left, canvas.Scale)
            .Cubic(Ctrl(left, curve), Ctrl(right, curve), right)
            .Cubic(Ctrl(right, curve + 2 * gap), Ctrl(left, curve + 2 * gap), left);
        var th = new Vector2(0, Mathf.Min(0.6f * gap, 50) * (1 - p.mouth_round));
        var teeth = new Path(left, canvas.Scale)
            .Cubic(Ctrl(left, curve), Ctrl(right, curve), right)
            .LineTo(right + th)
            .Cubic(Ctrl(right, curve) + th, Ctrl(left, curve) + th, left + th)
            .LineTo(left);
        canvas.Draw(mouth, Line / 2, (x, y) =>
        {
            var fill = mouth.Fill(x, y);
            canvas.Blend(x, y, Ink, fill);
            canvas.Blend(x, y, White, fill * teeth.Fill(x, y));
            canvas.Blend(x, y, Ink, mouth.Stroke(x, y, Line));
        });
    }

    static float Circle(float x, float y, Vector2 c, float r, float scale) =>
        Mathf.Clamp01(r * scale - Vector2.Distance(new Vector2(x, y), c * scale) + 0.5f);

    /// <summary>Pixel buffer with y pointing down, matching the SVG coordinates of smiley.py.</summary>
    class PixelCanvas
    {
        readonly Color32[] pixels;
        readonly int width, height;
        public readonly float Scale;

        public PixelCanvas(Color32[] pixels, int width, int height, float scale)
        {
            this.pixels = pixels;
            this.width = width;
            this.height = height;
            Scale = scale;
        }

        /// <summary>Call <paramref name="shade"/> for the centre of every pixel near <paramref name="path"/>.</summary>
        public void Draw(Path path, float margin, System.Action<float, float> shade)
        {
            var (min, max) = path.Bounds(margin * Scale + 1);
            for (var y = Mathf.Max(0, (int)min.y); y <= Mathf.Min(height - 1, (int)max.y); y++)
                for (var x = Mathf.Max(0, (int)min.x); x <= Mathf.Min(width - 1, (int)max.x); x++)
                    shade(x + 0.5f, y + 0.5f);
        }

        public void Blend(float x, float y, Color32 color, float coverage)
        {
            if (coverage <= 0)
                return;
            var i = (height - 1 - (int)y) * width + (int)x;
            pixels[i] = Color32.Lerp(pixels[i], color, coverage);
        }
    }

    /// <summary>
    /// Flattened path built from line, quadratic and cubic Bézier segments. On first use it computes,
    /// for every pixel of its bounding box, the distance to the outline (only near the outline, by
    /// visiting the pixels around each segment) and whether the pixel lies inside (scanline crossings).
    /// </summary>
    class Path
    {
        readonly List<Vector2> design = new List<Vector2>();
        readonly float scale;
        readonly float maxDist;   // distances are only computed up to this many pixels
        int x0, y0, w, h;
        float[] dist;
        bool[] inside;

        public Path(Vector2 start, float scale)
        {
            design.Add(start);
            this.scale = scale;
            maxDist = Line / 2 * scale + 1.5f;   // enough for the widest stroke
        }

        Vector2 Last => design[design.Count - 1];

        public Path LineTo(Vector2 p)
        {
            design.Add(p);
            return this;
        }

        public Path Quad(Vector2 c, Vector2 p)
        {
            var p0 = Last;
            for (var i = 1; i <= Segments; i++)
            {
                var t = i / (float)Segments;
                design.Add((1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * c + t * t * p);
            }
            return this;
        }

        public Path Cubic(Vector2 c1, Vector2 c2, Vector2 p)
        {
            var p0 = Last;
            for (var i = 1; i <= Segments; i++)
            {
                float t = i / (float)Segments, u = 1 - t;
                design.Add(u * u * u * p0 + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * p);
            }
            return this;
        }

        /// <summary>Pixel bounds of the path, enlarged by <paramref name="margin"/> pixels.</summary>
        public (Vector2, Vector2) Bounds(float margin)
        {
            Rasterize();
            return (new Vector2(x0 + maxDist - margin, y0 + maxDist - margin),
                    new Vector2(x0 + w - 1 - maxDist + margin, y0 + h - 1 - maxDist + margin));
        }

        /// <summary>Coverage of a stroke of <paramref name="width"/> (design units) with round caps and joins.</summary>
        public float Stroke(float x, float y, float width) =>
            Mathf.Clamp01(width * scale / 2 - Distance(x, y) + 0.5f);

        /// <summary>Coverage of the area enclosed by the path (even-odd rule).</summary>
        public float Fill(float x, float y)
        {
            var d = Distance(x, y);
            return Mathf.Clamp01(Inside(x, y) ? 0.5f + d : 0.5f - d);
        }

        float Distance(float x, float y)
        {
            var i = Index(x, y);
            return i < 0 ? maxDist : dist[i];
        }

        bool Inside(float x, float y)
        {
            var i = Index(x, y);
            return i >= 0 && inside[i];
        }

        int Index(float x, float y)
        {
            Rasterize();
            int px = (int)x - x0, py = (int)y - y0;
            return px < 0 || py < 0 || px >= w || py >= h ? -1 : py * w + px;
        }

        void Rasterize()
        {
            if (dist != null)
                return;
            var pts = design.ConvertAll(p => p * scale);
            Vector2 min = pts[0], max = pts[0];
            foreach (var p in pts)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            x0 = Mathf.FloorToInt(min.x - maxDist);
            y0 = Mathf.FloorToInt(min.y - maxDist);
            w = Mathf.CeilToInt(max.x + maxDist) - x0 + 1;
            h = Mathf.CeilToInt(max.y + maxDist) - y0 + 1;
            dist = new float[w * h];
            inside = new bool[w * h];
            for (var i = 0; i < dist.Length; i++)
                dist[i] = maxDist;

            // distance to the outline, for the pixels around each segment
            for (var s = 1; s < pts.Count; s++)
            {
                Vector2 a = pts[s - 1], ab = pts[s] - a;
                var len2 = ab.sqrMagnitude;
                int xa = Mathf.FloorToInt(Mathf.Min(a.x, pts[s].x) - maxDist) - x0;
                int xb = Mathf.CeilToInt(Mathf.Max(a.x, pts[s].x) + maxDist) - x0;
                int ya = Mathf.FloorToInt(Mathf.Min(a.y, pts[s].y) - maxDist) - y0;
                int yb = Mathf.CeilToInt(Mathf.Max(a.y, pts[s].y) + maxDist) - y0;
                for (var py = Mathf.Max(0, ya); py <= Mathf.Min(h - 1, yb); py++)
                    for (var px = Mathf.Max(0, xa); px <= Mathf.Min(w - 1, xb); px++)
                    {
                        var q = new Vector2(x0 + px + 0.5f, y0 + py + 0.5f);
                        var t = len2 > 0 ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / len2) : 0;
                        var d = (a + t * ab - q).magnitude;
                        if (d < dist[py * w + px])
                            dist[py * w + px] = d;
                    }
            }

            // inside test per row: pixel centres between pairs of edge crossings
            var xs = new List<float>();
            for (var py = 0; py < h; py++)
            {
                var y = y0 + py + 0.5f;
                xs.Clear();
                for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                {
                    Vector2 a = pts[i], b = pts[j];
                    if ((a.y > y) != (b.y > y))
                        xs.Add((b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x);
                }
                xs.Sort();
                for (var k = 0; k + 1 < xs.Count; k += 2)
                    for (var px = Mathf.Max(0, Mathf.CeilToInt(xs[k] - 0.5f) - x0);
                         px <= Mathf.Min(w - 1, Mathf.FloorToInt(xs[k + 1] - 0.5f) - x0); px++)
                        inside[py * w + px] = true;
            }
        }
    }
}
