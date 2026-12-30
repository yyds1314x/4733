// 战雷涂装工坊 · 原生贴画页（2D 画板，对齐原版 view-board：贴画/底图/工具/数位板/贴花/图层 + 底图与部位/导出设置/布局包/本机存档）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WtNative2
{
class StickerDecal
{
    public Bitmap bmp;
    public string name = "";
    public float cx, cy, w, rotDeg = 0f, alpha = 100f;
    public bool flipH = false, flipV = false, mirror = false;
}

class StickerDoc
{
    public int W = 1024, H = 1024;
    public List<Bitmap> layers = new List<Bitmap>();
    public List<string> names = new List<string>();
    public List<bool> visible = new List<bool>();
    public int active = 1;
    public List<StickerDecal> decals = new List<StickerDecal>();
    public int selectedDecal = -1;
    Bitmap comp;
    public bool dirty = true;

    public void DisposeAll()
    {
        foreach (var b in layers) { try { b.Dispose(); } catch { } }
        layers.Clear(); names.Clear(); visible.Clear();
        foreach (var d in decals) { try { if (d.bmp != null) d.bmp.Dispose(); } catch { } }
        decals.Clear(); selectedDecal = -1;
        if (comp != null) { comp.Dispose(); comp = null; }
    }
    public void InitNew(int w, int h)
    {
        DisposeAll();
        W = w; H = h;
        layers.Add(new Bitmap(w, h, PixelFormat.Format32bppArgb));
        layers.Add(new Bitmap(w, h, PixelFormat.Format32bppArgb));
        layers.Add(new Bitmap(w, h, PixelFormat.Format32bppArgb));
        names.Add("透明底"); names.Add("涂装 1"); names.Add("涂装 2");
        visible.Add(true); visible.Add(true); visible.Add(true);
        active = 1; dirty = true;
    }
    public void InitWithImage(Bitmap src)
    {
        if (src == null) { InitNew(W, H); return; }
        InitNew(src.Width, src.Height);
        names[0] = "底图（锁定）";
        using (Graphics g = Graphics.FromImage(layers[0])) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(src, 0, 0, W, H); }
        dirty = true;
    }
    public void AddLayer()
    {
        if (layers.Count >= 5) return;
        layers.Add(new Bitmap(W, H, PixelFormat.Format32bppArgb));
        names.Add("涂装 " + (layers.Count - 1)); visible.Add(true);
        active = layers.Count - 1; dirty = true;
    }
    public StickerDoc Clone()
    {
        StickerDoc d = new StickerDoc(); d.W = W; d.H = H; d.active = active; d.selectedDecal = selectedDecal;
        for (int i = 0; i < layers.Count; ++i)
        {
            d.layers.Add(layers[i].Clone(new Rectangle(0, 0, W, H), PixelFormat.Format32bppArgb));
            d.names.Add(names[i]); d.visible.Add(i < visible.Count ? visible[i] : true);
        }
        foreach (var dc in decals)
            d.decals.Add(new StickerDecal { bmp = dc.bmp != null ? new Bitmap(dc.bmp) : null, name = dc.name, cx = dc.cx, cy = dc.cy, w = dc.w, rotDeg = dc.rotDeg, alpha = dc.alpha, flipH = dc.flipH, flipV = dc.flipV, mirror = dc.mirror });
        d.dirty = true; return d;
    }
    public void ClearActive()
    {
        if (active <= 0 || active >= layers.Count) return;
        using (Graphics g = Graphics.FromImage(layers[active])) { g.CompositingMode = CompositingMode.SourceCopy; g.Clear(Color.Transparent); }
        dirty = true;
    }
    public Bitmap Composite()
    {
        if (!dirty && comp != null) return comp;
        if (comp == null || comp.Width != W || comp.Height != H) { if (comp != null) comp.Dispose(); comp = new Bitmap(W, H, PixelFormat.Format32bppArgb); }
        using (Graphics g = Graphics.FromImage(comp))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceOver;
            for (int i = 0; i < layers.Count; ++i) if (i >= visible.Count || visible[i]) g.DrawImage(layers[i], 0, 0, W, H);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            foreach (var d in decals)
            {
                if (d.bmp == null || d.w <= 1) continue;
                GraphicsState st = g.Save();
                g.TranslateTransform(d.cx, d.cy);
                if (d.rotDeg != 0f) g.RotateTransform(d.rotDeg);
                float sx = d.w / d.bmp.Width; if (d.mirror) sx = -sx; if (d.flipH) sx = -sx;
                float dh = d.w * d.bmp.Height / (float)d.bmp.Width;
                float sy = dh / d.bmp.Height; if (d.flipV) sy = -sy;
                g.ScaleTransform(sx, sy);
                if (d.alpha < 99.5f)
                {
                    ColorMatrix cm = new ColorMatrix(); cm.Matrix33 = Math.Max(0.02f, d.alpha / 100f);
                    using (ImageAttributes ia = new ImageAttributes()) { ia.SetColorMatrix(cm); g.DrawImage(d.bmp, new Rectangle(-d.bmp.Width / 2, -d.bmp.Height / 2, d.bmp.Width, d.bmp.Height), 0, 0, d.bmp.Width, d.bmp.Height, GraphicsUnit.Pixel, ia); }
                }
                else g.DrawImage(d.bmp, -d.bmp.Width / 2, -d.bmp.Height / 2, d.bmp.Width, d.bmp.Height);
                g.Restore(st);
            }
        }
        dirty = false;
        return comp;
    }
}

class StickerCanvas : Control
{
    public StickerDoc doc;
    public StickerStudio studio;
    public float zoom = 1f;
    public PointF pan = PointF.Empty;
    bool dragging, panning, previewing, draggingDecal;
    int dragDecalIdx = -1; float decalOffX, decalOffY;
    float lastPx, lastPy, startPx, startPy, rawPx, rawPy, smX, smY;
    Point panStartMouse; PointF panStartVal;
    Bitmap before;

    public StickerCanvas()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Th.StageBg;
        Cursor = Cursors.Cross;
    }
    public void ResetView() { zoom = 1f; pan = PointF.Empty; Invalidate(); }
    public RectangleF ImageRect()
    {
        if (doc == null || doc.W <= 0 || Width < 10 || Height < 10) return RectangleF.Empty;
        float pad = Th.S(18);
        float bs = Math.Min((Width - pad * 2) / doc.W, (Height - pad * 2) / doc.H);
        if (bs <= 0) return RectangleF.Empty;
        float sc = bs * zoom;
        float dw = doc.W * sc, dh = doc.H * sc;
        return new RectangleF(Width / 2f + pan.X - dw / 2f, Height / 2f + pan.Y - dh / 2f, dw, dh);
    }
    bool MapToImage(int sx, int sy, out float px, out float py)
    {
        px = py = 0; RectangleF r = ImageRect();
        if (r.Width <= 0) return false;
        px = (sx - r.X) / r.Width * doc.W; py = (sy - r.Y) / r.Height * doc.H;
        return px >= 0 && py >= 0 && px < doc.W && py < doc.H;
    }
    public void MapRaw(int sx, int sy, out float px, out float py)
    {
        px = py = 0; RectangleF r = ImageRect();
        if (r.Width <= 0) return;
        px = (sx - r.X) / r.Width * doc.W; py = (sy - r.Y) / r.Height * doc.H;
    }
    float DocScale() { RectangleF r = ImageRect(); return r.Width > 0 ? doc.W / r.Width : 1f; }
    float EffectiveBrushPx()
    {
        float bp = studio.brushPx;
        if (studio.brushUnit == "screen") bp *= DocScale();
        return Math.Max(1f, bp * studio.PenFactor());
    }
    Bitmap CloneActive()
    {
        int i = doc.active; if (i <= 0 || i >= doc.layers.Count) i = 1;
        return doc.layers[i].Clone(new Rectangle(0, 0, doc.W, doc.H), PixelFormat.Format32bppArgb);
    }
    void RestoreActive(Bitmap src)
    {
        int i = doc.active; if (i <= 0 || i >= doc.layers.Count) i = 1;
        using (Graphics g = Graphics.FromImage(doc.layers[i])) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(src, 0, 0, doc.W, doc.H); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        if (doc == null) return;
        RectangleF r = ImageRect();
        if (r.Width <= 0) return;
        using (SolidBrush sb = new SolidBrush(Th.Rgb(34, 38, 45))) g.FillRectangle(sb, r);
        int cs = Math.Max(6, Th.S(10));
        using (SolidBrush cb = new SolidBrush(Th.Rgb(26, 29, 35)))
            for (int y = 0; y * cs < r.Height; ++y) for (int x = 0; x * cs < r.Width; ++x)
                    if (((x + y) & 1) == 0) { float w = Math.Min(cs, r.Width - x * cs), h = Math.Min(cs, r.Height - y * cs); g.FillRectangle(cb, r.X + x * cs, r.Y + y * cs, w, h); }
        Bitmap c = doc.Composite();
        InterpolationMode old = g.InterpolationMode;
        g.InterpolationMode = zoom < 1.6f ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(c, r);
        g.InterpolationMode = old;
        using (Pen p = new Pen(Th.Line2, 1.5f)) g.DrawRectangle(p, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);
        if (dragging && !panning && (studio.tool == "brush" || studio.tool == "air" || studio.tool == "eraser" || studio.tool == "blur"))
        {
            float mx = (lastPx / doc.W) * r.Width + r.X, my = (lastPy / doc.H) * r.Height + r.Y;
            float rad = Math.Max(1, EffectiveBrushPx() * r.Width / doc.W * 0.5f);
            using (Pen p = new Pen(Th.Rgb(220, 220, 225), 1f)) g.DrawEllipse(p, mx - rad, my - rad, rad * 2, rad * 2);
        }
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (doc == null) return;
        float old = zoom;
        zoom = Math.Max(0.25f, Math.Min(16f, zoom * (e.Delta > 0 ? 1.15f : 1f / 1.15f)));
        if (zoom != old) { Invalidate(); if (studio != null) studio.UpdateZoom(); }
        base.OnMouseWheel(e);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (doc == null) return;
        Focus();
        if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle) { panning = true; panStartMouse = e.Location; panStartVal = pan; return; }
        if (e.Button != MouseButtons.Left) return;
        float px, py; if (!MapToImage(e.X, e.Y, out px, out py)) return;
        string tool = studio.tool;
        if (tool == "pick") { studio.PickAt(doc.Composite(), (int)px, (int)py); return; }
        if (tool == "decal")
        {
            int hit = studio.DecalAtPoint(doc, px, py);
            if (hit >= 0)
            {
                doc.selectedDecal = hit; studio.SyncDecalUi(true);
                dragDecalIdx = hit; draggingDecal = true; decalOffX = px - doc.decals[hit].cx; decalOffY = py - doc.decals[hit].cy;
                studio.SetStatus("已选中贴花“" + doc.decals[hit].name + "”；拖动可移动");
                return;
            }
            if (studio.HasPendingDecal) { studio.PlaceDecal(doc, px, py); return; }
            doc.selectedDecal = -1; studio.SyncDecalUi(true);
            studio.SetStatus("先在右栏贴画库选一张图，或点选画板上的贴花");
            return;
        }
        if (doc.active <= 0) { studio.SetStatus("底图是锁定层；请选中涂装层"); return; }
        if (tool == "fill") { studio.PushUndo(CloneActive()); studio.FloodFill(doc, (int)px, (int)py); return; }
        if (tool == "text") { studio.PushUndo(CloneActive()); studio.StampText(doc, px, py); return; }
        startPx = lastPx = rawPx = smX = px; startPy = lastPy = rawPy = smY = py;
        if (tool == "blur") { studio.PushUndo(CloneActive()); studio.BlurAt(doc, px, py); dragging = true; return; }
        if (tool == "brush" || tool == "air" || tool == "eraser") { studio.PushUndo(CloneActive()); dragging = true; StrokeTo(px, py, true); return; }
        if (tool == "line" || tool == "rect" || tool == "ellipse") { studio.PushUndo(CloneActive()); previewing = true; lastPx = px; lastPy = py; if (before != null) before.Dispose(); before = CloneActive(); Invalidate(); }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (doc == null) return;
        if (panning) { pan = new PointF(panStartVal.X + (e.X - panStartMouse.X), panStartVal.Y + (e.Y - panStartMouse.Y)); Invalidate(); return; }
        if (draggingDecal && e.Button == MouseButtons.Left && dragDecalIdx >= 0 && dragDecalIdx < doc.decals.Count)
        {
            float px, py; MapRaw(e.X, e.Y, out px, out py);
            StickerDecal dc = doc.decals[dragDecalIdx];
            float dh = dc.w * dc.bmp.Height / (float)dc.bmp.Width;
            dc.cx = Math.Max(dc.w / 2f, Math.Min(doc.W - dc.w / 2f, px - decalOffX));
            dc.cy = Math.Max(dh / 2f, Math.Min(doc.H - dh / 2f, py - decalOffY));
            doc.dirty = true; Invalidate(); return;
        }
        if (!dragging && !previewing) return;
        if (previewing && e.Button == MouseButtons.Left)
        {
            float px, py; MapRaw(e.X, e.Y, out px, out py);
            lastPx = Math.Max(0, Math.Min(doc.W - 1, px)); lastPy = Math.Max(0, Math.Min(doc.H - 1, py));
            RestoreActive(before);
            DrawShape(lastPx, lastPy);
            doc.dirty = true; Invalidate(); return;
        }
        if (dragging && e.Button == MouseButtons.Left)
        {
            float px, py; MapRaw(e.X, e.Y, out px, out py);
            px = Math.Max(0, Math.Min(doc.W - 1, px)); py = Math.Max(0, Math.Min(doc.H - 1, py));
            if (studio.tool == "blur") studio.BlurAt(doc, px, py);
            else
            {
                rawPx = px; rawPy = py;
                float dx = px - smX, dy = py - smY;
                float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                if (dist < 0.4f) return;
                if (studio.smooth <= 0.5f) { smX = px; smY = py; StrokeTo(px, py, false); }
                else
                {
                    float k = 1f - Math.Min(0.85f, studio.smooth / 100f);
                    float stepK = Math.Max(k, Math.Min(1f, dist / Math.Max(8f, studio.brushPx * 0.25f)));
                    smX += dx * stepK; smY += dy * stepK;
                    StrokeTo(smX, smY, false);
                }
            }
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (panning) { panning = false; return; }
        if (draggingDecal) { draggingDecal = false; dragDecalIdx = -1; studio.AfterLayerChange(); return; }
        if (previewing)
        {
            previewing = false;
            if (before != null) { before.Dispose(); before = null; }
            doc.dirty = true; Invalidate();
        }
        if (dragging && studio.smooth > 0.5f && (studio.tool == "brush" || studio.tool == "air" || studio.tool == "eraser"))
        {
            float dx = rawPx - lastPx, dy = rawPy - lastPy;
            if (dx * dx + dy * dy > 0.04f) StrokeTo(rawPx, rawPy, false);
        }
        dragging = false;
        studio.AfterLayerChange();
    }
    void DrawShape(float px, float py)
    {
        if (doc.active <= 0) return;
        float ex = Math.Max(0, Math.Min(doc.W - 1, px)), ey = Math.Max(0, Math.Min(doc.H - 1, py));
        Color sc = studio.color; Color c = Color.FromArgb((int)Math.Max(0, Math.Min(255, studio.opacity * 2.55f)), sc.R, sc.G, sc.B);
        using (Graphics g = Graphics.FromImage(doc.layers[doc.active]))
        using (SolidBrush b = new SolidBrush(c))
        using (Pen p = new Pen(c, Math.Max(1f, EffectiveBrushPx())))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (studio.tool == "line") { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawLine(p, startPx, startPy, ex, ey); }
            else
            {
                float x0 = Math.Min(startPx, ex), y0 = Math.Min(startPy, ey), w = Math.Abs(ex - startPx), h = Math.Abs(ey - startPy);
                if (w < 1 || h < 1) return;
                if (studio.tool == "rect") g.FillRectangle(b, x0, y0, w, h); else g.FillEllipse(b, x0, y0, w, h);
            }
        }
    }
    void StrokeTo(float px, float py, bool first)
    {
        if (doc.active <= 0) return;
        string tool = studio.tool;
        float r = Math.Max(0.5f, EffectiveBrushPx() * 0.5f);
        Color sc2 = studio.color; Color col = Color.FromArgb((int)Math.Max(0, Math.Min(255, studio.opacity * 2.55f)), sc2.R, sc2.G, sc2.B);
        using (Graphics g = Graphics.FromImage(doc.layers[doc.active]))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (tool == "eraser")
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                using (SolidBrush eb = new SolidBrush(Color.FromArgb(0, 0, 0, 0)))
                {
                    if (first) g.FillEllipse(eb, px - r, py - r, r * 2, r * 2);
                    else
                    {
                        float dx = px - lastPx, dy = py - lastPy; float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                        int n = Math.Max(1, (int)(dist / Math.Max(1f, r * 0.35f)));
                        for (int i = 1; i <= n; ++i) { float t = i / (float)n; float x = lastPx + dx * t, y = lastPy + dy * t; g.FillEllipse(eb, x - r, y - r, r * 2, r * 2); }
                    }
                }
            }
            else
            {
                if (first) Stamp(g, px, py, r, col, tool == "air");
                else
                {
                    float dx = px - lastPx, dy = py - lastPy; float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    int n = Math.Max(1, (int)(dist / Math.Max(1f, r * 0.35f)));
                    for (int i = 1; i <= n; ++i) { float t = i / (float)n; Stamp(g, lastPx + dx * t, lastPy + dy * t, r, col, tool == "air"); }
                }
            }
        }
        lastPx = px; lastPy = py; doc.dirty = true; Invalidate();
    }
    void Stamp(Graphics g, float x, float y, float r, Color col, bool air)
    {
        if (air)
        {
            for (int i = 0; i < 6; ++i)
            {
                float rr = r * (1f - i * 0.15f);
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(col.A * 0.2f), col.R, col.G, col.B))) g.FillEllipse(b, x - rr, y - rr, rr * 2, rr * 2);
            }
        }
        else using (SolidBrush b = new SolidBrush(col)) g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
    }
}

class StickerLibItem
{
    public string path, name, key;
    public bool local;
    public Bitmap thumb;
    public int presetIndex = -1;
}
class StickerLibGrid : Control
{
    public List<StickerLibItem> items = new List<StickerLibItem>();
    public int selected = -1;
    public Action<int> OnPick;
    int hover = -1, scroll = 0;
    public StickerLibGrid()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Th.Rgb(0x10, 0x14, 0x1a); Cursor = Cursors.Hand;
    }
    int Cols { get { return Width >= Th.S(250) ? 3 : 2; } }
    int TileW { get { int c = Cols; return Math.Max(Th.S(60), (Width - Th.S(4) * (c + 1)) / c); } }
    int RowH { get { return TileW + Th.S(20); } }
    public void SetItems(List<StickerLibItem> it) { items = it ?? new List<StickerLibItem>(); selected = -1; scroll = 0; Invalidate(); }
    int TotalH { get { int c = Cols; int rows = (items.Count + c - 1) / c; return rows * RowH + Th.S(4); } }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int nh = HitIndex(e.X, e.Y);
        if (nh != hover) { hover = nh; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int mx = Math.Max(0, TotalH - Height);
        scroll = Math.Max(0, Math.Min(mx, scroll - Math.Sign(e.Delta) * RowH / 2));
        Invalidate();
    }
    int HitIndex(int x, int y)
    {
        int c = Cols; int tw = TileW;
        int yy = y + scroll;
        int row = yy / RowH;
        if (row < 0) return -1;
        int col = (x - Th.S(4)) / (tw + Th.S(4));
        if (col < 0 || col >= c) return -1;
        int i = row * c + col;
        if (i < 0 || i >= items.Count) return -1;
        int lx = x - Th.S(4) - col * (tw + Th.S(4)), ly = yy - row * RowH;
        if (lx < 0 || lx > tw || ly < 0 || ly > RowH) return -1;
        return i;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int i = HitIndex(e.X, e.Y);
            if (i >= 0) { selected = i; Invalidate(); if (OnPick != null) OnPick(i); }
        }
        base.OnMouseDown(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        int c = Cols, tw = TileW, th = tw - Th.S(6);
        for (int i = 0; i < items.Count; ++i)
        {
            int row = i / c, col = i % c;
            int x = Th.S(4) + col * (tw + Th.S(4)), y = row * RowH - scroll;
            if (y + RowH < 0 || y > Height) continue;
            Rectangle tr = new Rectangle(x, y, tw, th);
            Rectangle rr = new Rectangle(x, y, tw, RowH - Th.S(2));
            bool sel = i == selected, hov = i == hover;
            Th.DrawRound(g, rr, Th.S(6), sel ? Th.Rgb(0x2a, 0x1b, 0x0f) : (hov ? Th.Rgb(0x1a, 0x20, 0x29) : Th.Rgb(0x12, 0x16, 0x1c)), sel ? Th.Rgb(0xff, 0x8a, 0x2f) : Th.Rgb(0x28, 0x30, 0x3b));
            using (SolidBrush sb = new SolidBrush(Th.Rgb(30, 34, 41))) g.FillRectangle(sb, tr.X + 2, tr.Y + 2, tr.Width - 4, tr.Height - 4);
            if (items[i].thumb != null)
            {
                Rectangle fit = FitRect(tr, items[i].thumb.Width, items[i].thumb.Height, 3);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(items[i].thumb, fit);
            }
            string nm = items[i].name;
            if (nm.Length > 9) nm = nm.Substring(0, 9) + "…";
            TextRenderer.DrawText(g, nm, Th.FTiny, new Rectangle(x + 2, tr.Bottom, tw - 4, Th.S(18)), sel ? Th.Rgb(0xff, 0xd2, 0xa4) : Th.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        if (TotalH > Height)
        {
            int sw = Th.S(5);
            int visH = Math.Max(Th.S(18), Height * Height / Math.Max(1, TotalH));
            int pos = (int)((float)scroll / Math.Max(1, TotalH - Height) * Math.Max(1, Height - visH));
            using (SolidBrush b = new SolidBrush(Th.Rgb(0x2b, 0x33, 0x40))) g.FillRectangle(b, Width - sw - 1, pos, sw, visH);
        }
    }
    public static Rectangle FitRect(Rectangle box, int sw, int sh, int pad)
    {
        int bw = Math.Max(1, box.Width - pad * 2), bh = Math.Max(1, box.Height - pad * 2);
        float k = Math.Min((float)bw / sw, (float)bh / sh);
        int w = Math.Max(1, (int)(sw * k)), h = Math.Max(1, (int)(sh * k));
        return new Rectangle(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }
}

class StickerCheck : Control
{
    public bool Checked;
    public event EventHandler Changed;
    bool hover;
    public StickerCheck(string text, bool check)
    {
        Text = text; Checked = check;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand; TabStop = false;
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { Checked = !Checked; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
        base.OnMouseDown(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        int bs = Th.S(15), by = (Height - bs) / 2;
        Rectangle br = new Rectangle(0, by, bs, bs);
        if (Checked) Th.FillRound(g, br, Th.S(4), Th.Accent);
        else Th.DrawRound(g, br, Th.S(4), Th.Rgb(0x0d, 0x10, 0x15), hover ? Th.Rgb(0x5a, 0x64, 0x74) : Th.Rgb(0x3a, 0x44, 0x52));
        if (Checked)
        {
            using (Pen p = new Pen(Th.Rgb(0x1a, 0x0b, 0x00), 2f)) { g.DrawLine(p, br.X + Th.S(3), br.Y + Th.S(8), br.X + Th.S(6), br.Y + Th.S(11)); g.DrawLine(p, br.X + Th.S(6), br.Y + Th.S(11), br.X + Th.S(12), br.Y + Th.S(4)); }
        }
        TextRenderer.DrawText(g, Text, Th.FSmall, new Rectangle(bs + Th.S(6), 0, Width - bs - Th.S(6), Height), Th.Body, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

class ColorSwatch : Control
{
    public Color Color = Color.FromArgb(0xff, 0x6a, 0x14);
    public event EventHandler Changed;
    public ColorSwatch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand; TabStop = false;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            using (ColorDialog d = new ColorDialog { Color = Color, FullOpen = true })
                if (d.ShowDialog(this) == DialogResult.OK) { Color = d.Color; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
        }
        base.OnMouseDown(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
        Th.FillRound(g, r, Th.S(5), Color);
        using (Pen p = new Pen(Th.Line2, 1.2f)) using (GraphicsPath gp = Th.Round(r, Th.S(5))) g.DrawPath(p, gp);
    }
}

class PenTestBox : Control
{
    public Color Color = Color.FromArgb(0xff, 0x6a, 0x14);
    public float WidthPx = 8f;
    public PenTestBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Th.Rgb(0xf2, 0xf4, 0xf8);
        Cursor = Cursors.Cross;
    }
    List<PointF> pts = new List<PointF>();
    bool down;
    public void Clear() { pts.Clear(); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; pts.Add(e.Location); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (down && e.Button == MouseButtons.Left) { pts.Add(e.Location); Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        using (Pen p = new Pen(Color, WidthPx) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            if (pts.Count >= 2) g.DrawLines(p, pts.ToArray());
            else if (pts.Count == 1) g.DrawEllipse(p, pts[0].X - WidthPx / 2, pts[0].Y - WidthPx / 2, WidthPx, WidthPx);
        }
        using (Pen b = new Pen(Th.Line2, 1f)) g.DrawRectangle(b, 0, 0, Width - 1, Height - 1);
    }
}

class StickerStudio : Control
{
    public MainForm main;
    public StickerDoc doc = new StickerDoc();
    public string tool = "brush";
    public Color color = Color.FromArgb(0xff, 0x6a, 0x14);
    public float brushPx = 200f;
    public int opacity = 100, fontSize = 160;
    public string textValue = "217";
    public string brushUnit = "texel";
    public float smooth = 0f;
    public string stickerName = "";
    public bool penEnabled = true, penAlpha = false, penEraserTip = true, penIgnoreTouch = true;
    public string penCurve = "linear"; public int penMin = 25;
    public string skinName = "my_skin", folderName = "", fromName = "body", toName = "body_c.dds";
    public int expSizeIdx = 1;
    public List<Bitmap> undo = new List<Bitmap>();
    Bitmap pendingDecal; string pendingDecalName = "";
    StickerDoc parkedDoc; string boardMode = "skin";
    public bool HasPendingDecal { get { return pendingDecal != null; } }
    string libDir;
    List<string> libPaths = new List<string>();
    List<StickerLibItem> libItems = new List<StickerLibItem>();

    class PartInfo { public string key, name; public Bitmap baseBmp; public StickerDoc doc; }
    List<PartInfo> parts = new List<PartInfo>();
    int activePart = -1;
    string partSourceLabel = "";
    string vehicleStem = "";
    string templateBlkText = "";
    List<Btn> partBtns = new List<Btn>();
    Panel slotPanel;

    Card leftCard, centerCard, rightCard;
    Panel leftScroll, rightScroll;
    StickerCanvas canvas;
    Txt txtStatus, txtFoot, txtDocInfo, txtZoom;
    Txt txtStickerState, txtBaseName, txtActiveLayer, txtDecalCount, txtLayerCount, txtTplState, txtVehicleBadge, txtPenStatus, txtPenDevice;
    Txt txtStickerHint, txtBaseHint, txtToolHint, txtDecalEditorName, txtPenStatus2;
    Txt txtSkinLbl, txtFolderLbl, txtFromLbl, txtToLbl, txtSizeLbl, txtCurveLbl, txtNameLbl, txtCanvasLbl;
    TextBox tbName, tbText, tbSkin, tbFolder, tbFrom, tbTo;
    Picker cbSize, cbBrushUnit, cbPenCurve, cbExpSize;
    SliderRow sFont, sBrush, sAlpha, sSmooth, sPenMin, sRot, sDAlpha;
    ColorSwatch swColor;
    StickerCheck chkPenPressure, chkPenAlpha, chkPenEraser, chkPenIgnore;
    PenTestBox penTest;
    Btn btnBackSkin, btnUndo, btnAddLayer, btnDelLocal, btnUseModel, btnPenClear, btnDelBoardDecal;
    Btn[] toolBtns = new Btn[11];
    Btn[] decalActs = new Btn[6];
    string[] toolKeys = { "brush", "air", "eraser", "line", "pick", "blur", "fill", "decal", "text", "rect", "ellipse" };
    string[] toolNames = { "画笔", "喷枪", "橡皮", "直线", "吸管", "模糊", "填充", "贴花", "文字", "矩形", "椭圆" };
    StickerLibGrid libGrid;
    LayerList layerList;
    Panel textRow;
    int lastW, lastH;
    bool uiBuilt = false;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd, string app, string idList);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    void SetCue(TextBox tb, string cue) { try { SendMessage(tb.Handle, 0x1501, (IntPtr)1, cue); } catch { } }
    static void DarkenScroll(Control p)
    {
        try
        {
            if (p == null || !p.IsHandleCreated) return;
            SetWindowTheme(p.Handle, "DarkMode_Explorer", null);
            int v = 1; DwmSetWindowAttribute(p.Handle, 20, ref v, 4);
        }
        catch { }
    }

    public StickerStudio(MainForm m)
    {
        main = m;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Th.Bg;
        libDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stickers");
        try { Directory.CreateDirectory(libDir); } catch { }
        doc.InitNew(1024, 1024);
        BuildUi();
    }
    void Add<T>(Control parent, T c) where T : Control
    {
        if (!(c is TextBox) && !(c is StickerCanvas) && !(c is PenTestBox) && !(c is ColorSwatch) && !(c is StickerCheck) && !(c is StickerLibGrid) && !(c is LayerList)) c.BackColor = parent.BackColor;
        parent.Controls.Add(c);
    }
    Btn Mk(Control parent, string text, BtnKind kind, Action click)
    {
        Btn b = new Btn(text, kind) { BackColor = parent.BackColor };
        if (click != null) b.Click += (s, e) => click();
        parent.Controls.Add(b); return b;
    }
    Txt Tk(Control parent, string text, Font f, Color fg)
    {
        Txt t = new Txt(text) { Font = f, Fg = fg }; Add(parent, t); return t;
    }
    TextBox MkTb(Control parent, string val, int max, string cue, bool dark)
    {
        TextBox tb = new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = dark ? Th.Rgb(0x0d, 0x10, 0x15) : Th.Rgb(0x0c, 0x10, 0x15), ForeColor = dark ? Th.Text : Th.Rgb(0xc8, 0xd2, 0xdf), MaxLength = max, Text = val };
        Add(parent, tb);
        if (!string.IsNullOrEmpty(cue)) { tb.HandleCreated += (s, e) => SetCue(tb, cue); }
        return tb;
    }

    public void RebuildUi()
    {
        SuspendLayout();
        List<Control> old = new List<Control>(); foreach (Control c in Controls) old.Add(c);
        Controls.Clear();
        libGrid = null; layerList = null; partBtns.Clear(); slotPanel = null; textRow = null; canvas = null;
        foreach (Control c in old) { try { c.Dispose(); } catch { } }
        BuildUi();
        ResumeLayout(false);
        LayoutNow();
        RefreshLib(); SyncLayers(); UpdateZoom(); SyncDecalUi(true);
        if (parkedDoc != null) btnBackSkin.Visible = true;
        if (parts.Count > 0) { txtTplState.Set(partSourceLabel); RebuildPartButtons(); UpdatePartButtonStates(); }
    }

    void BuildUi()
    {
        leftCard = new Card { Radius = 10, Fill = Th.Panel, Border = Th.Line };
        Controls.Add(leftCard);
        centerCard = new Card { Radius = 10, Fill = Th.Panel, Border = Th.Line };
        Controls.Add(centerCard);
        rightCard = new Card { Radius = 10, Fill = Th.Panel, Border = Th.Line };
        Controls.Add(rightCard);
        leftScroll = new Panel { BackColor = Th.Panel, AutoScroll = true, BorderStyle = BorderStyle.None };
        leftCard.Controls.Add(leftScroll);
        rightScroll = new Panel { BackColor = Th.Panel, AutoScroll = true, BorderStyle = BorderStyle.None };
        rightCard.Controls.Add(rightScroll);
        leftScroll.HandleCreated += (s, e) => DarkenScroll(leftScroll);
        rightScroll.HandleCreated += (s, e) => DarkenScroll(rightScroll);
        Panel L = leftScroll;

        // ================= 左栏：贴画 =================
        Tk(L, "贴画", Th.FSmallBold, Th.Text);
        txtStickerState = Tk(L, "皮肤画板", Th.FTiny, Th.Dim);
        txtNameLbl = Tk(L, "名称", Th.FTiny, Th.Dim);
        tbName = MkTb(L, "", 24, "留空 = 贴画 N", false);
        tbName.TextChanged += (s, e) => stickerName = tbName.Text.Trim();
        txtCanvasLbl = Tk(L, "画布", Th.FTiny, Th.Dim);
        cbSize = new Picker(); cbSize.Items = new string[] { "512 × 512", "1024 × 1024", "2048 × 2048" }; cbSize.SelectedIndex = 1; Add(L, cbSize);
        Mk(L, "新建贴画", BtnKind.SmallPrimary, NewSticker);
        Mk(L, "存进贴画库", BtnKind.Small, SaveToLibrary);
        btnBackSkin = Mk(L, "回到皮肤画板", BtnKind.Small, BackToSkin); btnBackSkin.Visible = false;
        txtStickerHint = Tk(L, "透明底画布；画完存进贴画库，可用于 3D 或贴花。", Th.FTiny, Th.Dim);

        // ================= 左栏：底图 =================
        Tk(L, "底图", Th.FSmallBold, Th.Text);
        txtBaseName = Tk(L, "未导入", Th.FTiny, Th.Dim);
        Mk(L, "导入底图", BtnKind.SmallPrimary, ImportBase);
        Mk(L, "重置", BtnKind.Small, ResetBase);
        txtBaseHint = Tk(L, "PNG/JPG/WebP；拖入=贴花，Shift+拖入=换底图。", Th.FTiny, Th.Dim);

        // ================= 左栏：工具 =================
        Tk(L, "工具", Th.FSmallBold, Th.Text);
        txtActiveLayer = Tk(L, "涂装 1", Th.FTiny, Th.Dim);
        for (int i = 0; i < toolBtns.Length; ++i)
        {
            int ti = i; toolBtns[i] = Mk(L, toolNames[i], BtnKind.Mini, () => SelectTool(toolKeys[ti]));
        }
        textRow = new Panel { BackColor = Th.Panel };
        L.Controls.Add(textRow);
        tbText = new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Th.Rgb(0x0d, 0x10, 0x15), ForeColor = Th.Text, MaxLength = 24, Text = "217" };
        textRow.Controls.Add(tbText);
        tbText.TextChanged += (s, e) => textValue = tbText.Text;
        sFont = new SliderRow(); sFont.Label = "字号"; sFont.Unit = "px"; sFont.Min = 12; sFont.Max = 800; sFont.Value = 160; sFont.BackColor = Th.Panel;
        textRow.Controls.Add(sFont); sFont.Changed += (s, e) => fontSize = (int)sFont.Value;
        textRow.Visible = false;

        swColor = new ColorSwatch { Color = color, BackColor = Th.Panel };
        L.Controls.Add(swColor);
        swColor.Changed += (s, e) => { color = swColor.Color; if (penTest != null) { penTest.Color = color; penTest.Invalidate(); } };
        sBrush = new SliderRow(); sBrush.Label = "笔刷"; sBrush.Unit = "px"; sBrush.Min = 2; sBrush.Max = 400; sBrush.Value = 200;
        Add(L, sBrush); sBrush.Changed += (s, e) => { brushPx = (float)sBrush.Value; if (canvas != null) canvas.Invalidate(); };
        cbBrushUnit = new Picker(); cbBrushUnit.Items = new string[] { "贴图像素（跟笔刷圈一致·推荐）", "屏幕像素（固定屏幕宽度）" }; cbBrushUnit.SelectedIndex = 0; Add(L, cbBrushUnit);
        cbBrushUnit.SelectedIndexChanged += (s, e) => { brushUnit = cbBrushUnit.SelectedIndex == 1 ? "screen" : "texel"; if (canvas != null) canvas.Invalidate(); };
        sAlpha = new SliderRow(); sAlpha.Label = "不透明度"; sAlpha.Unit = "%"; sAlpha.Min = 5; sAlpha.Max = 100; sAlpha.Value = 100;
        Add(L, sAlpha); sAlpha.Changed += (s, e) => opacity = (int)sAlpha.Value;
        sSmooth = new SliderRow(); sSmooth.Label = "笔迹平滑"; sSmooth.Unit = "%"; sSmooth.Min = 0; sSmooth.Max = 80; sSmooth.Value = 0;
        Add(L, sSmooth); sSmooth.Changed += (s, e) => smooth = (float)sSmooth.Value;
        btnUndo = Mk(L, "撤销", BtnKind.Small, DoUndo);
        Mk(L, "清空当前层", BtnKind.MiniDanger, () => { if (doc.active <= 0) { SetStatus("底图是锁定层；请选中涂装层"); return; } PushUndo(CloneActive()); doc.ClearActive(); AfterLayerChange(); });
        txtToolHint = Tk(L, "11 种工具见上方；点颜色块换色；文字/矩形/椭圆按住拖。", Th.FTiny, Th.Dim);

        // ================= 左栏：数位板 =================
        Tk(L, "数位板", Th.FSmallBold, Th.Text);
        txtPenDevice = Tk(L, "未检测", Th.FTiny, Th.Dim);
        chkPenPressure = new StickerCheck("启用笔压", true); Add(L, chkPenPressure);
        chkPenPressure.Changed += (s, e) => { penEnabled = chkPenPressure.Checked; };
        txtCurveLbl = Tk(L, "压感曲线", Th.FTiny, Th.Dim);
        cbPenCurve = new Picker(); cbPenCurve.Items = new string[] { "柔和（轻压更明显）", "线性", "硬朗（要更用力）" }; cbPenCurve.SelectedIndex = 1; Add(L, cbPenCurve);
        cbPenCurve.SelectedIndexChanged += (s, e) => { penCurve = cbPenCurve.SelectedIndex == 0 ? "soft" : cbPenCurve.SelectedIndex == 2 ? "firm" : "linear"; };
        sPenMin = new SliderRow(); sPenMin.Label = "最小笔径"; sPenMin.Unit = "%"; sPenMin.Min = 5; sPenMin.Max = 80; sPenMin.Value = 25;
        Add(L, sPenMin); sPenMin.Changed += (s, e) => penMin = (int)sPenMin.Value;
        chkPenAlpha = new StickerCheck("笔压也影响不透明度", false); Add(L, chkPenAlpha);
        chkPenAlpha.Changed += (s, e) => { penAlpha = chkPenAlpha.Checked; };
        chkPenEraser = new StickerCheck("笔尾当橡皮", true); Add(L, chkPenEraser);
        chkPenEraser.Changed += (s, e) => { penEraserTip = chkPenEraser.Checked; };
        chkPenIgnore = new StickerCheck("用笔时忽略手指误触", true); Add(L, chkPenIgnore);
        chkPenIgnore.Changed += (s, e) => { penIgnoreTouch = chkPenIgnore.Checked; };
        Tk(L, "在下面试笔", Th.FTiny, Th.Dim);
        btnPenClear = Mk(L, "清空", BtnKind.Mini, () => { if (penTest != null) penTest.Clear(); });
        penTest = new PenTestBox { Color = color, WidthPx = Th.S(6) };
        L.Controls.Add(penTest);
        txtPenStatus = Tk(L, "用笔在试笔区画几笔，或直接上画布。", Th.FTiny, Th.Dim);
        txtPenStatus2 = Tk(L, "鼠标模式无笔压；数位板切到笔模式后，压感选项生效。", Th.FTiny, Th.Dim);

        // ================= 左栏：贴花 =================
        Tk(L, "贴花", Th.FSmallBold, Th.Text);
        txtDecalCount = Tk(L, "0 张", Th.FTiny, Th.Dim);
        Mk(L, "导入贴花", BtnKind.SmallPrimary, ImportDecal);
        btnDelBoardDecal = Mk(L, "删除画板贴花", BtnKind.Small, DeleteDecal);
        Mk(L, "预设贴画 · 20", BtnKind.Small, OpenPresetDialog);
        libGrid = new StickerLibGrid(); L.Controls.Add(libGrid);
        libGrid.OnPick = idx => { if (idx >= 0 && idx < libItems.Count) { LoadDecalFromFile(libItems[idx].path, true, libItems[idx].name); UpdateLocalDeleteBtn(); } };
        btnDelLocal = Mk(L, "删除选中的本地贴花", BtnKind.Small, DeleteSelectedLocal);
        btnDelLocal.Enabled = false;
        txtDecalEditorName = Tk(L, "未选中", Th.FTiny, Th.Dim);
        string[] actN = { "放大", "缩小", "镜像", "水平翻", "垂直翻", "居中" };
        for (int i = 0; i < 6; ++i) { int ai = i; decalActs[i] = Mk(L, actN[i], BtnKind.Mini, () => DecalAction(ai)); }
        sRot = new SliderRow(); sRot.Label = "旋转"; sRot.Unit = "°"; sRot.Min = -180; sRot.Max = 180; sRot.Value = 0;
        Add(L, sRot); sRot.Changed += (s, e) => { StickerDecal d = CurDecal(); if (d != null) { d.rotDeg = (float)sRot.Value; doc.dirty = true; if (canvas != null) canvas.Invalidate(); } };
        sDAlpha = new SliderRow(); sDAlpha.Label = "贴花不透明度"; sDAlpha.Unit = "%"; sDAlpha.Min = 5; sDAlpha.Max = 100; sDAlpha.Value = 100;
        Add(L, sDAlpha); sDAlpha.Changed += (s, e) => { StickerDecal d = CurDecal(); if (d != null) { d.alpha = (float)sDAlpha.Value; doc.dirty = true; if (canvas != null) canvas.Invalidate(); } };

        // ================= 左栏：图层 =================
        Tk(L, "图层", Th.FSmallBold, Th.Text);
        txtLayerCount = Tk(L, "2 涂装层", Th.FTiny, Th.Dim);
        layerList = new LayerList(); Add(L, layerList);
        layerList.SelectedChanged += idx =>
        {
            if (idx == 0) { SetStatus("底图是锁定层；请选中涂装层"); SyncLayers(); return; }
            if (idx >= 0 && idx < doc.layers.Count) { doc.active = idx; SyncLayers(); }
        };
        layerList.EyeClicked += idx => { if (idx >= 0 && idx < doc.layers.Count && idx < doc.visible.Count) { doc.visible[idx] = !doc.visible[idx]; doc.dirty = true; SyncLayers(); if (canvas != null) canvas.Invalidate(); } };
        btnAddLayer = Mk(L, "＋ 添加透明图层", BtnKind.Small, () => { if (doc.layers.Count >= 5) { SetStatus("最多 4 个涂装层"); return; } doc.AddLayer(); SyncLayers(); AfterLayerChange(); });
        Tk(L, "底图锁定；涂装层可叠加。最多 4 个涂装层。", Th.FTiny, Th.Dim);

        // ================= 中间：画布 =================
        txtStatus = Tk(centerCard, "就绪", Th.FSmallBold, Th.Text);
        txtDocInfo = Tk(centerCard, "1024 × 1024", Th.FSmall, Th.Dim);
        Mk(centerCard, "−", BtnKind.Mini, () => { if (canvas != null) { canvas.zoom = Math.Max(0.25f, canvas.zoom / 1.2f); UpdateZoom(); canvas.Invalidate(); } });
        txtZoom = Tk(centerCard, "适应", Th.FTiny, Th.Text);
        Mk(centerCard, "+", BtnKind.Mini, () => { if (canvas != null) { canvas.zoom = Math.Min(16f, canvas.zoom * 1.2f); UpdateZoom(); canvas.Invalidate(); } });
        Mk(centerCard, "适应", BtnKind.Mini, () => { if (canvas != null) { canvas.ResetView(); UpdateZoom(); } });
        canvas = new StickerCanvas { doc = doc, studio = this };
        centerCard.Controls.Add(canvas);
        txtFoot = Tk(centerCard, "拖入 PNG/JPG = 贴花（落点即位置）· Shift = 换底图 · GLB = 载入 3D", Th.FTiny, Th.Dim);
        try
        {
            canvas.AllowDrop = true; centerCard.AllowDrop = true; AllowDrop = true;
            canvas.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            canvas.DragDrop += (s, e) => OnFileDrop(e);
        }
        catch { }

        // ================= 右栏：底图与部位 =================
        Panel R = rightScroll;
        Tk(R, "底图与部位", Th.FSmallBold, Th.Text);
        txtTplState = Tk(R, "未导入模板 / 模型", Th.FTiny, Th.Dim);
        btnUseModel = Mk(R, "用模型原版贴图", BtnKind.SmallPrimary, UseModelTexture);
        Mk(R, "导入模板文件夹", BtnKind.Small, ImportTemplateDir);
        Mk(R, "导入模板 ZIP", BtnKind.Small, ImportTemplateZip);
        slotPanel = new Panel { BackColor = Th.Panel }; R.Controls.Add(slotPanel);
        Tk(R, "用模型原版贴图或模板贴图；每个部位一张独立画布。", Th.FTiny, Th.Dim);

        // ================= 右栏：导出设置 =================
        Tk(R, "导出设置", Th.FSmallBold, Th.Text);
        txtVehicleBadge = Tk(R, "载具：未选择 · 用「载具库」选择", Th.FTiny, Th.Dim);
        txtSizeLbl = Tk(R, "DDS 尺寸", Th.FTiny, Th.Dim);
        cbExpSize = new Picker(); cbExpSize.Items = new string[] { "1024 × 1024", "2048 × 2048", "4096 × 4096（较慢）" }; cbExpSize.SelectedIndex = 1; Add(R, cbExpSize);
        cbExpSize.SelectedIndexChanged += (s, e) => expSizeIdx = cbExpSize.SelectedIndex;
        txtSkinLbl = Tk(R, "皮肤名", Th.FTiny, Th.Dim);
        tbSkin = MkTb(R, "my_skin", 48, "", true); tbSkin.TextChanged += (s, e) => skinName = tbSkin.Text.Trim();
        txtFolderLbl = Tk(R, "涂装文件夹名字", Th.FTiny, Th.Dim);
        tbFolder = MkTb(R, "", 80, "默认：载具内部名 皮肤名", true); tbFolder.TextChanged += (s, e) => folderName = tbFolder.Text.Trim();
        txtFromLbl = Tk(R, "from:t", Th.FTiny, Th.Dim);
        tbFrom = MkTb(R, "body", 80, "", true); tbFrom.TextChanged += (s, e) => fromName = tbFrom.Text.Trim();
        txtToLbl = Tk(R, "to:t", Th.FTiny, Th.Dim);
        tbTo = MkTb(R, "body_c.dds", 80, "", true); tbTo.TextChanged += (s, e) => toName = tbTo.Text.Trim();
        Mk(R, "导出 DDS", BtnKind.SmallPrimary, ExportDds);
        Mk(R, "导出 DDS + BLK", BtnKind.Small, ExportDdsBlk);
        Mk(R, "导出文件夹", BtnKind.SmallPrimary, ExportFolder);
        Mk(R, "导出 ZIP（备用）", BtnKind.Small, ExportZip);
        Tk(R, "导出文件夹 = .blk + .dds，直接放进 UserSkins。", Th.FTiny, Th.Dim);

        // ================= 右栏：2D 布局包 =================
        Tk(R, "2D 布局包", Th.FSmallBold, Th.Text);
        Mk(R, "导出 2D 布局包", BtnKind.Small, ExportLayoutPack);
        Mk(R, "加载布局包", BtnKind.Small, ImportLayoutPack);
        Tk(R, "保存底图/涂装层/贴花/各部位；无需 GLB 即可继续画。", Th.FTiny, Th.Dim);

        // ================= 右栏：本机存档 =================
        Tk(R, "本机存档", Th.FSmallBold, Th.Text);
        Mk(R, "保存到本机", BtnKind.Small, SaveLocal);
        Mk(R, "打开本机存档", BtnKind.Small, LoadLocal);
        Tk(R, "保存或打开电脑上的 .wtlocal 存档文件。", Th.FTiny, Th.Dim);

        uiBuilt = true;
        SelectTool("brush");
        UpdateZoom();
        if (canvas != null) canvas.HandleCreated += (s, e) => { SetCue(tbName, "留空 = 贴画 N"); SetCue(tbFolder, "默认：载具内部名 皮肤名"); };
    }

    void OnFileDrop(DragEventArgs e)
    {
        try
        {
            string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (fs == null || fs.Length == 0) return;
            bool shift = (Control.ModifierKeys & Keys.Shift) != 0;
            foreach (string f in fs)
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".glb" || ext == ".gltf") { try { main.OpenModelFromPath(f); } catch { } continue; }
                if (shift) { try { using (Bitmap src = new Bitmap(f)) { ApplyBaseImage(src); txtBaseName.Set(Path.GetFileName(f)); } } catch { } }
                else LoadDecalFromFile(f, true, Path.GetFileNameWithoutExtension(f));
            }
        }
        catch (Exception ex) { SetStatus("拖入处理失败：" + ex.Message); }
    }

    // ---------------- 文档与部位 ----------------
    Bitmap CloneActive()
    {
        int i = doc.active; if (i <= 0 || i >= doc.layers.Count) i = 1;
        return doc.layers[i].Clone(new Rectangle(0, 0, doc.W, doc.H), PixelFormat.Format32bppArgb);
    }
    public void PushUndo(Bitmap before)
    {
        undo.Add(before);
        while (undo.Count > 16) { try { undo[0].Dispose(); } catch { } undo.RemoveAt(0); }
    }
    void ClearUndo() { foreach (var b in undo) { try { b.Dispose(); } catch { } } undo.Clear(); }
    void DoUndo()
    {
        if (undo.Count == 0) { SetStatus("没有可撤销的操作"); return; }
        Bitmap b = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1);
        int i = doc.active; if (i <= 0 || i >= doc.layers.Count) i = 1;
        using (Graphics g = Graphics.FromImage(doc.layers[i])) { g.CompositingMode = CompositingMode.SourceCopy; g.DrawImage(b, 0, 0, doc.W, doc.H); }
        b.Dispose(); doc.dirty = true; AfterLayerChange();
    }
    public void AfterLayerChange()
    {
        doc.dirty = true;
        if (uiBuilt && txtDecalCount != null) { SyncLayers(); txtDecalCount.Set(doc.decals.Count + " 张"); }
        if (canvas != null) canvas.Invalidate();
    }
    static Rectangle OpaqueBounds(Bitmap b)
    {
        int w = b.Width, h = b.Height;
        BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int minx = w, miny = h, maxx = -1, maxy = -1;
        try
        {
            byte[] buf = new byte[bd.Stride * h];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            for (int y = 0; y < h; ++y)
            {
                int row = y * bd.Stride;
                for (int x = 0; x < w; ++x)
                {
                    if (buf[row + x * 4 + 3] > 8)
                    {
                        if (x < minx) minx = x; if (x > maxx) maxx = x;
                        if (y < miny) miny = y; if (y > maxy) maxy = y;
                    }
                }
            }
        }
        finally { b.UnlockBits(bd); }
        return maxx < 0 ? Rectangle.Empty : new Rectangle(minx, miny, maxx - minx + 1, maxy - miny + 1);
    }
    static bool DocHasContent(StickerDoc d)
    {
        if (d.decals.Count > 0) return true;
        try { return !OpaqueBounds(d.Composite()).IsEmpty; } catch { return true; }
    }
    int NextStickerNo()
    {
        for (int n = 1; n < 9999; ++n) if (!File.Exists(Path.Combine(libDir, "贴画 " + n + ".png"))) return n;
        return 9999;
    }
    void SaveCurrentPart()
    {
        if (activePart < 0 || activePart >= parts.Count) return;
        if (parts[activePart].doc != null) parts[activePart].doc.DisposeAll();
        parts[activePart].doc = doc.Clone();
    }
    void ClearParts()
    {
        foreach (var p in parts) { try { if (p.doc != null) p.doc.DisposeAll(); if (p.baseBmp != null) p.baseBmp.Dispose(); } catch { } }
        parts.Clear(); activePart = -1; partSourceLabel = ""; vehicleStem = ""; templateBlkText = "";
        RebuildPartButtons();
    }
    void LoadParts(List<PartInfo> list, string label, int startIdx = 0)
    {
        ClearParts();
        parts = list; partSourceLabel = label; activePart = -1;
        RebuildPartButtons();
        if (parts.Count == 0) return;
        int idx = Math.Max(0, Math.Min(parts.Count - 1, startIdx));
        activePart = idx;
        StickerDoc nd = new StickerDoc(); nd.W = parts[idx].baseBmp.Width; nd.H = parts[idx].baseBmp.Height; nd.InitWithImage(parts[idx].baseBmp);
        StickerDoc old = doc; doc = nd; if (canvas != null) canvas.doc = doc;
        try { old.DisposeAll(); } catch { }
        ClearUndo(); boardMode = "skin"; if (btnBackSkin != null) btnBackSkin.Visible = parkedDoc != null;
        if (uiBuilt && txtTplState != null)
        {
            txtTplState.Set(partSourceLabel);
            txtVehicleBadge.Set(vehicleStem != "" ? "载具：" + vehicleStem + " · 模板/模型已导入" : "载具：未选择 · 用「载具库」选择");
            UpdatePartButtonStates(); SyncLayers(); UpdateZoom(); txtDocInfo.Set(doc.W + " × " + doc.H);
            LayoutRight();
        }
        if (canvas != null) { canvas.ResetView(); canvas.Invalidate(); }
    }
    void SwitchPart(int idx)
    {
        if (idx < 0 || idx >= parts.Count || idx == activePart) return;
        SaveCurrentPart();
        StickerDoc old = doc;
        if (parts[idx].doc != null) doc = parts[idx].doc.Clone();
        else { doc = new StickerDoc(); doc.W = parts[idx].baseBmp.Width; doc.H = parts[idx].baseBmp.Height; doc.InitWithImage(parts[idx].baseBmp); }
        activePart = idx;
        if (canvas != null) canvas.doc = doc;
        try { old.DisposeAll(); } catch { }
        ClearUndo(); boardMode = "skin";
        UpdatePartButtonStates(); SyncLayers(); SyncDecalUi(true); UpdateZoom();
        txtDocInfo.Set(doc.W + " × " + doc.H);
        if (canvas != null) { canvas.ResetView(); canvas.Invalidate(); }
        SetStatus("已切换部位：" + parts[idx].name);
    }
    void RebuildPartButtons()
    {
        partBtns.Clear();
        if (slotPanel == null) return;
        slotPanel.Controls.Clear();
        for (int i = 0; i < parts.Count; ++i)
        {
            int idx = i;
            Btn b = new Btn(parts[i].name, BtnKind.Mini) { BackColor = Th.Panel };
            b.Click += (s, e) => SwitchPart(idx);
            slotPanel.Controls.Add(b); partBtns.Add(b);
        }
        slotPanel.Visible = parts.Count > 0;
    }
    void UpdatePartButtonStates()
    {
        for (int i = 0; i < partBtns.Count; ++i) { partBtns[i].On = i == activePart; partBtns[i].Invalidate(); }
    }

    void NewSticker()
    {
        if (boardMode == "sticker" && DocHasContent(doc))
        {
            if (MessageBox.Show(this, "当前这张贴画还没存进贴画库，新建会丢掉它。继续？", "新建贴画", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        }
        if (boardMode != "sticker")
        {
            if (parkedDoc != null) parkedDoc.DisposeAll();
            parkedDoc = doc.Clone();
        }
        int sz = cbSize.SelectedIndex == 0 ? 512 : cbSize.SelectedIndex == 2 ? 2048 : 1024;
        doc.InitNew(sz, sz);
        ClearUndo();
        boardMode = "sticker";
        stickerName = tbName != null ? tbName.Text.Trim() : stickerName;
        btnBackSkin.Visible = parkedDoc != null;
        txtStickerState.Set("贴画");
        txtDocInfo.Set(sz + " × " + sz);
        if (canvas != null) { canvas.doc = doc; canvas.ResetView(); }
        UpdateZoom(); SyncLayers(); AfterLayerChange(); SyncDecalUi(true);
        SetStatus("已新建透明贴画画布 " + sz + "×" + sz + "（透明底 + 涂装 1 + 涂装 2），画完点「存进贴画库」");
    }
    void BackToSkin()
    {
        if (parkedDoc == null) { SetStatus("没有停放的皮肤画板"); return; }
        StickerDoc old = doc; doc = parkedDoc; parkedDoc = null;
        try { old.DisposeAll(); } catch { }
        ClearUndo(); boardMode = "skin"; canvas.doc = doc;
        btnBackSkin.Visible = false;
        txtStickerState.Set("皮肤画板");
        txtDocInfo.Set(doc.W + " × " + doc.H);
        canvas.ResetView(); UpdateZoom(); SyncLayers(); AfterLayerChange(); SyncDecalUi(true);
        SetStatus("已回到皮肤画板");
    }
    void ApplyBaseImage(Bitmap src)
    {
        if (doc.layers.Count <= 1) { doc.InitWithImage(src); ClearUndo(); }
        else
        {
            using (Graphics g = Graphics.FromImage(doc.layers[0])) { g.CompositingMode = CompositingMode.SourceCopy; g.Clear(Color.Transparent); g.DrawImage(src, 0, 0, doc.W, doc.H); }
            doc.dirty = true;
        }
        boardMode = "skin"; txtStickerState.Set("皮肤画板");
    }
    void ImportBase()
    {
        using (OpenFileDialog d = new OpenFileDialog { Title = "导入底图", Filter = "图片 (*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.dds)|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.dds" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                Bitmap src = d.FileName.ToLowerInvariant().EndsWith(".dds") ? DecodeDds(File.ReadAllBytes(d.FileName)) : new Bitmap(d.FileName);
                if (src == null) { SetStatus("无法解码该图片"); return; }
                using (src) ApplyBaseImage(src);
                if (activePart >= 0 && activePart < parts.Count) { parts[activePart].baseBmp.Dispose(); parts[activePart].baseBmp = doc.layers[0].Clone(new Rectangle(0, 0, doc.W, doc.H), PixelFormat.Format32bppArgb); }
                txtBaseName.Set(Path.GetFileName(d.FileName));
                AfterLayerChange(); SetStatus("底图已导入：" + Path.GetFileName(d.FileName));
            }
            catch (Exception ex) { SetStatus("导入失败：" + ex.Message); }
        }
    }
    void ResetBase()
    {
        using (Graphics g = Graphics.FromImage(doc.layers[0])) { g.CompositingMode = CompositingMode.SourceCopy; g.Clear(Color.Transparent); }
        doc.dirty = true; txtBaseName.Set("未导入"); AfterLayerChange(); SetStatus("底图已重置为透明");
    }
    void SaveToLibrary()
    {
        try
        {
            Bitmap comp = doc.Composite();
            Rectangle bb = OpaqueBounds(comp);
            if (bb.Width <= 0 || bb.Height <= 0) { SetStatus("画板还是空的：先画点什么或放一张贴花，再存进贴画库"); return; }
            int maxSide = Math.Max(bb.Width, bb.Height);
            float k = maxSide > 1400 ? 1400f / maxSide : 1f;
            int ow = Math.Max(1, (int)Math.Round(bb.Width * k)), oh = Math.Max(1, (int)Math.Round(bb.Height * k));
            string nm = tbName != null ? tbName.Text.Trim() : stickerName.Trim();
            if (string.IsNullOrWhiteSpace(nm)) nm = "贴画 " + NextStickerNo();
            foreach (char c in Path.GetInvalidFileNameChars()) nm = nm.Replace(c, '_');
            string path = Path.Combine(libDir, nm + ".png");
            string tmp = path + ".tmp";
            using (Bitmap outb = new Bitmap(ow, oh, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(outb))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(comp, new Rectangle(0, 0, ow, oh), bb, GraphicsUnit.Pixel);
                }
                outb.Save(tmp, ImageFormat.Png);
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            stickerName = nm;
            RefreshLib();
            LoadDecalFromFile(path, false, nm);
            SelectTool("decal");
            SetStatus("已存进贴画库：“" + nm + "” · " + ow + "×" + oh + "（已设为当前贴花，点画板放置）");
        }
        catch (Exception ex) { SetStatus("保存失败：" + ex.Message); }
    }

    // ---------------- 贴花库 ----------------
    static Bitmap MakeThumb(string path)
    {
        try
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (Image src = Image.FromStream(fs))
            {
                int max = 96;
                float k = Math.Min(1f, (float)max / Math.Max(src.Width, src.Height));
                int w = Math.Max(1, (int)(src.Width * k)), h = Math.Max(1, (int)(src.Height * k));
                Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(src, 0, 0, w, h); }
                return b;
            }
        }
        catch { return null; }
    }
    void RefreshLib()
    {
        foreach (var it in libItems) { try { if (it.thumb != null) it.thumb.Dispose(); } catch { } }
        libItems.Clear(); libPaths.Clear();
        for (int i = 0; i < MainForm.PresetCount; ++i)
        {
            string pp = null; try { pp = MainForm.EnsurePresetDecal(i); } catch { }
            if (string.IsNullOrEmpty(pp)) continue;
            libItems.Add(new StickerLibItem { path = pp, name = MainForm.PresetNames[i], local = false, presetIndex = i, thumb = MakeThumb(pp) });
            libPaths.Add(pp);
        }
        try
        {
            if (Directory.Exists(libDir)) foreach (string f in Directory.GetFiles(libDir, "*.png"))
                {
                    if (Path.GetFileName(f).StartsWith("_")) continue;
                    libItems.Add(new StickerLibItem { path = f, name = Path.GetFileNameWithoutExtension(f), local = true, thumb = MakeThumb(f) });
                    libPaths.Add(f);
                }
        }
        catch { }
        if (libGrid != null) libGrid.SetItems(libItems);
        UpdateLocalDeleteBtn();
    }
    void UpdateLocalDeleteBtn()
    {
        bool can = libGrid != null && libGrid.selected >= 0 && libGrid.selected < libItems.Count && libItems[libGrid.selected].local;
        if (btnDelLocal != null) { btnDelLocal.Enabled = can; btnDelLocal.Invalidate(); }
    }
    void DeleteSelectedLocal()
    {
        if (libGrid == null || libGrid.selected < 0 || libGrid.selected >= libItems.Count) { SetStatus("先在贴花库里选一张本地贴花"); return; }
        StickerLibItem it = libItems[libGrid.selected];
        if (!it.local) { SetStatus("只能删除本地保存的贴花（预设贴花不可删除）"); return; }
        if (MessageBox.Show(this, "删除本地贴花“" + it.name + "”？", "删除本地贴花", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        try { File.Delete(it.path); RefreshLib(); SetStatus("已删除本地贴花：" + it.name); }
        catch (Exception ex) { SetStatus("删除失败：" + ex.Message); }
    }
    void LoadDecalFromFile(string path, bool setCurrent, string displayName = null)
    {
        try
        {
            Bitmap src;
            if (path.ToLowerInvariant().EndsWith(".dds")) src = DecodeDds(File.ReadAllBytes(path));
            else using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (Image im = Image.FromStream(fs)) src = new Bitmap(im);
            if (src == null) { SetStatus("读取贴花失败：不支持的图片格式"); return; }
            if (pendingDecal != null) pendingDecal.Dispose();
            pendingDecal = src;
            pendingDecalName = string.IsNullOrEmpty(displayName) ? Path.GetFileNameWithoutExtension(path) : displayName;
            UpdateLocalDeleteBtn();
            if (setCurrent) { SelectTool("decal"); SetStatus("已选：" + pendingDecalName + " · 点画板放置"); }
            SyncDecalUi(true);
        }
        catch (Exception ex) { SetStatus("读取贴花失败：" + ex.Message); }
    }
    void ImportDecal()
    {
        using (OpenFileDialog d = new OpenFileDialog { Title = "导入贴花", Filter = "图片 (*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.dds)|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.dds", Multiselect = true })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            LoadDecalFromFile(d.FileName, true, Path.GetFileNameWithoutExtension(d.FileName));
        }
    }
    void OpenPresetDialog()
    {
        DecalLibPicker.Picked pick = DecalLibPicker.Pick(this, libDir, Th.Rgb(0xf2, 0xf2, 0xf2));
        if (pick != null) LoadDecalFromFile(pick.Path, true, pick.Name);
    }

    // ---------------- 工具绘制 ----------------
    public void SetStatus(string s) { if (txtStatus != null) txtStatus.Set(s); }
    public float PenFactor() { return 1f; }
    public void SelectTool(string t)
    {
        tool = t;
        for (int i = 0; i < toolKeys.Length; ++i) if (toolBtns[i] != null) { toolBtns[i].On = toolKeys[i] == t; toolBtns[i].Invalidate(); }
        if (textRow != null)
        {
            bool show = t == "text";
            if (textRow.Visible != show) { textRow.Visible = show; LayoutLeft(); }
        }
        string msg;
        if (t == "decal") msg = pendingDecal == null ? "（先在下方贴画库选一张图，或点选画板上的贴花）" : "（已选：" + pendingDecalName + " · 点画板放置）";
        else if (t == "text") msg = "（输入文字、调字号后点画板落字）";
        else msg = "";
        SetStatus("工具：" + toolNames[Math.Max(0, Array.IndexOf(toolKeys, t))] + msg);
    }
    public void PickAt(Bitmap comp, int x, int y)
    {
        if (comp == null || x < 0 || y < 0 || x >= comp.Width || y >= comp.Height) return;
        Color c = comp.GetPixel(x, y); color = Color.FromArgb(255, c.R, c.G, c.B);
        if (swColor != null) { swColor.Color = color; swColor.Invalidate(); }
        if (penTest != null) { penTest.Color = color; penTest.Invalidate(); }
        SetStatus("吸取颜色 #" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2"));
    }
    public void StampText(StickerDoc d, float x, float y)
    {
        if (string.IsNullOrEmpty(textValue) || d.active <= 0) return;
        using (Graphics g = Graphics.FromImage(d.layers[d.active]))
        using (Font f = new Font("Microsoft YaHei UI", Math.Max(6f, fontSize * 0.72f), FontStyle.Bold))
        {
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Color c = Color.FromArgb((int)Math.Max(0, Math.Min(255, opacity * 2.55f)), color.R, color.G, color.B);
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(textValue, f, b, new PointF(x, y), sf);
        }
        d.dirty = true; AfterLayerChange();
    }
    public void PlaceDecal(StickerDoc d, float x, float y)
    {
        if (pendingDecal == null) { SetStatus("还没有贴花：先在下方贴画库选一张图，或点「导入贴花」"); return; }
        float maxW = Math.Min(360f, d.W * 0.34f);
        float k = Math.Min(1f, maxW / Math.Max(1, pendingDecal.Width));
        float w = Math.Max(24f, pendingDecal.Width * k);
        float dh = w * pendingDecal.Height / Math.Max(1, pendingDecal.Width);
        float cx = Math.Max(w / 2f, Math.Min(d.W - w / 2f, x));
        float cy = Math.Max(dh / 2f, Math.Min(d.H - dh / 2f, y));
        StickerDecal it = new StickerDecal { bmp = new Bitmap(pendingDecal), name = pendingDecalName, cx = cx, cy = cy, w = w, alpha = 100f };
        d.decals.Add(it); d.selectedDecal = d.decals.Count - 1; d.dirty = true;
        pendingDecal.Dispose(); pendingDecal = null;
        SyncDecalUi(true); AfterLayerChange();
        SetStatus("已放置贴花“" + it.name + "”；拖动可移动");
    }
    public int DecalAtPoint(StickerDoc d, float px, float py)
    {
        for (int i = d.decals.Count - 1; i >= 0; --i)
        {
            StickerDecal dc = d.decals[i];
            if (dc.bmp == null || dc.w <= 1) continue;
            float dx = px - dc.cx, dy = py - dc.cy;
            double rad = -(dc.rotDeg) * Math.PI / 180.0;
            float cos = (float)Math.Cos(rad), sin = (float)Math.Sin(rad);
            float lx = dx * cos + dy * sin, ly = -dx * sin + dy * cos;
            float hw = dc.w / 2f, hh = dc.w * dc.bmp.Height / dc.bmp.Width / 2f;
            if (Math.Abs(lx) <= hw && Math.Abs(ly) <= hh) return i;
        }
        return -1;
    }
    StickerDecal CurDecal() { return (doc.selectedDecal >= 0 && doc.selectedDecal < doc.decals.Count) ? doc.decals[doc.selectedDecal] : null; }
    public void SyncDecalUi(bool relayout)
    {
        StickerDecal d = CurDecal();
        bool hasEditor = d != null || pendingDecal != null;
        string nm = d != null ? (d.name + (d.mirror ? " · 已镜像" : "")) : (pendingDecal != null ? ("已选：" + pendingDecalName + " · 点画板放置") : "未选中");
        if (txtDecalEditorName != null) txtDecalEditorName.Set(nm);
        if (sRot != null) { sRot.Enabled = d != null; if (d != null) sRot.SetValue(d.rotDeg, false); }
        if (sDAlpha != null) { sDAlpha.Enabled = d != null; if (d != null) sDAlpha.SetValue(d.alpha, false); }
        if (txtDecalEditorName != null) txtDecalEditorName.Visible = hasEditor;
        foreach (Btn b in decalActs) if (b != null) { b.Visible = hasEditor; b.Enabled = d != null; }
        if (sRot != null) sRot.Visible = hasEditor;
        if (sDAlpha != null) sDAlpha.Visible = hasEditor;
        if (txtDecalCount != null) txtDecalCount.Set(doc.decals.Count + " 张");
        UpdateLocalDeleteBtn();
        if (relayout && uiBuilt) LayoutLeft();
    }
    void DeleteDecal()
    {
        StickerDecal d = CurDecal(); if (d == null) { SetStatus("画板上没有选中的贴花"); return; }
        doc.decals.RemoveAt(doc.selectedDecal); if (d.bmp != null) d.bmp.Dispose();
        doc.selectedDecal = doc.decals.Count > 0 ? doc.decals.Count - 1 : -1; doc.dirty = true;
        SyncDecalUi(true); AfterLayerChange();
        SetStatus("已删除画板贴花");
    }
    void DecalAction(int a)
    {
        StickerDecal d = CurDecal(); if (d == null) { SetStatus("先落一张贴花再调整"); return; }
        if (a == 0) d.w *= 1.15f; else if (a == 1) d.w /= 1.15f; else if (a == 2) d.mirror = !d.mirror;
        else if (a == 3) d.flipH = !d.flipH; else if (a == 4) d.flipV = !d.flipV;
        else if (a == 5) { d.cx = doc.W / 2f; d.cy = doc.H / 2f; }
        doc.dirty = true; if (canvas != null) canvas.Invalidate(); SyncDecalUi(false);
    }
    public void FloodFill(StickerDoc d, int sx, int sy)
    {
        int i = d.active; if (i <= 0) return;
        Bitmap bmp = d.layers[i]; int w = bmp.Width, h = bmp.Height;
        if (sx < 0 || sy < 0 || sx >= w || sy >= h) return;
        Rectangle rect = new Rectangle(0, 0, w, h);
        BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bd.Stride; byte[] buf = new byte[stride * h];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            int idx0 = sy * stride + sx * 4;
            byte b0 = buf[idx0], g0 = buf[idx0 + 1], r0 = buf[idx0 + 2], a0 = buf[idx0 + 3];
            byte nr = (byte)color.R, ng = (byte)color.G, nb = (byte)color.B, na = (byte)Math.Max(0, Math.Min(255, opacity * 2.55f));
            if (Math.Abs(r0 - nr) + Math.Abs(g0 - ng) + Math.Abs(b0 - nb) + Math.Abs(a0 - na) < 6) return;
            bool[] seen = new bool[w * h];
            Stack<int> st = new Stack<int>(); st.Push(sy * w + sx);
            while (st.Count > 0)
            {
                int p = st.Pop(); if (seen[p]) continue; seen[p] = true;
                int x = p % w, y = p / w; int idx = y * stride + x * 4;
                if (Math.Abs(buf[idx] - b0) > 42 || Math.Abs(buf[idx + 1] - g0) > 42 || Math.Abs(buf[idx + 2] - r0) > 42 || Math.Abs(buf[idx + 3] - a0) > 42) continue;
                buf[idx] = nb; buf[idx + 1] = ng; buf[idx + 2] = nr; buf[idx + 3] = na;
                if (x > 0) st.Push(p - 1); if (x < w - 1) st.Push(p + 1);
                if (y > 0) st.Push(p - w); if (y < h - 1) st.Push(p + w);
            }
            Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
        }
        finally { bmp.UnlockBits(bd); }
        d.dirty = true; AfterLayerChange();
    }
    public void BlurAt(StickerDoc d, float px, float py)
    {
        int i = d.active; if (i <= 0) return;
        int rad = Math.Max(2, (int)(brushPx * 0.5f));
        int x0 = Math.Max(0, (int)px - rad), x1 = Math.Min(d.W - 1, (int)px + rad);
        int y0 = Math.Max(0, (int)py - rad), y1 = Math.Min(d.H - 1, (int)py + rad);
        if (x1 <= x0 || y1 <= y0) return;
        Bitmap bmp = d.layers[i]; Rectangle rect = new Rectangle(0, 0, d.W, d.H);
        BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bd.Stride; byte[] src = new byte[stride * d.H], dst = new byte[stride * d.H];
            Marshal.Copy(bd.Scan0, src, 0, src.Length);
            Array.Copy(src, dst, src.Length);
            for (int y = y0; y <= y1; ++y) for (int x = x0; x <= x1; ++x)
                {
                    if ((x - px) * (x - px) + (y - py) * (y - py) > rad * rad) continue;
                    int sb = 0, sg = 0, sr = 0, sa = 0, cnt = 0;
                    for (int dy = -1; dy <= 1; ++dy) for (int dx = -1; dx <= 1; ++dx)
                        {
                            int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= d.W || ny >= d.H) continue;
                            int idx = ny * stride + nx * 4; sb += src[idx]; sg += src[idx + 1]; sr += src[idx + 2]; sa += src[idx + 3]; cnt++;
                        }
                    int o = y * stride + x * 4; dst[o] = (byte)(sb / cnt); dst[o + 1] = (byte)(sg / cnt); dst[o + 2] = (byte)(sr / cnt); dst[o + 3] = (byte)(sa / cnt);
                }
            Marshal.Copy(dst, 0, bd.Scan0, dst.Length);
        }
        finally { bmp.UnlockBits(bd); }
        d.dirty = true;
        if (canvas != null) canvas.Invalidate();
    }
    void SyncLayers()
    {
        if (txtLayerCount != null) txtLayerCount.Set(Math.Max(0, doc.layers.Count - 1) + " 涂装层");
        if (txtActiveLayer != null) txtActiveLayer.Set(doc.active >= 0 && doc.active < doc.names.Count ? doc.names[doc.active] : "涂装层");
        if (layerList == null) return;
        List<string[]> rows = new List<string[]>();
        for (int i = 0; i < doc.names.Count; ++i)
        {
            string nm = i == 0 ? doc.names[i] + "（锁定）" : doc.names[i];
            rows.Add(new string[] { nm, (i < doc.visible.Count && !doc.visible[i]) ? "0" : "1", "100%", "1", i == 0 ? "1" : "0" });
        }
        layerList.SetRows(rows, doc.active, doc.active);
    }

    // ---------------- 部位：模型 / 模板 ----------------
    Bitmap BgraToBitmap(byte[] buf, int w, int h)
    {
        Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { for (int yy = 0; yy < h; ++yy) Marshal.Copy(buf, yy * w * 4, new IntPtr(bd.Scan0.ToInt64() + (long)yy * bd.Stride), w * 4); }
        finally { b.UnlockBits(bd); }
        return b;
    }
    public void ReloadFromModel(IntPtr ctx)
    {
        RefreshLib(); SyncLayers(); UpdateZoom();
        if (parts.Count > 0) txtTplState.Set(partSourceLabel);
        if (doc.decals.Count == 0 && undo.Count == 0 && parkedDoc == null) SetStatus("贴画：透明底画布可直接画，存进贴画库后 2D/3D 可用；画皮肤点右栏「用模型原版贴图」或「导入模板文件夹」");
    }
    public void UseModelTexture()
    {
        try
        {
            IntPtr ctx = main != null ? main.CtxHandle : IntPtr.Zero;
            int n = ctx != IntPtr.Zero ? Wt.wt_slot_count(ctx) : 0;
            if (ctx == IntPtr.Zero || n <= 0) { SetStatus("先载入一个模型（拖入 GLB 或顶栏操作），再用模型原版贴图"); return; }
            List<PartInfo> list = new List<PartInfo>();
            for (int i = 0; i < n; ++i)
            {
                StringBuilder nm = new StringBuilder(160); int w = 0, h = 0;
                Wt.wt_slot_info(ctx, i, nm, 160, out w, out h);
                Wt.wt_grab_slot_bgra(ctx, i, null, 0, out w, out h);
                if (w <= 0 || h <= 0) continue;
                byte[] buf = new byte[w * h * 4];
                if (Wt.wt_grab_slot_bgra(ctx, i, buf, buf.Length, out w, out h) == 0) continue;
                Bitmap bmp = BgraToBitmap(buf, w, h);
                string sn = nm.Length > 0 ? nm.ToString() : ("部位 " + (i + 1));
                list.Add(new PartInfo { key = "m" + i + "_" + sn, name = sn, baseBmp = bmp });
            }
            if (list.Count == 0) { SetStatus("当前模型没有可读贴图"); return; }
            string mn = main != null ? main.ModelStem() : "";
            vehicleStem = mn;
            LoadParts(list, "模型原版贴图 · " + list.Count + " 个部位" + (mn != "" ? " · " + mn : ""));
            txtBaseName.Set("模型原版贴图");
            SetStatus("已用模型原版贴图铺到画板（" + list.Count + " 个部位，点「部位」切换各自画布），可直接画皮肤");
        }
        catch (Exception ex) { SetStatus("读取模型贴图失败：" + ex.Message); }
    }
    void ImportTemplateDir()
    {
        using (FolderBrowserDialog d = new FolderBrowserDialog { Description = "选择游戏里“创建涂装示例”生成的 template_xxx 文件夹" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                List<KeyValuePair<string, byte[]>> files = new List<KeyValuePair<string, byte[]>>();
                foreach (string f in Directory.GetFiles(d.SelectedPath, "*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".dds" || ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".blk")
                        files.Add(new KeyValuePair<string, byte[]>(f.Substring(d.SelectedPath.Length).TrimStart('\\', '/'), File.ReadAllBytes(f)));
                }
                ApplyTemplateFiles(files, Path.GetFileName(d.SelectedPath.TrimEnd('\\', '/')));
            }
            catch (Exception ex) { SetStatus("模板导入失败：" + ex.Message); }
        }
    }
    void ImportTemplateZip()
    {
        using (OpenFileDialog d = new OpenFileDialog { Title = "导入模板 ZIP", Filter = "ZIP 压缩包 (*.zip)|*.zip" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                List<KeyValuePair<string, byte[]>> files = new List<KeyValuePair<string, byte[]>>();
                using (ZipArchive za = ZipFile.OpenRead(d.FileName))
                {
                    foreach (ZipArchiveEntry en in za.Entries)
                    {
                        if (en.Length <= 0 || en.Length > 128L * 1024 * 1024) continue;
                        string ext = Path.GetExtension(en.FullName).ToLowerInvariant();
                        if (ext != ".dds" && ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".bmp" && ext != ".blk") continue;
                        using (Stream s = en.Open()) using (MemoryStream ms = new MemoryStream()) { s.CopyTo(ms); files.Add(new KeyValuePair<string, byte[]>(en.FullName.Replace('/', '\\'), ms.ToArray())); }
                    }
                }
                ApplyTemplateFiles(files, Path.GetFileNameWithoutExtension(d.FileName));
            }
            catch (Exception ex) { SetStatus("模板 ZIP 读取失败：" + ex.Message); }
        }
    }
    void ApplyTemplateFiles(List<KeyValuePair<string, byte[]>> files, string label)
    {
        List<PartInfo> list = new List<PartInfo>();
        string blkText = "";
        foreach (var kv in files)
        {
            string name = kv.Key, ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext == ".blk") { try { blkText = Encoding.UTF8.GetString(kv.Value); } catch { } continue; }
            try
            {
                Bitmap bmp;
                if (ext == ".dds") bmp = DecodeDds(kv.Value);
                else { using (MemoryStream ms = new MemoryStream(kv.Value)) using (Image im = Image.FromStream(ms)) bmp = new Bitmap(im); }
                if (bmp == null) continue;
                string sn = Path.GetFileNameWithoutExtension(name);
                list.Add(new PartInfo { key = name.ToLowerInvariant(), name = sn, baseBmp = bmp });
            }
            catch { }
        }
        if (list.Count == 0) { SetStatus("模板里没有找到可读贴图（.dds/.png/.jpg/.bmp）"); return; }
        templateBlkText = blkText;
        vehicleStem = label.StartsWith("template_", StringComparison.OrdinalIgnoreCase) ? label.Substring(9) : label;
        LoadParts(list, "模板 · " + label + " · " + list.Count + " 个部位");
        txtBaseName.Set("模板 · " + label);
        SetStatus("已导入模板“" + label + "”：共 " + list.Count + " 个部位贴图，点部位名切换画布（每个部位独立），可直接画并导出");
    }

    // ---------------- 导出 ----------------
    int ExportSide() { return expSizeIdx == 0 ? 1024 : expSizeIdx == 2 ? 4096 : 2048; }
    Bitmap RenderExportBitmap(int side, out int ow, out int oh)
    {
        int mw = Math.Max(1, Math.Max(doc.W, doc.H));
        float k = (float)side / mw;
        ow = Math.Max(4, (int)Math.Round(doc.W * k)); oh = Math.Max(4, (int)Math.Round(doc.H * k));
        Bitmap b = new Bitmap(ow, oh, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(doc.Composite(), new Rectangle(0, 0, ow, oh), new Rectangle(0, 0, doc.W, doc.H), GraphicsUnit.Pixel);
        }
        return b;
    }
    bool WriteDdsFile(string path)
    {
        int ow, oh;
        using (Bitmap b = RenderExportBitmap(ExportSide(), out ow, out oh))
        {
            byte[] buf = new byte[ow * oh * 4];
            BitmapData bd = b.LockBits(new Rectangle(0, 0, ow, oh), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try { for (int y = 0; y < oh; ++y) Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), buf, y * ow * 4, ow * 4); }
            finally { b.UnlockBits(bd); }
            int ok = Wt.wt_write_dds_bgra(path, buf, ow, oh, 0);
            if (ok == 0) { SetStatus("DDS 编码失败"); return false; }
        }
        return true;
    }
    string SafeName(string s, string dflt)
    {
        if (string.IsNullOrWhiteSpace(s)) s = dflt;
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Trim();
    }
    string SkinNameVal() { return SafeName(skinName, "my_skin"); }
    string ToNameVal() { string t = SafeName(toName, "body_c.dds"); if (!t.ToLowerInvariant().EndsWith(".dds")) t += ".dds"; return t; }
    string DefaultFolderName() { return SafeName(folderName, (vehicleStem != "" ? vehicleStem + " " : "") + SkinNameVal()); }
    string BuildBlkText()
    {
        string nm = SkinNameVal();
        string fr = (fromName ?? "body").Trim(); if (fr == "") fr = "body";
        string to = ToNameVal();
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("name:t=\"" + nm + "\"");
        sb.AppendLine();
        sb.AppendLine("set_tex{");
        sb.AppendLine("  from:t=\"" + fr + "*\"");
        sb.AppendLine("  to:t=\"" + to + "\"");
        sb.AppendLine("  param:t=\"camo_skin_tex\"");
        sb.AppendLine("}");
        return sb.ToString();
    }
    string BuildReadme()
    {
        return "涂装工坊桌面版导出包\r\n\r\n1. DDS 按 DXT5/DXT1 自动编码，按 to:t 文件名放进对应皮肤文件夹。\r\n2. BLK 只是模板示例：from:t / to:t / param 请按你的载具模板核对。\r\n3. 本工具不包含游戏模型、游戏贴图或游戏模板，模型和涂装只在本机生成。\r\n";
    }
    void ExportDds()
    {
        using (SaveFileDialog d = new SaveFileDialog { Title = "导出 DDS", Filter = "DDS 贴图 (*.dds)|*.dds", FileName = ToNameVal() })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            string p = d.FileName; if (!p.ToLowerInvariant().EndsWith(".dds")) p += ".dds";
            if (WriteDdsFile(p)) { SetStatus("DDS 已导出：" + Path.GetFileName(p) + "（" + ExportSide() + "）"); Info("已导出 DDS：\n" + p); }
        }
    }
    void ExportDdsBlk()
    {
        using (SaveFileDialog d = new SaveFileDialog { Title = "导出 DDS + BLK（先选 DDS 保存位置，同目录写入 BLK）", Filter = "DDS 贴图 (*.dds)|*.dds", FileName = ToNameVal() })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            string p = d.FileName; if (!p.ToLowerInvariant().EndsWith(".dds")) p += ".dds";
            if (!WriteDdsFile(p)) return;
            string blkPath = Path.Combine(Path.GetDirectoryName(p), SkinNameVal() + ".blk");
            File.WriteAllText(blkPath, BuildBlkText(), new UTF8Encoding(false));
            SetStatus("已导出 DDS + BLK：" + Path.GetFileName(p) + " / " + Path.GetFileName(blkPath));
            Info("已导出 DDS + BLK：\n" + p + "\n" + blkPath);
        }
    }
    void WritePackFiles(string dir)
    {
        Directory.CreateDirectory(dir);
        WriteDdsFile(Path.Combine(dir, ToNameVal()));
        File.WriteAllText(Path.Combine(dir, SkinNameVal() + ".blk"), BuildBlkText(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "说明.txt"), BuildReadme(), new UTF8Encoding(false));
    }
    void ExportFolder()
    {
        using (FolderBrowserDialog d = new FolderBrowserDialog { Description = "选择皮肤文件夹的上级目录（会在里面创建以「文件夹名字」命名的皮肤目录）" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                string fn = DefaultFolderName();
                string outDir = Path.Combine(d.SelectedPath, fn);
                WritePackFiles(outDir);
                SetStatus("已导出皮肤文件夹：" + outDir);
                Info("已导出皮肤文件夹：\n" + outDir + "\n\n整个文件夹放进 War Thunder\\UserSkins 即可在游戏里选择。");
            }
            catch (Exception ex) { SetStatus("导出失败：" + ex.Message); }
        }
    }
    void ExportZip()
    {
        using (SaveFileDialog d = new SaveFileDialog { Title = "导出皮肤 ZIP（备用）", Filter = "ZIP 压缩包 (*.zip)|*.zip", FileName = DefaultFolderName() + ".zip" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            string tmp = Path.Combine(Path.GetTempPath(), "wt_boardzip_" + Guid.NewGuid().ToString("N"));
            try
            {
                string fn = DefaultFolderName();
                WritePackFiles(Path.Combine(tmp, fn));
                if (File.Exists(d.FileName)) File.Delete(d.FileName);
                ZipFile.CreateFromDirectory(Path.Combine(tmp, fn), d.FileName, CompressionLevel.Optimal, false);
                SetStatus("已导出 ZIP：" + d.FileName);
                Info("已导出 ZIP：\n" + d.FileName);
            }
            catch (Exception ex) { SetStatus("导出 ZIP 失败：" + ex.Message); }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
    }
    void Info(string t) { MessageBox.Show(this, t, "涂装工坊", MessageBoxButtons.OK, MessageBoxIcon.Information); }

    // ---------------- 布局包 / 本机存档 ----------------
    void ExportLayoutPack()
    {
        using (SaveFileDialog d = new SaveFileDialog { Title = "导出 2D 布局包", Filter = "2D 布局包 (*.wtlay)|*.wtlay", FileName = DefaultFolderName() + ".wtlay" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            if (SaveBoardPack(d.FileName)) { SetStatus("已导出 2D 布局包：" + d.FileName); Info("已导出 2D 布局包：\n" + d.FileName); }
        }
    }
    void ImportLayoutPack()
    {
        using (OpenFileDialog d = new OpenFileDialog { Title = "加载布局包", Filter = "2D 布局包 (*.wtlay)|*.wtlay|所有文件 (*.*)|*.*" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            if (LoadBoardPack(d.FileName)) SetStatus("已加载布局包：" + Path.GetFileName(d.FileName));
        }
    }
    void SaveLocal()
    {
        using (SaveFileDialog d = new SaveFileDialog { Title = "保存到本机", Filter = "本机存档 (*.wtlocal)|*.wtlocal", FileName = DefaultFolderName() + ".wtlocal" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            if (SaveBoardPack(d.FileName)) { SetStatus("已保存本机存档：" + d.FileName); Info("已保存本机存档：\n" + d.FileName); }
        }
    }
    void LoadLocal()
    {
        using (OpenFileDialog d = new OpenFileDialog { Title = "打开本机存档", Filter = "本机存档 (*.wtlocal)|*.wtlocal|所有文件 (*.*)|*.*" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            if (LoadBoardPack(d.FileName)) SetStatus("已打开本机存档：" + Path.GetFileName(d.FileName));
        }
    }
    bool SaveBoardPack(string path)
    {
        try
        {
            SaveCurrentPart();
            string tmp = Path.Combine(Path.GetTempPath(), "wt_pack_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                StringBuilder meta = new StringBuilder();
                meta.AppendLine("WTBoard=1");
                meta.AppendLine("skinName=" + EscapeMeta(skinName));
                meta.AppendLine("folderName=" + EscapeMeta(folderName));
                meta.AppendLine("fromName=" + EscapeMeta(fromName));
                meta.AppendLine("toName=" + EscapeMeta(toName));
                meta.AppendLine("expSizeIdx=" + expSizeIdx);
                meta.AppendLine("vehicleStem=" + EscapeMeta(vehicleStem));
                meta.AppendLine("activePart=" + activePart);
                meta.AppendLine("boardMode=" + boardMode);
                if (parts.Count == 0)
                {
                    meta.AppendLine("partCount=1");
                    meta.AppendLine("part=0|当前画板");
                    WriteDocFiles(tmp, "p0", doc, meta);
                }
                else
                {
                    meta.AppendLine("partCount=" + parts.Count);
                    for (int i = 0; i < parts.Count; ++i)
                    {
                        PartInfo p = parts[i];
                        meta.AppendLine("part=" + i + "|" + EscapeMeta(p.name) + "|" + EscapeMeta(p.key));
                        StickerDoc dd = i == activePart ? doc : p.doc;
                        if (dd != null) WriteDocFiles(tmp, "p" + i, dd, meta);
                        else SaveBitmap(Path.Combine(tmp, "b" + i + ".png"), p.baseBmp);
                    }
                }
                File.WriteAllText(Path.Combine(tmp, "meta.txt"), meta.ToString(), new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                ZipFile.CreateFromDirectory(tmp, path, CompressionLevel.Optimal, false);
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            return true;
        }
        catch (Exception ex) { SetStatus("存档失败：" + ex.Message); return false; }
    }
    static string EscapeMeta(string s) { return (s ?? "").Replace("|", "｜").Replace("\r", " ").Replace("\n", " "); }
    static void SaveBitmap(string path, Bitmap b) { if (b != null) b.Save(path, ImageFormat.Png); }
    void WriteDocFiles(string dir, string prefix, StickerDoc d, StringBuilder meta)
    {
        meta.AppendLine("doc=" + prefix + "|" + d.W + "|" + d.H + "|" + d.active);
        for (int i = 0; i < d.layers.Count; ++i)
        {
            string fn = prefix + "_l" + i + ".png";
            d.layers[i].Save(Path.Combine(dir, fn), ImageFormat.Png);
            meta.AppendLine("layer=" + prefix + "|" + i + "|" + (i < d.visible.Count && d.visible[i] ? "1" : "0") + "|" + EscapeMeta(d.names[i]) + "|" + fn);
        }
        for (int k = 0; k < d.decals.Count; ++k)
        {
            StickerDecal dc = d.decals[k]; if (dc.bmp == null) continue;
            string fn = prefix + "_d" + k + ".png";
            dc.bmp.Save(Path.Combine(dir, fn), ImageFormat.Png);
            meta.AppendLine("decal=" + prefix + "|" + dc.cx.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + dc.cy.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + dc.w.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + dc.rotDeg.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + dc.alpha.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + (dc.flipH ? 1 : 0) + "|" + (dc.flipV ? 1 : 0) + "|" + (dc.mirror ? 1 : 0) + "|" + EscapeMeta(dc.name) + "|" + fn);
        }
    }
    bool LoadBoardPack(string path)
    {
        try
        {
            string tmp = Path.Combine(Path.GetTempPath(), "wt_packin_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                ZipFile.ExtractToDirectory(path, tmp);
                string metaPath = Path.Combine(tmp, "meta.txt");
                if (!File.Exists(metaPath)) { Info("不是有效的布局包/存档（缺少 meta.txt）"); return false; }
                string[] lines = File.ReadAllText(metaPath, Encoding.UTF8).Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                int partCount = 0, actPart = 0; string mode = "skin"; string vstem = "";
                Dictionary<string, StickerDoc> docs = new Dictionary<string, StickerDoc>();
                List<string> partNames = new List<string>(); List<string> partKeys = new List<string>();
                Dictionary<string, string[]> docMeta = new Dictionary<string, string[]>();
                foreach (string raw in lines)
                {
                    string ln = raw.TrimEnd('\r');
                    if (ln.StartsWith("skinName=")) skinName = ln.Substring(9);
                    else if (ln.StartsWith("folderName=")) folderName = ln.Substring(11);
                    else if (ln.StartsWith("fromName=")) fromName = ln.Substring(9);
                    else if (ln.StartsWith("toName=")) toName = ln.Substring(7);
                    else if (ln.StartsWith("expSizeIdx=")) int.TryParse(ln.Substring(11), out expSizeIdx);
                    else if (ln.StartsWith("vehicleStem=")) vstem = ln.Substring(12);
                    else if (ln.StartsWith("activePart=")) int.TryParse(ln.Substring(11), out actPart);
                    else if (ln.StartsWith("boardMode=")) mode = ln.Substring(10);
                    else if (ln.StartsWith("partCount=")) int.TryParse(ln.Substring(10), out partCount);
                    else if (ln.StartsWith("part="))
                    {
                        string[] sp = ln.Substring(5).Split('|');
                        if (sp.Length >= 2) { partNames.Add(sp[1]); partKeys.Add(sp.Length > 2 ? sp[2] : sp[1]); }
                    }
                    else if (ln.StartsWith("doc=")) { string[] sp = ln.Substring(4).Split('|'); if (sp.Length >= 4) docMeta[sp[0]] = sp; }
                }
                // 先建空文档（尺寸来自 doc=）
                foreach (var kv in docMeta)
                {
                    StickerDoc d = new StickerDoc();
                    d.W = int.Parse(kv.Value[1]); d.H = int.Parse(kv.Value[2]); d.active = int.Parse(kv.Value[3]);
                    docs[kv.Key] = d;
                }
                foreach (string raw in lines)
                {
                    string ln = raw.TrimEnd('\r');
                    if (ln.StartsWith("layer="))
                    {
                        string[] sp = ln.Substring(6).Split('|');
                        if (sp.Length < 5) continue;
                        StickerDoc d; if (!docs.TryGetValue(sp[0], out d)) continue;
                        int lid = int.Parse(sp[1]);
                        while (d.layers.Count <= lid) { d.layers.Add(new Bitmap(d.W, d.H, PixelFormat.Format32bppArgb)); d.names.Add("涂装 " + d.layers.Count); d.visible.Add(true); }
                        string fp = Path.Combine(tmp, sp[4]);
                        if (File.Exists(fp)) { using (Bitmap lb = new Bitmap(fp)) { using (Graphics g = Graphics.FromImage(d.layers[lid])) { g.CompositingMode = CompositingMode.SourceCopy; g.Clear(Color.Transparent); g.DrawImage(lb, 0, 0, d.W, d.H); } } }
                        d.visible[lid] = sp[2] == "1"; d.names[lid] = sp[3]; d.dirty = true;
                    }
                    else if (ln.StartsWith("decal="))
                    {
                        string body = ln.Substring(6);
                        string[] sp = body.Split('|');
                        if (sp.Length < 11) continue;
                        StickerDoc d; if (!docs.TryGetValue(sp[0], out d)) continue;
                        string fp = Path.Combine(tmp, sp[sp.Length - 1]);
                        if (!File.Exists(fp)) continue;
                        Bitmap db; using (FileStream fs = new FileStream(fp, FileMode.Open, FileAccess.Read)) using (Image im = Image.FromStream(fs)) db = new Bitmap(im);
                        var inv = System.Globalization.CultureInfo.InvariantCulture;
                        StickerDecal dc = new StickerDecal { bmp = db, cx = float.Parse(sp[1], inv), cy = float.Parse(sp[2], inv), w = float.Parse(sp[3], inv), rotDeg = float.Parse(sp[4], inv), alpha = float.Parse(sp[5], inv), flipH = sp[6] == "1", flipV = sp[7] == "1", mirror = sp[8] == "1", name = sp[9] };
                        d.decals.Add(dc); d.selectedDecal = d.decals.Count - 1; d.dirty = true;
                    }
                }
                List<PartInfo> list = new List<PartInfo>();
                int n = Math.Max(1, Math.Max(partCount, partNames.Count));
                for (int i = 0; i < n; ++i)
                {
                    PartInfo p = new PartInfo();
                    p.name = i < partNames.Count ? partNames[i] : "当前画板";
                    p.key = i < partKeys.Count ? partKeys[i] : ("p" + i);
                    StickerDoc dd; docs.TryGetValue("p" + i, out dd);
                    if (dd != null)
                    {
                        if (dd.layers.Count == 0) continue;
                        p.doc = dd; p.baseBmp = dd.layers[0].Clone(new Rectangle(0, 0, dd.W, dd.H), PixelFormat.Format32bppArgb);
                    }
                    else
                    {
                        string bp = Path.Combine(tmp, "b" + i + ".png");
                        if (!File.Exists(bp)) continue;
                        using (FileStream fs = new FileStream(bp, FileMode.Open, FileAccess.Read)) using (Image im = Image.FromStream(fs)) p.baseBmp = new Bitmap(im);
                    }
                    list.Add(p);
                }
                if (list.Count == 0) { Info("布局包里没有可加载的画板"); return false; }
                ClearParts();
                parts = list; activePart = -1; vehicleStem = vstem;
                RebuildPartButtons();
                int idx = Math.Max(0, Math.Min(parts.Count - 1, actPart));
                activePart = idx;
                StickerDoc nd = parts[idx].doc != null ? parts[idx].doc.Clone() : new StickerDoc();
                if (parts[idx].doc == null) nd.InitWithImage(parts[idx].baseBmp);
                StickerDoc old = doc; doc = nd; if (canvas != null) canvas.doc = doc;
                try { old.DisposeAll(); } catch { }
                ClearUndo();
                if (mode == "sticker") { if (parkedDoc != null) parkedDoc.DisposeAll(); parkedDoc = doc.Clone(); boardMode = "sticker"; } else boardMode = "skin";
                if (btnBackSkin != null) btnBackSkin.Visible = parkedDoc != null;
                if (txtStickerState != null) txtStickerState.Set(boardMode == "sticker" ? "贴画" : "皮肤画板");
                if (tbSkin != null) tbSkin.Text = skinName;
                if (tbFolder != null) tbFolder.Text = folderName;
                if (tbFrom != null) tbFrom.Text = fromName;
                if (tbTo != null) tbTo.Text = toName;
                if (cbExpSize != null) cbExpSize.SelectedIndex = Math.Max(0, Math.Min(2, expSizeIdx));
                partSourceLabel = "布局包 · " + Path.GetFileNameWithoutExtension(path);
                if (txtTplState != null) txtTplState.Set(partSourceLabel);
                if (txtDocInfo != null) txtDocInfo.Set(doc.W + " × " + doc.H);
                UpdatePartButtonStates(); SyncLayers(); SyncDecalUi(true); UpdateZoom(); LayoutRight();
                if (canvas != null) { canvas.ResetView(); canvas.Invalidate(); }
                return true;
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
        catch (Exception ex) { SetStatus("加载失败：" + ex.Message); Info("加载失败：" + ex.Message); return false; }
    }

    // ---------------- DDS 解码 ----------------
    public static Bitmap DecodeDds(byte[] d)
    {
        if (d == null || d.Length < 128 || d[0] != 'D' || d[1] != 'D' || d[2] != 'S' || d[3] != ' ') return null;
        int h = BitConverter.ToInt32(d, 12), w = BitConverter.ToInt32(d, 16);
        if (w <= 0 || h <= 0 || w > 16384 || h > 16384) return null;
        int pfFlags = BitConverter.ToInt32(d, 80);
        int rgbBitCount = BitConverter.ToInt32(d, 88);
        int rMask = BitConverter.ToInt32(d, 92), gMask = BitConverter.ToInt32(d, 96), bMask = BitConverter.ToInt32(d, 100), aMask = BitConverter.ToInt32(d, 104);
        if ((pfFlags & 0x4) != 0) return DecodeBc(d, 128, w, h, Encoding.ASCII.GetString(d, 84, 4));
        if (rgbBitCount != 32 && rgbBitCount != 24) return null;
        int bpp = rgbBitCount / 8;
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < h; ++y)
            {
                int so = 128 + y * w * bpp;
                if (so + w * bpp > d.Length) break;
                long rowPtr = bd.Scan0.ToInt64() + (long)y * bd.Stride;
                for (int x = 0; x < w; ++x)
                {
                    int o = so + x * bpp;
                    byte bb = d[o], gg = d[o + 1], rr = d[o + 2], aa = bpp == 4 ? d[o + 3] : (byte)255;
                    if (bpp == 4 && aMask != 0 && aMask != -16777216)
                    {
                        int v = BitConverter.ToInt32(d, o);
                        rr = (byte)(((v & rMask) >> ShiftOf(rMask)) & 255); gg = (byte)(((v & gMask) >> ShiftOf(gMask)) & 255); bb = (byte)(((v & bMask) >> ShiftOf(bMask)) & 255); aa = (byte)(((v & aMask) >> ShiftOf(aMask)) & 255);
                    }
                    int ro = x * 4;
                    Marshal.WriteByte(new IntPtr(rowPtr + ro), bb); Marshal.WriteByte(new IntPtr(rowPtr + ro + 1), gg);
                    Marshal.WriteByte(new IntPtr(rowPtr + ro + 2), rr); Marshal.WriteByte(new IntPtr(rowPtr + ro + 3), aa);
                }
            }
        }
        finally { bmp.UnlockBits(bd); }
        return bmp;
    }
    static int ShiftOf(int mask) { int s = 0; while (s < 31 && ((mask >> s) & 1) == 0) ++s; return s; }
    static Bitmap DecodeBc(byte[] d, int off, int w, int h, string cc)
    {
        bool dxt5 = cc == "DXT5" || cc == "BC3" || cc == "DXT4";
        bool dxt1 = cc == "DXT1" || cc == "BC1";
        if (!dxt5 && !dxt1) return null;
        int bw = (w + 3) / 4, bh = (h + 3) / 4;
        int blockSize = dxt5 ? 16 : 8;
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int by = 0; by < bh; ++by)
                for (int bx = 0; bx < bw; ++bx)
                {
                    int bo = off + (by * bw + bx) * blockSize;
                    if (bo + blockSize > d.Length) continue;
                    byte[] alpha = new byte[16]; for (int i = 0; i < 16; ++i) alpha[i] = 255;
                    int co = bo;
                    if (dxt5)
                    {
                        int a0 = d[bo], a1 = d[bo + 1];
                        byte[] ap = new byte[8]; ap[0] = (byte)a0; ap[1] = (byte)a1;
                        if (a0 > a1) for (int k = 2; k < 8; ++k) ap[k] = (byte)(((8 - k) * a0 + (k - 1) * a1) / 7);
                        else { for (int k = 2; k < 6; ++k) ap[k] = (byte)(((6 - k) * a0 + (k - 1) * a1) / 5); ap[6] = 0; ap[7] = 255; }
                        ulong bits = 0; for (int k = 0; k < 6; ++k) bits |= ((ulong)d[bo + 2 + k]) << (8 * k);
                        for (int i = 0; i < 16; ++i) alpha[i] = ap[(bits >> (3 * i)) & 7];
                        co = bo + 8;
                    }
                    int c0 = d[co] | (d[co + 1] << 8), c1 = d[co + 2] | (d[co + 3] << 8);
                    int r0 = ((c0 >> 11) & 31) * 255 / 31, g0 = ((c0 >> 5) & 63) * 255 / 63, b0 = (c0 & 31) * 255 / 31;
                    int r1 = ((c1 >> 11) & 31) * 255 / 31, g1 = ((c1 >> 5) & 63) * 255 / 63, b1 = (c1 & 31) * 255 / 31;
                    int[] pr = new int[4], pg = new int[4], pb = new int[4], pa = new int[4];
                    pr[0] = r0; pg[0] = g0; pb[0] = b0; pa[0] = 255;
                    pr[1] = r1; pg[1] = g1; pb[1] = b1; pa[1] = 255;
                    if (c0 > c1 || !dxt1)
                    {
                        pr[2] = (2 * r0 + r1) / 3; pg[2] = (2 * g0 + g1) / 3; pb[2] = (2 * b0 + b1) / 3; pa[2] = 255;
                        pr[3] = (r0 + 2 * r1) / 3; pg[3] = (g0 + 2 * g1) / 3; pb[3] = (b0 + 2 * b1) / 3; pa[3] = 255;
                    }
                    else
                    {
                        pr[2] = (r0 + r1) / 2; pg[2] = (g0 + g1) / 2; pb[2] = (b0 + b1) / 2; pa[2] = 255;
                        pr[3] = pg[3] = pb[3] = 0; pa[3] = 0;
                    }
                    uint bits4 = BitConverter.ToUInt32(d, co + 4);
                    for (int i = 0; i < 16; ++i)
                    {
                        int px = bx * 4 + (i & 3), py = by * 4 + (i >> 2);
                        if (px >= w || py >= h) continue;
                        int idx = (int)((bits4 >> (2 * i)) & 3);
                        byte aa = dxt5 ? alpha[i] : (byte)pa[idx];
                        long ro = bd.Scan0.ToInt64() + (long)py * bd.Stride + px * 4;
                        Marshal.WriteByte(new IntPtr(ro), (byte)pb[idx]); Marshal.WriteByte(new IntPtr(ro + 1), (byte)pg[idx]);
                        Marshal.WriteByte(new IntPtr(ro + 2), (byte)pr[idx]); Marshal.WriteByte(new IntPtr(ro + 3), aa);
                    }
                }
        }
        finally { bmp.UnlockBits(bd); }
        return bmp;
    }

    // ---------------- 布局 ----------------
    public void UpdateZoom()
    {
        if (txtZoom != null && canvas != null) txtZoom.Set(canvas.zoom <= 1.01f ? "适应" : (int)(canvas.zoom * 100) + "%");
        if (txtDocInfo != null) txtDocInfo.Set(doc.W + " × " + doc.H);
    }
    public void LayoutNow()
    {
        if (!uiBuilt || leftCard == null) return;
        int W = Width, H = Height; if (W < 50 || H < 50) return;
        if (W == lastW && H == lastH) return; lastW = W; lastH = H;
        int pad = Th.S(10), gap = Th.S(10);
        int lw = Th.S(300), rw = Th.S(292);
        leftCard.SetBounds(pad, pad, lw, H - pad * 2);
        rightCard.SetBounds(W - pad - rw, pad, rw, H - pad * 2);
        centerCard.SetBounds(pad + lw + gap, pad, W - pad * 2 - lw - rw - gap * 2, H - pad * 2);
        leftScroll.SetBounds(Th.S(1), Th.S(1), leftCard.Width - Th.S(2), leftCard.Height - Th.S(2));
        rightScroll.SetBounds(Th.S(1), Th.S(1), rightCard.Width - Th.S(2), rightCard.Height - Th.S(2));
        DarkenScroll(leftScroll); DarkenScroll(rightScroll);
        LayoutLeft(); LayoutCenter(); LayoutRight();
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutNow(); }
    void HeadRow(Txt title, Txt mini, int ix, ref int y, int iw)
    {
        int h24 = Th.S(22);
        if (title != null) title.SetBounds(ix, y, iw, h24);
        if (mini != null) mini.SetBounds(ix + iw / 2, y, iw - iw / 2, h24);
        y += h24 + Th.S(2);
    }
    void Hint(Control p, Txt hint, int ix, ref int y, int iw)
    {
        if (hint == null) return;
        int hh = Th.S(28);
        hint.SetBounds(ix, y, iw, hh); y += hh + Th.S(6);
    }
    void LayoutLeft()
    {
        if (leftScroll == null) return;
        int iw = leftCard.Width - Th.S(34); if (iw < Th.S(120)) iw = Th.S(120);
        int ix = Th.S(10), y = Th.S(6);
        int h24 = Th.S(24), h26 = Th.S(26), h30 = Th.S(30), g2 = Th.S(3), g4 = Th.S(5), g6 = Th.S(8);
        int bw = (iw - g6) / 2;
        HeadRow(FindTxt(leftScroll, "贴画"), txtStickerState, ix, ref y, iw);
        int lw2 = Th.S(74);
        if (txtNameLbl != null) txtNameLbl.SetBounds(ix, y, lw2, h26);
        tbName.SetBounds(ix + lw2, y, iw - lw2, h26); y += h26 + g2;
        if (txtCanvasLbl != null) txtCanvasLbl.SetBounds(ix, y, lw2, h26);
        cbSize.SetBounds(ix + lw2, y, iw - lw2, h26); y += h26 + g4;
        SetBound(leftScroll, "新建贴画", ix, y, bw, h30); SetBound(leftScroll, "存进贴画库", ix + bw + g6, y, bw, h30); y += h30 + g4;
        btnBackSkin.SetBounds(ix, y, iw, h26); if (btnBackSkin.Visible) y += h26 + g4;
        Hint(leftScroll, txtStickerHint, ix, ref y, iw);

        HeadRow(FindTxt(leftScroll, "底图"), txtBaseName, ix, ref y, iw);
        SetBound(leftScroll, "导入底图", ix, y, bw, h26); SetBound(leftScroll, "重置", ix + bw + g6, y, bw, h26); y += h26 + g4;
        Hint(leftScroll, txtBaseHint, ix, ref y, iw);

        HeadRow(FindTxt(leftScroll, "工具"), txtActiveLayer, ix, ref y, iw);
        int tw = (iw - g2 * 3) / 4;
        for (int i = 0; i < toolBtns.Length; ++i) { int r = i / 4, c = i % 4; toolBtns[i].SetBounds(ix + c * (tw + g2), y + r * (h24 + g2), tw, h24); }
        y += 3 * (h24 + g2) + g2;
        if (textRow != null && textRow.Visible)
        {
            textRow.SetBounds(ix, y, iw, h26 * 2 + g2);
            tbText.SetBounds(0, 0, iw, h26);
            sFont.SetBounds(0, h26 + g2, iw, h26);
            y += h26 * 2 + g2 + g4;
        }
        swColor.SetBounds(ix, y + Th.S(3), Th.S(44), Th.S(22));
        sBrush.SetBounds(ix + Th.S(50), y, iw - Th.S(50), h26); y += h26 + g2;
        cbBrushUnit.SetBounds(ix, y, iw, h26); y += h26 + g2;
        sAlpha.SetBounds(ix, y, iw, h26); y += h26 + g2;
        sSmooth.SetBounds(ix, y, iw, h26); y += h26 + g4;
        SetBound(leftScroll, "撤销", ix, y, bw, h26); SetBound(leftScroll, "清空当前层", ix + bw + g6, y, bw, h26); y += h26 + g4;
        Hint(leftScroll, txtToolHint, ix, ref y, iw);

        HeadRow(FindTxt(leftScroll, "数位板"), txtPenDevice, ix, ref y, iw);
        chkPenPressure.SetBounds(ix, y, iw, h24); y += h24 + g2;
        if (txtCurveLbl != null) txtCurveLbl.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(17);
        cbPenCurve.SetBounds(ix, y, iw, h26); y += h26 + g2;
        sPenMin.SetBounds(ix, y, iw, h26); y += h26 + g2;
        chkPenAlpha.SetBounds(ix, y, iw, h24); y += h24 + g2;
        chkPenEraser.SetBounds(ix, y, iw, h24); y += h24 + g2;
        chkPenIgnore.SetBounds(ix, y, iw, h24); y += h24 + g4;
        int testH = Th.S(72);
        btnPenClear.SetBounds(ix + iw - Th.S(52), y, Th.S(52), Th.S(20));
        Txt testHead = FindTxt(leftScroll, "在下面试笔"); if (testHead != null) testHead.SetBounds(ix, y, iw - Th.S(56), Th.S(20));
        y += Th.S(22);
        penTest.SetBounds(ix, y, iw, testH); y += testH + g2;
        if (txtPenStatus != null) { txtPenStatus.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(18); }
        if (txtPenStatus2 != null) { txtPenStatus2.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(30) + g6; }

        HeadRow(FindTxt(leftScroll, "贴花"), txtDecalCount, ix, ref y, iw);
        SetBound(leftScroll, "导入贴花", ix, y, bw, h30); SetBound(leftScroll, "删除画板贴花", ix + bw + g6, y, bw, h30); y += h30 + g4;
        SetBound(leftScroll, "预设贴画 · 20", ix, y, iw, h26); y += h26 + g4;
        int gridH = Th.S(196);
        libGrid.SetBounds(ix, y, iw, gridH); y += gridH + g4;
        btnDelLocal.SetBounds(ix, y, iw, h26); y += h26 + g4;
        bool hasEditor = txtDecalEditorName != null && txtDecalEditorName.Visible;
        if (hasEditor)
        {
            txtDecalEditorName.SetBounds(ix, y, iw, Th.S(18)); y += Th.S(18) + g2;
            int aw = (iw - g2 * 5) / 6;
            for (int i = 0; i < 6; ++i) decalActs[i].SetBounds(ix + i * (aw + g2), y, aw, h24);
            y += h24 + g2;
            sRot.SetBounds(ix, y, iw, h26); y += h26 + g2;
            sDAlpha.SetBounds(ix, y, iw, h26); y += h26 + g4;
        }

        HeadRow(FindTxt(leftScroll, "图层"), txtLayerCount, ix, ref y, iw);
        int listH = Th.S(104);
        layerList.SetBounds(ix, y, iw, listH); y += listH + g4;
        btnAddLayer.SetBounds(ix, y, iw, h26); y += h26 + g4;
        Txt layerHint = FindTxt(leftScroll, "底图锁定；涂装层可叠加。最多 4 个涂装层。");
        if (layerHint != null) { layerHint.SetBounds(ix, y, iw, Th.S(18)); y += Th.S(18); }
        y += Th.S(16);
        leftScroll.AutoScrollMinSize = new Size(0, y);
    }
    Txt FindTxt(Control p, string text)
    {
        foreach (Control c in p.Controls) { Txt t = c as Txt; if (t != null && t.Text == text) return t; }
        return null;
    }
    void SetBound(Control p, string text, int x, int y, int w, int h)
    {
        foreach (Control c in p.Controls) { Btn b = c as Btn; if (b != null && b.Text == text) { b.SetBounds(x, y, w, h); return; } }
    }
    Btn FindBtn(Control p, string t) { foreach (Control c in p.Controls) { Btn b = c as Btn; if (b != null && b.Text == t) return b; } return null; }
    void LayoutCenter()
    {
        int cw = centerCard.Width, ch = centerCard.Height;
        txtStatus.SetBounds(Th.S(30), Th.S(8), cw - Th.S(310), Th.S(22));
        int zx = cw - Th.S(160);
        Btn bm = FindBtn(centerCard, "−"); if (bm != null) bm.SetBounds(zx, Th.S(8), Th.S(24), Th.S(22));
        txtZoom.SetBounds(zx + Th.S(26), Th.S(8), Th.S(46), Th.S(22));
        Btn bp = FindBtn(centerCard, "+"); if (bp != null) bp.SetBounds(zx + Th.S(74), Th.S(8), Th.S(24), Th.S(22));
        Btn bf = FindBtn(centerCard, "适应"); if (bf != null) bf.SetBounds(zx + Th.S(102), Th.S(8), Th.S(52), Th.S(22));
        txtDocInfo.SetBounds(zx - Th.S(120), Th.S(8), Th.S(112), Th.S(22));
        int foot = Th.S(20), top = Th.S(34);
        canvas.SetBounds(Th.S(1), top, cw - Th.S(2), ch - top - foot);
        txtFoot.SetBounds(Th.S(12), ch - foot, cw - Th.S(24), foot);
    }
    void LayoutRight()
    {
        if (rightScroll == null) return;
        int iw = rightCard.Width - Th.S(34); if (iw < Th.S(120)) iw = Th.S(120);
        int ix = Th.S(10), y = Th.S(6);
        int h24 = Th.S(24), h26 = Th.S(26), h30 = Th.S(30), g2 = Th.S(3), g4 = Th.S(5), g6 = Th.S(8);
        int bw = (iw - g6) / 2;
        Txt t1 = FindTxt(rightScroll, "底图与部位"); if (t1 != null) t1.SetBounds(ix, y, iw, h24);
        if (txtTplState != null) txtTplState.SetBounds(ix, y + h24, iw, Th.S(16));
        y += h24 + Th.S(16) + g2;
        btnUseModel.SetBounds(ix, y, iw, h30); y += h30 + g4;
        SetBound(rightScroll, "导入模板文件夹", ix, y, bw, h26); SetBound(rightScroll, "导入模板 ZIP", ix + bw + g6, y, bw, h26); y += h26 + g4;
        if (slotPanel != null)
        {
            int n = partBtns.Count;
            int sw2 = (iw - g4) / 2;
            int rows = (n + 1) / 2;
            int shH = rows > 0 ? rows * (Th.S(24) + g2) : 0;
            slotPanel.SetBounds(ix, y, iw, shH);
            for (int i = 0; i < n; ++i) partBtns[i].SetBounds((i % 2) * (sw2 + g4), (i / 2) * (Th.S(24) + g2), sw2, Th.S(24));
            y += shH + (n > 0 ? g4 : 0);
        }
        Txt tplHint = FindTxt(rightScroll, "用模型原版贴图或模板贴图；每个部位一张独立画布。");
        if (tplHint != null) { tplHint.SetBounds(ix, y, iw, Th.S(40)); y += Th.S(40) + g6; }
        Txt t2 = FindTxt(rightScroll, "导出设置"); if (t2 != null) t2.SetBounds(ix, y, iw, h24); y += h24 + g2;
        txtVehicleBadge.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(26) + g2;
        if (txtSizeLbl != null) txtSizeLbl.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(17);
        cbExpSize.SetBounds(ix, y, iw, h26); y += h26 + g2;
        if (txtSkinLbl != null) txtSkinLbl.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(17);
        tbSkin.SetBounds(ix, y, iw, h26); y += h26 + g2;
        if (txtFolderLbl != null) txtFolderLbl.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(17);
        tbFolder.SetBounds(ix, y, iw, h26); y += h26 + g2;
        int fw = (iw - g6) / 2;
        if (txtFromLbl != null) txtFromLbl.SetBounds(ix, y, fw, Th.S(16)); if (txtToLbl != null) txtToLbl.SetBounds(ix + fw + g6, y, fw, Th.S(16)); y += Th.S(17);
        tbFrom.SetBounds(ix, y, fw, h26); tbTo.SetBounds(ix + fw + g6, y, fw, h26); y += h26 + g4;
        SetBound(rightScroll, "导出 DDS", ix, y, bw, h30); SetBound(rightScroll, "导出 DDS + BLK", ix + bw + g6, y, bw, h30); y += h30 + g4;
        SetBound(rightScroll, "导出文件夹", ix, y, bw, h30); SetBound(rightScroll, "导出 ZIP（备用）", ix + bw + g6, y, bw, h30); y += h30 + g4;
        Txt exHint = FindTxt(rightScroll, "导出文件夹 = .blk + .dds，直接放进 UserSkins。");
        if (exHint != null) { exHint.SetBounds(ix, y, iw, Th.S(40)); y += Th.S(40) + g6; }
        Txt t3 = FindTxt(rightScroll, "2D 布局包"); if (t3 != null) t3.SetBounds(ix, y, iw, h24); y += h24 + g2;
        SetBound(rightScroll, "导出 2D 布局包", ix, y, bw, h26); SetBound(rightScroll, "加载布局包", ix + bw + g6, y, bw, h26); y += h26 + g4;
        Txt lh = FindTxt(rightScroll, "保存底图/涂装层/贴花/各部位；无需 GLB 即可继续画。");
        if (lh != null) { lh.SetBounds(ix, y, iw, Th.S(40)); y += Th.S(40) + g6; }
        Txt t4 = FindTxt(rightScroll, "本机存档"); if (t4 != null) t4.SetBounds(ix, y, iw, h24); y += h24 + g2;
        SetBound(rightScroll, "保存到本机", ix, y, bw, h26); SetBound(rightScroll, "打开本机存档", ix + bw + g6, y, bw, h26); y += h26 + g4;
        Txt sh = FindTxt(rightScroll, "保存或打开电脑上的 .wtlocal 存档文件。");
        if (sh != null) { sh.SetBounds(ix, y, iw, Th.S(20)); y += Th.S(20); }
        y += Th.S(16);
        rightScroll.AutoScrollMinSize = new Size(0, y);
    }

    public string SelfTest()
    {
        StringBuilder sb = new StringBuilder();
        try
        {
            doc.InitNew(512, 512);
            color = Color.FromArgb(255, 0, 0); opacity = 100; brushPx = 60; fontSize = 80; textValue = "TEST";
            using (Graphics g = Graphics.FromImage(doc.layers[doc.active])) using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, 100, 100, 80, 80);
            doc.dirty = true;
            Bitmap c0 = doc.Composite(); { Color px = c0.GetPixel(140, 140); sb.Append("paint=" + (px.R > 200 && px.G < 60 ? 1 : 0)); }
            int before = doc.decals.Count;
            LoadDecalFromFile(MainForm.EnsurePresetDecal(0), true);
            PlaceDecal(doc, 300, 300);
            sb.Append(" decal=" + (doc.decals.Count == before + 1 ? 1 : 0));
            sb.Append(" pend=" + (pendingDecal == null ? 1 : 0));
            try { StampText(doc, 250, 200); sb.Append(" text=1"); } catch (Exception ex1) { sb.Append(" textERR=" + ex1.Message.Replace(' ', '_')); }
            try { Bitmap c1 = doc.Composite(); { Color px = c1.GetPixel(300, 300); sb.Append(" compose=" + (px.A > 0 ? 1 : 0)); } } catch (Exception ex2) { sb.Append(" composeERR=" + ex2.Message.Replace(' ', '_')); }
            FloodFill(doc, 5, 5);
            sb.Append(" fill=1");
            PushUndo(CloneActive()); DoUndo();
            sb.Append(" undo=1");
            string ddsPath = Path.Combine(libDir, "_selftest_board.dds");
            bool ddsOk = WriteDdsFile(ddsPath) && File.Exists(ddsPath);
            sb.Append(" dds=" + (ddsOk ? 1 : 0));
            if (ddsOk)
            {
                try
                {
                    using (Bitmap back = DecodeDds(File.ReadAllBytes(ddsPath))) sb.Append(" ddsdec=" + (back != null && back.Width == 2048 ? 1 : 0));
                }
                catch { sb.Append(" ddsdec=0"); }
                try { File.Delete(ddsPath); } catch { }
            }
            string packPath = Path.Combine(libDir, "_selftest_pack.wtlocal");
            try { bool okSave = SaveBoardPack(packPath); sb.Append(" pack=" + (okSave && File.Exists(packPath) ? 1 : 0)); if (File.Exists(packPath)) File.Delete(packPath); } catch { sb.Append(" pack=0"); }
            stickerName = "_selftest_sticker"; if (tbName != null) tbName.Text = "_selftest_sticker";
            SaveToLibrary();
            sb.Append(" lib=" + (File.Exists(Path.Combine(libDir, "_selftest_sticker.png")) ? 1 : 0));
            try { File.Delete(Path.Combine(libDir, "_selftest_sticker.png")); } catch { }
            doc.InitNew(512, 512); RefreshLib();
            try
            {
                IntPtr hctx = main != null ? main.CtxHandle : IntPtr.Zero;
                if (hctx != IntPtr.Zero && Wt.wt_slot_count(hctx) > 0)
                {
                    UseModelTexture();
                    sb.Append(" modeltex=" + (parts.Count > 0 ? 1 : 0));
                    if (parts.Count > 1) { int oldP = activePart; SwitchPart(parts.Count - 1); sb.Append(" part=" + (activePart == parts.Count - 1 && activePart != oldP && doc.layers.Count >= 1 ? 1 : 0)); }
                    ClearParts();
                    StickerDoc nd = new StickerDoc(); nd.InitNew(512, 512); StickerDoc od = doc; doc = nd; if (canvas != null) canvas.doc = doc; try { od.DisposeAll(); } catch { }
                }
                else sb.Append(" modeltex=skip");
            }
            catch (Exception ex3) { sb.Append(" modeltexERR=" + ex3.Message.Replace(' ', '_')); }
        }
        catch (Exception ex) { sb.Append(" err=" + ex.Message); }
        return sb.ToString();
    }

    // ===== v24：Agent 全功能桥接（board.* 动作） =====
    public void UndoPublic() { DoUndo(); }
    public void SyncLayersPublic() { SyncLayers(); }
    public void SyncDecalUiPublic() { SyncDecalUi(true); }
    public void RefreshCanvas() { if (canvas != null) canvas.Invalidate(); }
    public void PushUndoPublic(Bitmap layer) { PushUndo(layer); }
    public void SetColorPublic(Color c) { color = c; if (swColor != null) { swColor.Color = c; swColor.Invalidate(); } if (penTest != null) { penTest.Color = c; penTest.Invalidate(); } }
    public SliderRow sBrushPublic() { return sBrush; }
    public int StickerLibCount { get { return libItems.Count; } }
    public void ResetDocPublic(int w, int h)
    {
        doc.InitNew(w, h);
        ClearUndo();
        if (canvas != null) { canvas.doc = doc; canvas.ResetView(); }
        SyncLayers(); RefreshCanvas();
    }
    public bool DocToScreenPublic(float px, float py, out float sx, out float sy)
    {
        sx = sy = 0; if (canvas == null) return false;
        RectangleF r = canvas.ImageRect(); if (r.Width <= 0) return false;
        sx = r.X + px / Math.Max(1, doc.W) * r.Width; sy = r.Y + py / Math.Max(1, doc.H) * r.Height;
        return true;
    }
    public bool ScreenToDocPublic(float sx, float sy, out float px, out float py)
    {
        px = py = 0; if (canvas == null) return false;
        RectangleF r = canvas.ImageRect(); if (r.Width <= 0) return false;
        px = (sx - r.X) / r.Width * doc.W; py = (sy - r.Y) / r.Height * doc.H;
        return true;
    }
    public Bitmap RenderExportPublic(int side, out int ow, out int oh) { return RenderExportBitmap(side, out ow, out oh); }
    public string DefaultFolderNamePublic() { return DefaultFolderName(); }
    public string BuildBlkTextPublic() { return BuildBlkText(); }
    public Color ColorPublic() { return color; }
    public string ColorHexPublic() { Color c = color; return "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2"); }
    public int OpacityPublic() { return opacity; }
    public int FontSizePublic() { return fontSize; }
    public string TextPublic() { return textValue ?? ""; }
    public float BrushPxPublic() { return brushPx; }
    public string ToolPublic() { return tool ?? "brush"; }
    public void SetBrushPxPublic(float v) { brushPx = v; if (sBrush != null) sBrush.SetValue((float)Math.Min(v, 400), true); }
    public void SetOpacityPublic(int v) { opacity = Math.Max(1, Math.Min(100, v)); }
    public void SetFontSizePublic(int v) { fontSize = Math.Max(8, Math.Min(800, v)); }
    public void SetTextPublic(string t) { textValue = t ?? ""; }
}
}
