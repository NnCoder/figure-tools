using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FigureTools.Plugins.Screenshot;

public sealed class ScreenshotTool : IQuickAction, IToolInfo, IDisposable
{
    readonly HashSet<PinnedScreenshot> pins = new();
    ScreenshotSelection? active;
    public string Name => "截图";
    public string Group => "开发";
    public string Keywords => "截图 贴图 屏幕截取 标注 马赛克 screenshot pin jt tt";
    public string Icon => "▣";

    [DllImport("dwmapi.dll")]
    static extern int DwmFlush();

    public void Execute()
    {
        if (active != null) { active.Activate(); return; }
        var screen = Screen.FromPoint(Cursor.Position).Bounds;
        using var desktop = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppRgb);
        DwmFlush(); // Let the compositor remove the launcher before capturing.
        using (var graphics = Graphics.FromImage(desktop))
            graphics.CopyFromScreen(screen.Location, Point.Empty, screen.Size);
        using var selection = new ScreenshotSelection(desktop, screen);
        active = selection;
        try { if (selection.ShowDialog() != DialogResult.OK) return; }
        finally { active = null; }
        using var crop = desktop.Clone(selection.RegionPixels, desktop.PixelFormat);
        var location = screen.Location + (Size)selection.RegionPixels.Location;
        var pin = new PinnedScreenshot(crop, location);
        pins.Add(pin);
        pin.FormClosed += (_, _) => pins.Remove(pin);
        pin.Show();
    }

    public void Dispose()
    {
        active?.Close();
        foreach (var pin in new List<PinnedScreenshot>(pins)) pin.Close();
        pins.Clear();
    }
}

sealed class ScreenshotSelection : Form
{
    readonly Bitmap desktop;
    Point anchor;
    bool dragging;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Rectangle RegionPixels { get; private set; }

    public ScreenshotSelection(Bitmap desktop, Rectangle screen)
    {
        this.desktop = desktop;
        Text = "截图";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = screen;
        Shown += (_, _) => Bounds = screen;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right)
        {
            Capture = dragging = false;
            DialogResult = DialogResult.Cancel;
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        anchor = e.Location;
        RegionPixels = Rectangle.Empty;
        Capture = dragging = true;
        Invalidate();
    }

    void UpdateRegion(Point end)
    {
        end = new Point(Math.Clamp(end.X, 0, desktop.Width), Math.Clamp(end.Y, 0, desktop.Height));
        RegionPixels = Rectangle.FromLTRB(Math.Min(anchor.X, end.X), Math.Min(anchor.Y, end.Y),
            Math.Max(anchor.X, end.X), Math.Max(anchor.Y, end.Y));
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging) UpdateRegion(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!dragging || e.Button != MouseButtons.Left) return;
        UpdateRegion(e.Location);
        Capture = dragging = false;
        if (RegionPixels.Width == 0 || RegionPixels.Height == 0) { RegionPixels = Rectangle.Empty; return; }
        DialogResult = DialogResult.OK;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.DrawImageUnscaled(desktop, 0, 0);
        using var veil = new SolidBrush(Color.FromArgb(100, Color.Black));
        e.Graphics.FillRectangle(veil, ClientRectangle);
        if (RegionPixels.Width > 0 && RegionPixels.Height > 0)
        {
            e.Graphics.DrawImage(desktop, RegionPixels, RegionPixels, GraphicsUnit.Pixel);
            e.Graphics.DrawRectangle(Pens.DeepSkyBlue, RegionPixels);
            var label = $"{RegionPixels.Width} × {RegionPixels.Height}";
            var size = TextRenderer.MeasureText(label, Font);
            int y = RegionPixels.Top >= size.Height + 6 ? RegionPixels.Top - size.Height - 4 : RegionPixels.Top + 4;
            int x = Math.Min(RegionPixels.Left, Math.Max(0, ClientSize.Width - size.Width - 6));
            TextRenderer.DrawText(e.Graphics, label, Font, new Point(x, y), Color.White, Color.FromArgb(20, 40, 70));
        }
        else TextRenderer.DrawText(e.Graphics, "拖动框选，松开即贴图   ·   右键 / Esc 取消", Font, new Point(16, 16), Color.White, Color.MidnightBlue);
    }
}

sealed class ToolbarForm(Func<Keys, bool> handleKey) : Form
{
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        handleKey(keyData) || base.ProcessCmdKey(ref msg, keyData);
}

sealed class PinnedScreenshot : Form
{
    const int Frame = 3;
    readonly Bitmap picture;
    readonly AnnotationHistory history = new();
    readonly ContextMenuStrip menu = new();
    readonly Timer emphasis = new() { Interval = 1100 };

    readonly Form toolbar;
    readonly Dictionary<DrawTool, Button> toolButtons = new();
    readonly List<(Color Color, Panel Swatch)> colorSwatches = new();
    readonly List<(int Index, Button Btn)> sizeButtons = new();
    Button? undoBtn;
    Button? redoBtn;
    TextBox? textEditor;

    double scale = 1;
    Point grab;
    Point corner;
    Point dragStart;
    double initialScale;

    DrawTool activeTool = DrawTool.None;
    Color activeColor = Color.FromArgb(239, 68, 68);
    int sizeIndex = 1;
    static readonly float[] StrokeWidths = [2f, 4f, 7f];
    static readonly float[] FontSizes = [15f, 20f, 28f];
    static readonly int[] EffectStrengths = [6, 10, 15];

    bool drawing;
    bool eraserSnap;
    PointF drawAnchor;
    PointF drawEnd;
    readonly List<PointF> activePoints = new();

    Rectangle ImageArea => Rectangle.Inflate(ClientRectangle, -Frame, -Frame);

    public PinnedScreenshot(Bitmap crop, Point location)
    {
        picture = new Bitmap(crop);
        Text = "贴图";
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        MaximumSize = new Size(32767, 32767);
        ResizeRedraw = true;
        var bounds = Rectangle.Inflate(new Rectangle(location, picture.Size), Frame, Frame);
        Bounds = bounds;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.SizeAll;

        toolbar = BuildToolbar();
        Shown += (_, _) => { Bounds = bounds; emphasis.Start(); Invalidate(); ShowToolbar(); };
        Activated += (_, _) => ShowToolbar();
        Deactivate += (_, _) => BeginInvoke(HideToolbarIfInactive);
        LocationChanged += (_, _) => PositionToolbar();
        SizeChanged += (_, _) => PositionToolbar();
        emphasis.Tick += (_, _) => { emphasis.Stop(); Invalidate(); };

        var zoom = new ToolStripMenuItem("显示大小");
        foreach (var percent in new[] { 25, 50, 75, 100, 150, 200, 400 })
            zoom.DropDownItems.Add($"{percent}%", null, (_, _) => ResizePicture(percent / 100d, CenterPoint()));
        menu.Items.Add(zoom);
        var opacity = new ToolStripMenuItem("透明度");
        foreach (var percent in new[] { 25, 50, 75, 100 })
            opacity.DropDownItems.Add($"{percent}%", null, (_, _) => Opacity = percent / 100d);
        menu.Items.Add(opacity);
        menu.Opening += (_, _) =>
        {
            zoom.Text = $"显示大小　{scale:P0}";
            opacity.Text = $"不透明度　{Opacity:P0}";
        };
        var transform = new ToolStripMenuItem("旋转与翻转");
        transform.DropDownItems.Add("向左旋转 90°", null, (_, _) => Transform(RotateFlipType.Rotate270FlipNone));
        transform.DropDownItems.Add("向右旋转 90°", null, (_, _) => Transform(RotateFlipType.Rotate90FlipNone));
        transform.DropDownItems.Add("水平翻转", null, (_, _) => Transform(RotateFlipType.RotateNoneFlipX));
        transform.DropDownItems.Add("垂直翻转", null, (_, _) => Transform(RotateFlipType.RotateNoneFlipY));
        menu.Items.Add(transform);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("复制图片", null, (_, _) => CopyImage());
        menu.Items.Add("保存图片…", null, (_, _) => SaveImage());
        menu.Items.Add("关闭贴图", null, (_, _) => Close());
        ContextMenuStrip = menu;
    }

    Form BuildToolbar()
    {
        var bar = new ToolbarForm(HandleShortcut)
        {
            AutoScaleMode = AutoScaleMode.None,
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ShowInTaskbar = false,
            TopMost = true,
            KeyPreview = true,
            Height = 36,
            BackColor = Color.FromArgb(248, 250, 252),
            Padding = new Padding(4, 3, 4, 3),
            Owner = this
        };
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(203, 213, 225));
            e.Graphics.DrawRectangle(pen, 0, 0, bar.Width - 1, bar.Height - 1);
        };
        bar.Deactivate += (_, _) => BeginInvoke(HideToolbarIfInactive);

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        Button MakeBtn(string text, string tip, int width = 30)
        {
            var b = new Button
            {
                Text = text,
                Width = width,
                Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(30, 41, 59),
                Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular),
                Margin = new Padding(1, 0, 1, 0),
                Padding = Padding.Empty,
                Cursor = Cursors.Hand,
                TabStop = false
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
            new ToolTip().SetToolTip(b, tip);
            return b;
        }

        Button MakeIconBtn(string iconKind, string tip)
        {
            var b = MakeBtn("", tip, 30);
            b.Paint += (_, e) =>
            {
                var c = b.Enabled ? b.ForeColor : Color.FromArgb(160, 174, 192);
                DrawIcon(e.Graphics, b.ClientRectangle, iconKind, c);
            };
            return b;
        }

        void AddTool(DrawTool tool, string iconKind, string tip)
        {
            var b = MakeIconBtn(iconKind, tip);
            b.Click += (_, _) => SelectTool(activeTool == tool ? DrawTool.None : tool);
            toolButtons[tool] = b;
            flow.Controls.Add(b);
        }

        void AddSep() => flow.Controls.Add(new Panel
        {
            Width = 1,
            Height = 20,
            BackColor = Color.FromArgb(203, 213, 225),
            Margin = new Padding(4, 4, 4, 4)
        });

        AddTool(DrawTool.Rect, "rect", "矩形");
        AddTool(DrawTool.Ellipse, "ellipse", "椭圆");
        AddTool(DrawTool.Line, "line", "线条");
        AddTool(DrawTool.Arrow, "arrow", "箭头");
        AddTool(DrawTool.Pencil, "pencil", "铅笔");
        AddTool(DrawTool.Marker, "marker", "马克笔");
        AddTool(DrawTool.Text, "text", "文字");
        AddSep();
        AddTool(DrawTool.Mosaic, "mosaic", "马赛克");
        AddTool(DrawTool.Blur, "blur", "高斯模糊");
        AddTool(DrawTool.Eraser, "eraser", "橡皮擦（点击或划过标注删除）");
        AddSep();

        string[] sizeLabels = ["细", "中", "粗"];
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var sb = MakeBtn(sizeLabels[i], $"画笔/文字大小：{sizeLabels[i]}", 26);
            sb.Click += (_, _) => { sizeIndex = idx; UpdateToolbarState(); };
            sizeButtons.Add((idx, sb));
            flow.Controls.Add(sb);
        }
        AddSep();

        Color[] palette =
        [
            Color.FromArgb(239, 68, 68),
            Color.FromArgb(245, 158, 11),
            Color.FromArgb(16, 185, 129),
            Color.FromArgb(37, 99, 235),
            Color.White,
            Color.FromArgb(30, 41, 59)
        ];
        foreach (var c in palette)
        {
            var color = c;
            var holder = new Panel { Width = 20, Height = 28, Padding = new Padding(2, 6, 2, 6), Cursor = Cursors.Hand };
            var swatch = new Panel { Dock = DockStyle.Fill, BackColor = color, Cursor = Cursors.Hand };
            swatch.Paint += (_, e) =>
            {
                bool selected = activeColor.ToArgb() == color.ToArgb();
                using var pen = new Pen(selected ? Color.FromArgb(37, 99, 235) : Color.FromArgb(148, 163, 184), selected ? 2 : 1);
                e.Graphics.DrawRectangle(pen, 0, 0, swatch.Width - 1, swatch.Height - 1);
            };
            swatch.Click += (_, _) => { activeColor = color; UpdateToolbarState(); };
            holder.Controls.Add(swatch);
            colorSwatches.Add((color, swatch));
            flow.Controls.Add(holder);
        }
        AddSep();

        undoBtn = MakeIconBtn("undo", "撤销 (Ctrl+Z)");
        undoBtn.Click += (_, _) => DoUndo();
        flow.Controls.Add(undoBtn);

        redoBtn = MakeIconBtn("redo", "重做 (Ctrl+Y)");
        redoBtn.Click += (_, _) => DoRedo();
        flow.Controls.Add(redoBtn);
        AddSep();

        var saveBtn = MakeBtn("保存", "保存图片 (Ctrl+S)", 40);
        saveBtn.Click += (_, _) => SaveImage();
        flow.Controls.Add(saveBtn);

        var copyBtn = MakeBtn("复制", "复制图片 (Ctrl+C)", 40);
        copyBtn.Click += (_, _) => CopyImage();
        flow.Controls.Add(copyBtn);

        var closeBtn = MakeIconBtn("close", "关闭贴图 (Esc)");
        closeBtn.Click += (_, _) => Close();
        flow.Controls.Add(closeBtn);

        bar.Controls.Add(flow);
        flow.PerformLayout();
        bar.Width = flow.PreferredSize.Width + 10;
        UpdateToolbarState();
        return bar;
    }

    static void DrawIcon(Graphics g, Rectangle bounds, string kind, Color color)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = bounds.X + bounds.Width / 2f;
        float cy = bounds.Y + bounds.Height / 2f;
        float x0 = cx - 7f, y0 = cy - 7f;
        using var pen = new Pen(color, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);

        switch (kind)
        {
            case "rect":
                g.DrawRectangle(pen, x0 + 1, y0 + 2, 12, 10);
                break;
            case "ellipse":
                g.DrawEllipse(pen, x0 + 1, y0 + 2, 12, 10);
                break;
            case "line":
                g.DrawLine(pen, x0 + 2, y0 + 12, x0 + 12, y0 + 2);
                break;
            case "arrow":
                g.DrawLine(pen, x0 + 2, y0 + 12, x0 + 11, y0 + 3);
                g.FillPolygon(brush, new[] { new PointF(x0 + 13, y0 + 1), new PointF(x0 + 7, y0 + 2.5f), new PointF(x0 + 11.5f, y0 + 7) });
                break;
            case "pencil":
                g.DrawLine(pen, x0 + 4, y0 + 10, x0 + 11, y0 + 3);
                g.DrawLine(pen, x0 + 2, y0 + 12, x0 + 4, y0 + 10);
                g.DrawLine(pen, x0 + 10, y0 + 2, x0 + 12, y0 + 4);
                break;
            case "marker":
                using (var wide = new Pen(Color.FromArgb(140, color), 4f) { StartCap = LineCap.Square, EndCap = LineCap.Square })
                    g.DrawLine(wide, x0 + 3, y0 + 11, x0 + 11, y0 + 3);
                g.DrawLine(pen, x0 + 2, y0 + 13, x0 + 6, y0 + 13);
                break;
            case "text":
                g.DrawLine(pen, x0 + 3, y0 + 2.5f, x0 + 11, y0 + 2.5f);
                g.DrawLine(pen, x0 + 7, y0 + 2.5f, x0 + 7, y0 + 12.5f);
                g.DrawLine(pen, x0 + 5, y0 + 12.5f, x0 + 9, y0 + 12.5f);
                break;
            case "mosaic":
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                        if ((r + c) % 2 == 0) g.FillRectangle(brush, x0 + 2 + c * 3.5f, y0 + 2 + r * 3.5f, 3.2f, 3.2f);
                break;
            case "blur":
                using (var outer = new Pen(Color.FromArgb(130, color), 1.4f))
                    g.DrawEllipse(outer, x0 + 1.5f, y0 + 1.5f, 11, 11);
                g.DrawEllipse(pen, x0 + 4, y0 + 4, 6, 6);
                g.FillEllipse(brush, cx - 1.3f, cy - 1.3f, 2.6f, 2.6f);
                break;
            case "eraser":
                g.DrawPolygon(pen, new[] { new PointF(x0 + 5, y0 + 3), new PointF(x0 + 12, y0 + 3), new PointF(x0 + 9, y0 + 11), new PointF(x0 + 2, y0 + 11) });
                g.DrawLine(pen, x0 + 9, y0 + 11, x0 + 13, y0 + 11);
                break;
            case "undo":
                g.DrawArc(pen, x0 + 3, y0 + 4, 9, 8, 220, 200);
                g.FillPolygon(brush, new[] { new PointF(x0 + 1.5f, y0 + 6), new PointF(x0 + 5.5f, y0 + 3), new PointF(x0 + 5.5f, y0 + 8.5f) });
                break;
            case "redo":
                g.DrawArc(pen, x0 + 2, y0 + 4, 9, 8, 120, 200);
                g.FillPolygon(brush, new[] { new PointF(x0 + 12.5f, y0 + 6), new PointF(x0 + 8.5f, y0 + 3), new PointF(x0 + 8.5f, y0 + 8.5f) });
                break;
            case "close":
                g.DrawLine(pen, x0 + 3, y0 + 3, x0 + 11, y0 + 11);
                g.DrawLine(pen, x0 + 11, y0 + 3, x0 + 3, y0 + 11);
                break;
        }
    }

    void ShowToolbar()
    {
        if (IsDisposed || toolbar.IsDisposed) return;
        PositionToolbar();
        if (!toolbar.Visible) toolbar.Show(this);
    }

    void HideToolbarIfInactive()
    {
        if (IsDisposed || toolbar.IsDisposed) return;
        if (ActiveForm != this && ActiveForm != toolbar && textEditor == null)
            toolbar.Hide();
    }

    void PositionToolbar()
    {
        if (IsDisposed || toolbar.IsDisposed) return;
        var screen = Screen.FromControl(this).WorkingArea;
        int x = Math.Clamp(Left + (Width - toolbar.Width) / 2, screen.Left + 6, Math.Max(screen.Left + 6, screen.Right - toolbar.Width - 6));
        int belowY = Bottom + 6;
        int aboveY = Top - toolbar.Height - 6;
        int y = belowY + toolbar.Height <= screen.Bottom - 6 ? belowY :
            aboveY >= screen.Top + 6 ? aboveY : Math.Max(screen.Top + 6, screen.Bottom - toolbar.Height - 6);
        toolbar.Location = new Point(x, y);
    }

    void SelectTool(DrawTool tool)
    {
        CommitTextEditor();
        activeTool = tool;
        UpdateToolbarState();
        UpdateCursor(PointToClient(Cursor.Position));
    }

    void UpdateToolbarState()
    {
        foreach (var (tool, btn) in toolButtons)
        {
            bool on = tool == activeTool;
            btn.BackColor = on ? Color.FromArgb(219, 234, 254) : Color.Transparent;
            btn.ForeColor = on ? Color.FromArgb(29, 78, 216) : Color.FromArgb(30, 41, 59);
        }
        foreach (var (idx, btn) in sizeButtons)
        {
            bool on = idx == sizeIndex;
            btn.BackColor = on ? Color.FromArgb(219, 234, 254) : Color.Transparent;
            btn.ForeColor = on ? Color.FromArgb(29, 78, 216) : Color.FromArgb(30, 41, 59);
        }
        foreach (var (_, swatch) in colorSwatches) swatch.Invalidate();
        if (undoBtn != null) undoBtn.Enabled = history.CanUndo;
        if (redoBtn != null) redoBtn.Enabled = history.CanRedo;
    }

    void DoUndo()
    {
        CommitTextEditor();
        if (history.Undo()) { UpdateToolbarState(); Invalidate(); }
    }

    void DoRedo()
    {
        CommitTextEditor();
        if (history.Redo()) { UpdateToolbarState(); Invalidate(); }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        HandleShortcut(keyData) || base.ProcessCmdKey(ref msg, keyData);

    bool HandleShortcut(Keys keyData)
    {
        if (textEditor != null)
        {
            if (keyData == Keys.Escape) { CancelTextEditor(); return true; }
            if (keyData == (Keys.Control | Keys.Enter)) { CommitTextEditor(); return true; }
            return false;
        }
        if (keyData == Keys.Escape)
        {
            if (activeTool != DrawTool.None) { SelectTool(DrawTool.None); return true; }
            Close();
            return true;
        }
        if (keyData == (Keys.Control | Keys.Z)) { DoUndo(); return true; }
        if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) { DoRedo(); return true; }
        if (keyData == (Keys.Control | Keys.C)) { CopyImage(); return true; }
        if (keyData == (Keys.Control | Keys.S)) { SaveImage(); return true; }
        return false;
    }

    Bitmap ExportAnnotated()
    {
        CommitTextEditor();
        return history.ExportRegion(picture, new Rectangle(Point.Empty, picture.Size));
    }

    void CopyImage()
    {
        try
        {
            using var exported = ExportAnnotated();
            Clipboard.SetImage(exported);
        }
        catch (ExternalException) { MessageBox.Show(this, "剪贴板正忙，请稍后再试。", Text); }
    }

    void SaveImage()
    {
        using var exported = ExportAnnotated();
        using var dialog = new SaveFileDialog
        {
            Title = "保存贴图",
            Filter = "PNG 图片 (*.png)|*.png|JPEG 图片 (*.jpg)|*.jpg",
            FileName = $"贴图_{DateTime.Now:yyyyMMdd_HHmmss}.png"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var format = dialog.FileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
            ? ImageFormat.Jpeg : ImageFormat.Png;
        exported.Save(dialog.FileName, format);
    }

    PointF ToPicturePoint(Point clientPoint)
    {
        var area = ImageArea;
        float x = (float)((clientPoint.X - area.X) * (double)picture.Width / Math.Max(1, area.Width));
        float y = (float)((clientPoint.Y - area.Y) * (double)picture.Height / Math.Max(1, area.Height));
        return new PointF(Math.Clamp(x, 0, picture.Width), Math.Clamp(y, 0, picture.Height));
    }

    Point HitCorner(Point p)
    {
        int grip = Math.Min(12, Math.Min(ClientSize.Width, ClientSize.Height) / 3);
        int x = p.X < grip ? -1 : p.X >= ClientSize.Width - grip ? 1 : 0;
        int y = p.Y < grip ? -1 : p.Y >= ClientSize.Height - grip ? 1 : 0;
        return x == 0 || y == 0 ? Point.Empty : new Point(x, y);
    }

    void UpdateCursor(Point p)
    {
        if (activeTool != DrawTool.None)
        {
            Cursor = activeTool == DrawTool.Text ? Cursors.IBeam : Cursors.Cross;
            return;
        }
        var hit = HitCorner(p);
        Cursor = hit.IsEmpty ? Cursors.SizeAll : hit.X == hit.Y ? Cursors.SizeNWSE : Cursors.SizeNESW;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right && activeTool != DrawTool.None)
        {
            if (textEditor != null) CancelTextEditor();
            else SelectTool(DrawTool.None);
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        if (activeTool == DrawTool.None)
        {
            if (e.Clicks == 2) { ResizePicture(1, e.Location); return; }
            corner = HitCorner(e.Location);
            grab = e.Location;
            dragStart = PointToScreen(grab);
            initialScale = scale;
            Capture = true;
            return;
        }

        if (activeTool == DrawTool.Text)
        {
            OpenTextEditor(e.Location);
            return;
        }

        drawing = true;
        drawAnchor = drawEnd = ToPicturePoint(e.Location);
        eraserSnap = false;
        activePoints.Clear();
        if (activeTool is DrawTool.Pencil or DrawTool.Marker) activePoints.Add(drawAnchor);
        else if (activeTool == DrawTool.Eraser && history.EraseAt(drawAnchor, ref eraserSnap))
        {
            UpdateToolbarState();
            Invalidate();
        }
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (drawing)
        {
            drawEnd = ToPicturePoint(e.Location);
            if (activeTool is DrawTool.Pencil or DrawTool.Marker)
            {
                if (activePoints.Count == 0 || Annotation.Hypot(drawEnd.X - activePoints[^1].X, drawEnd.Y - activePoints[^1].Y) >= 2f)
                    activePoints.Add(drawEnd);
            }
            else if (activeTool == DrawTool.Eraser)
            {
                if (history.EraseAt(drawEnd, ref eraserSnap)) UpdateToolbarState();
            }
            Invalidate();
            return;
        }
        if (!Capture || e.Button != MouseButtons.Left || activeTool != DrawTool.None)
        {
            UpdateCursor(e.Location);
            return;
        }
        var pointer = PointToScreen(e.Location);
        if (corner.IsEmpty) { Location = pointer - (Size)grab; return; }
        var dx = (pointer.X - dragStart.X) * corner.X;
        var dy = (pointer.Y - dragStart.Y) * corner.Y;
        double w = picture.Width, h = picture.Height;
        double change = (dx * w + dy * h) / (w * w + h * h);
        var area = ImageArea;
        ResizePicture(initialScale + change, new Point(corner.X < 0 ? area.Right : area.Left,
            corner.Y < 0 ? area.Bottom : area.Top));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        if (drawing)
        {
            drawing = false;
            Capture = false;
            if (BuildPendingAnnotation() is Annotation item) history.Add(item);
            activePoints.Clear();
            UpdateToolbarState();
            Invalidate();
            return;
        }
        Capture = false;
    }

    Annotation? BuildPendingAnnotation()
    {
        float w = StrokeWidths[sizeIndex];
        var rectF = RectangleF.FromLTRB(Math.Min(drawAnchor.X, drawEnd.X), Math.Min(drawAnchor.Y, drawEnd.Y),
            Math.Max(drawAnchor.X, drawEnd.X), Math.Max(drawAnchor.Y, drawEnd.Y));
        switch (activeTool)
        {
            case DrawTool.Rect:
                return rectF.Width >= 2 && rectF.Height >= 2 ? new RectAnnotation(rectF, activeColor, w, false) : null;
            case DrawTool.Ellipse:
                return rectF.Width >= 2 && rectF.Height >= 2 ? new RectAnnotation(rectF, activeColor, w, true) : null;
            case DrawTool.Line:
                return Annotation.Hypot(drawEnd.X - drawAnchor.X, drawEnd.Y - drawAnchor.Y) >= 2 ? new LineAnnotation(drawAnchor, drawEnd, activeColor, w, false) : null;
            case DrawTool.Arrow:
                return Annotation.Hypot(drawEnd.X - drawAnchor.X, drawEnd.Y - drawAnchor.Y) >= 4 ? new LineAnnotation(drawAnchor, drawEnd, activeColor, w, true) : null;
            case DrawTool.Pencil:
            case DrawTool.Marker:
                return activePoints.Count >= 2 ? new PathAnnotation(new List<PointF>(activePoints), activeColor, w, activeTool == DrawTool.Marker) : null;
            case DrawTool.Mosaic:
            case DrawTool.Blur:
                var rect = Rectangle.Round(rectF);
                return rect.Width >= 4 && rect.Height >= 4 ? new EffectAnnotation(rect, activeTool == DrawTool.Blur, EffectStrengths[sizeIndex]) : null;
            default:
                return null;
        }
    }

    void OpenTextEditor(Point clientLocation)
    {
        CommitTextEditor();
        float fontSize = FontSizes[sizeIndex];
        var area = ImageArea;
        int x = Math.Clamp(clientLocation.X, area.Left, Math.Max(area.Left, area.Right - 80));
        int y = Math.Clamp(clientLocation.Y, area.Top, Math.Max(area.Top, area.Bottom - 30));
        var box = new TextBox
        {
            Location = new Point(x, y),
            Width = Math.Max(100, Math.Min(240, area.Right - x - 4)),
            Height = (int)Math.Ceiling(fontSize * Math.Max(1, scale) * 2.2),
            Multiline = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
            ForeColor = activeColor,
            Font = new Font("Microsoft YaHei UI", (float)(fontSize * scale), FontStyle.Regular, GraphicsUnit.Pixel)
        };
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; CommitTextEditor(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CancelTextEditor(); }
        };
        box.LostFocus += (_, _) => CommitTextEditor();
        textEditor = box;
        Controls.Add(box);
        box.BringToFront();
        box.Focus();
    }

    void CommitTextEditor()
    {
        if (textEditor == null) return;
        var box = textEditor;
        textEditor = null;
        var text = box.Text.TrimEnd('\r', '\n');
        var picLoc = ToPicturePoint(box.Location);
        var color = box.ForeColor;
        float fontSize = FontSizes[sizeIndex];
        Controls.Remove(box);
        box.Dispose();
        if (!string.IsNullOrWhiteSpace(text))
        {
            history.Add(new TextAnnotation(picLoc, text, color, fontSize));
            UpdateToolbarState();
            Invalidate();
        }
    }

    void CancelTextEditor()
    {
        if (textEditor == null) return;
        var box = textEditor;
        textEditor = null;
        Controls.Remove(box);
        box.Dispose();
    }

    Point CenterPoint() => new(ClientSize.Width / 2, ClientSize.Height / 2);

    void Transform(RotateFlipType transform)
    {
        var center = CenterPoint();
        picture.RotateFlip(transform);
        ResizePicture(scale, center);
    }

    void ResizePicture(double value, Point anchor)
    {
        var old = ImageArea;
        scale = Math.Clamp(value, 0.1, Math.Min(4, (32767d - 2 * Frame) / Math.Max(picture.Width, picture.Height)));
        var width = Math.Max(1, (int)Math.Round(picture.Width * scale));
        var height = Math.Max(1, (int)Math.Round(picture.Height * scale));
        // Keep the pixel under the cursor stationary while changing the display size.
        var x = (anchor.X - old.X) / (double)Math.Max(1, old.Width);
        var y = (anchor.Y - old.Y) / (double)Math.Max(1, old.Height);
        Bounds = new Rectangle(Left + (int)Math.Round(x * (old.Width - width)),
            Top + (int)Math.Round(y * (old.Height - height)), width + 2 * Frame, height + 2 * Frame);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var steps = e.Delta / 120d;
        if ((ModifierKeys & Keys.Control) != 0) Opacity = Math.Clamp(Opacity + steps * 0.1, 0.2, 1);
        else ResizePicture(scale * Math.Pow(1.2, steps), e.Location);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(Color.FromArgb(35, 54, 78));
        using var accent = new SolidBrush(emphasis.Enabled ? Color.DeepSkyBlue : Color.SteelBlue);
        g.FillRectangle(accent, 1, 1, ClientSize.Width - 2, ClientSize.Height - 2);
        var area = ImageArea;
        g.DrawRectangle(Pens.White, Frame - 1, Frame - 1, area.Width + 1, area.Height + 1);

        using var composed = history.Items.Count > 0 || (drawing && BuildPendingAnnotation() != null)
            ? ComposeCurrent() : null;
        var source = composed ?? picture;
        if (area.Size == source.Size) g.DrawImageUnscaled(source, area.Location);
        else
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, area, new Rectangle(Point.Empty, source.Size), GraphicsUnit.Pixel);
        }
        int grip = Math.Min(6, Math.Min(ClientSize.Width, ClientSize.Height) / 3);
        foreach (int x in new[] { 0, ClientSize.Width - grip })
            foreach (int y in new[] { 0, ClientSize.Height - grip })
            {
                g.FillRectangle(Brushes.White, x, y, grip, grip);
                g.DrawRectangle(Pens.SteelBlue, x, y, grip - 1, grip - 1);
            }
    }

    Bitmap ComposeCurrent()
    {
        var bmp = history.ExportRegion(picture, new Rectangle(Point.Empty, picture.Size));
        if (drawing && BuildPendingAnnotation() is Annotation preview)
        {
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            preview.Draw(g, picture, Point.Empty);
        }
        return bmp;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { emphasis.Dispose(); menu.Dispose(); toolbar.Dispose(); picture.Dispose(); }
        base.Dispose(disposing);
    }
}
