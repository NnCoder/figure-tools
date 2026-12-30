using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace FigureTools.Plugins.Screenshot;

enum DrawTool
{
    None,
    Rect,
    Ellipse,
    Line,
    Arrow,
    Pencil,
    Marker,
    Text,
    Mosaic,
    Blur,
    Eraser
}

abstract class Annotation
{
    public abstract void Draw(Graphics g, Bitmap source, Point origin);
    public abstract bool HitTest(PointF p);

    internal static float Hypot(float dx, float dy) => MathF.Sqrt(dx * dx + dy * dy);

    protected static float DistanceToSegment(PointF p, PointF a, PointF b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float lenSq = dx * dx + dy * dy;
        if (lenSq < 0.001f) return Hypot(p.X - a.X, p.Y - a.Y);
        float t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0f, 1f);
        return Hypot(p.X - (a.X + t * dx), p.Y - (a.Y + t * dy));
    }
}

sealed class RectAnnotation(RectangleF bounds, Color color, float width, bool ellipse) : Annotation
{
    public override void Draw(Graphics g, Bitmap source, Point origin)
    {
        using var pen = new Pen(color, width) { LineJoin = LineJoin.Round };
        var r = new RectangleF(bounds.X - origin.X, bounds.Y - origin.Y, bounds.Width, bounds.Height);
        if (ellipse) g.DrawEllipse(pen, r);
        else g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
    }

    public override bool HitTest(PointF p)
    {
        float pad = Math.Max(6f, width);
        var outer = RectangleF.Inflate(bounds, pad, pad);
        if (!outer.Contains(p)) return false;
        var inner = RectangleF.Inflate(bounds, -pad, -pad);
        return inner.Width <= 0 || inner.Height <= 0 || !inner.Contains(p);
    }
}

sealed class LineAnnotation(PointF start, PointF end, Color color, float width, bool arrow) : Annotation
{
    public override void Draw(Graphics g, Bitmap source, Point origin)
    {
        var a = new PointF(start.X - origin.X, start.Y - origin.Y);
        var b = new PointF(end.X - origin.X, end.Y - origin.Y);
        using var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (!arrow)
        {
            g.DrawLine(pen, a, b);
            return;
        }
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float len = Hypot(dx, dy);
        if (len < 1f) return;
        float headLen = Math.Clamp(width * 3.8f, 10f, len * 0.65f);
        float headHalf = headLen * 0.45f;
        float ux = dx / len, uy = dy / len;
        var shaftEnd = new PointF(b.X - ux * headLen * 0.7f, b.Y - uy * headLen * 0.7f);
        g.DrawLine(pen, a, shaftEnd);
        var left = new PointF(b.X - ux * headLen - uy * headHalf, b.Y - uy * headLen + ux * headHalf);
        var right = new PointF(b.X - ux * headLen + uy * headHalf, b.Y - uy * headLen - ux * headHalf);
        using var brush = new SolidBrush(color);
        g.FillPolygon(brush, new[] { b, left, right });
    }

    public override bool HitTest(PointF p) => DistanceToSegment(p, start, end) <= Math.Max(6f, width);
}

sealed class PathAnnotation(IReadOnlyList<PointF> points, Color color, float width, bool marker) : Annotation
{
    public override void Draw(Graphics g, Bitmap source, Point origin)
    {
        if (points.Count < 2) return;
        var drawColor = marker ? Color.FromArgb(110, color) : color;
        float drawWidth = marker ? width * 3.2f : width;
        using var pen = new Pen(drawColor, drawWidth)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        var shifted = new PointF[points.Count];
        for (int i = 0; i < points.Count; i++)
            shifted[i] = new PointF(points[i].X - origin.X, points[i].Y - origin.Y);
        g.DrawLines(pen, shifted);
    }

    public override bool HitTest(PointF p)
    {
        float tol = Math.Max(6f, marker ? width * 1.8f : width);
        for (int i = 1; i < points.Count; i++)
            if (DistanceToSegment(p, points[i - 1], points[i]) <= tol) return true;
        return false;
    }
}

sealed class TextAnnotation(PointF location, string text, Color color, float fontSize) : Annotation
{
    public override void Draw(Graphics g, Bitmap source, Point origin)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        using var font = new Font("Microsoft YaHei UI", fontSize, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, location.X - origin.X, location.Y - origin.Y);
    }

    public override bool HitTest(PointF p)
    {
        var lines = text.Split('\n');
        float maxW = 24f;
        foreach (var line in lines) maxW = Math.Max(maxW, line.Length * fontSize * 0.7f);
        float h = Math.Max(fontSize * 1.35f, lines.Length * fontSize * 1.35f);
        return new RectangleF(location.X - 4, location.Y - 4, maxW + 8, h + 8).Contains(p);
    }
}

sealed class EffectAnnotation(Rectangle bounds, bool isBlur, int strength) : Annotation
{
    public override void Draw(Graphics g, Bitmap source, Point origin)
    {
        var clipped = Rectangle.Intersect(bounds, new Rectangle(Point.Empty, source.Size));
        if (clipped.Width <= 1 || clipped.Height <= 1) return;
        using var patch = source.Clone(clipped, PixelFormat.Format32bppArgb);
        if (isBlur) ApplyBoxBlur(patch, Math.Clamp(strength, 3, 14));
        else ApplyMosaic(patch, Math.Clamp(strength, 4, 20));
        g.DrawImageUnscaled(patch, clipped.X - origin.X, clipped.Y - origin.Y);
    }

    public override bool HitTest(PointF p) => RectangleF.Inflate(bounds, 4, 4).Contains(p);

    static unsafe void ApplyMosaic(Bitmap bmp, int block)
    {
        var data = bmp.LockBits(new Rectangle(Point.Empty, bmp.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            byte* basePtr = (byte*)data.Scan0;
            int stride = data.Stride;
            int w = bmp.Width, h = bmp.Height;
            for (int y = 0; y < h; y += block)
            {
                int yEnd = Math.Min(y + block, h);
                for (int x = 0; x < w; x += block)
                {
                    int xEnd = Math.Min(x + block, w);
                    long r = 0, g = 0, b = 0, count = 0;
                    for (int py = y; py < yEnd; py++)
                    {
                        byte* row = basePtr + py * stride;
                        for (int px = x; px < xEnd; px++)
                        {
                            int idx = px * 4;
                            b += row[idx]; g += row[idx + 1]; r += row[idx + 2];
                            count++;
                        }
                    }
                    byte ab = (byte)(b / count), ag = (byte)(g / count), ar = (byte)(r / count);
                    for (int py = y; py < yEnd; py++)
                    {
                        byte* row = basePtr + py * stride;
                        for (int px = x; px < xEnd; px++)
                        {
                            int idx = px * 4;
                            row[idx] = ab; row[idx + 1] = ag; row[idx + 2] = ar; row[idx + 3] = 255;
                        }
                    }
                }
            }
        }
        finally { bmp.UnlockBits(data); }
    }

    static unsafe void ApplyBoxBlur(Bitmap bmp, int radius)
    {
        var data = bmp.LockBits(new Rectangle(Point.Empty, bmp.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int w = bmp.Width, h = bmp.Height, stride = data.Stride;
            byte* scan = (byte*)data.Scan0;
            var temp = new byte[h * stride];
            var src = new byte[h * stride];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, src, 0, src.Length);

            for (int pass = 0; pass < 2; pass++)
            {
                // Horizontal pass: src -> temp
                for (int y = 0; y < h; y++)
                {
                    int rowOff = y * stride;
                    int rSum = 0, gSum = 0, bSum = 0, count = 0;
                    for (int x = 0; x <= Math.Min(radius, w - 1); x++)
                    {
                        int i = rowOff + x * 4;
                        bSum += src[i]; gSum += src[i + 1]; rSum += src[i + 2]; count++;
                    }
                    for (int x = 0; x < w; x++)
                    {
                        int outIdx = rowOff + x * 4;
                        temp[outIdx] = (byte)(bSum / count);
                        temp[outIdx + 1] = (byte)(gSum / count);
                        temp[outIdx + 2] = (byte)(rSum / count);
                        temp[outIdx + 3] = 255;
                        int addX = x + radius + 1;
                        if (addX < w)
                        {
                            int ai = rowOff + addX * 4;
                            bSum += src[ai]; gSum += src[ai + 1]; rSum += src[ai + 2]; count++;
                        }
                        int remX = x - radius;
                        if (remX >= 0)
                        {
                            int ri = rowOff + remX * 4;
                            bSum -= src[ri]; gSum -= src[ri + 1]; rSum -= src[ri + 2]; count--;
                        }
                    }
                }

                // Vertical pass: temp -> src
                for (int x = 0; x < w; x++)
                {
                    int colOff = x * 4;
                    int rSum = 0, gSum = 0, bSum = 0, count = 0;
                    for (int y = 0; y <= Math.Min(radius, h - 1); y++)
                    {
                        int i = y * stride + colOff;
                        bSum += temp[i]; gSum += temp[i + 1]; rSum += temp[i + 2]; count++;
                    }
                    for (int y = 0; y < h; y++)
                    {
                        int outIdx = y * stride + colOff;
                        src[outIdx] = (byte)(bSum / count);
                        src[outIdx + 1] = (byte)(gSum / count);
                        src[outIdx + 2] = (byte)(rSum / count);
                        src[outIdx + 3] = 255;
                        int addY = y + radius + 1;
                        if (addY < h)
                        {
                            int ai = addY * stride + colOff;
                            bSum += temp[ai]; gSum += temp[ai + 1]; rSum += temp[ai + 2]; count++;
                        }
                        int remY = y - radius;
                        if (remY >= 0)
                        {
                            int ri = remY * stride + colOff;
                            bSum -= temp[ri]; gSum -= temp[ri + 1]; rSum -= temp[ri + 2]; count--;
                        }
                    }
                }
            }
            System.Runtime.InteropServices.Marshal.Copy(src, 0, data.Scan0, src.Length);
        }
        finally { bmp.UnlockBits(data); }
    }
}

sealed class AnnotationHistory
{
    readonly List<Annotation> items = new();
    readonly Stack<List<Annotation>> undo = new();
    readonly Stack<List<Annotation>> redo = new();

    public IReadOnlyList<Annotation> Items => items;
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    public void Add(Annotation item)
    {
        undo.Push(new List<Annotation>(items));
        redo.Clear();
        items.Add(item);
    }

    public bool EraseAt(PointF p, ref bool snapshotSaved)
    {
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (!items[i].HitTest(p)) continue;
            if (!snapshotSaved)
            {
                undo.Push(new List<Annotation>(items));
                redo.Clear();
                snapshotSaved = true;
            }
            items.RemoveAt(i);
            return true;
        }
        return false;
    }

    public bool Undo()
    {
        if (undo.Count == 0) return false;
        redo.Push(new List<Annotation>(items));
        items.Clear();
        items.AddRange(undo.Pop());
        return true;
    }

    public bool Redo()
    {
        if (redo.Count == 0) return false;
        undo.Push(new List<Annotation>(items));
        items.Clear();
        items.AddRange(redo.Pop());
        return true;
    }

    public void RenderAll(Graphics g, Bitmap source, Point origin)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        foreach (var item in items) item.Draw(g, source, origin);
    }

    public Bitmap ExportRegion(Bitmap source, Rectangle region)
    {
        var result = source.Clone(region, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(result);
        RenderAll(g, source, region.Location);
        return result;
    }
}
