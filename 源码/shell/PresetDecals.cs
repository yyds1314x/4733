// 战雷涂装工坊 · 预设贴画库（v18 完整移植 perf141 js/preset-decals.js 的 46 个矢量预设 + 自定义文字贴花）
// 全部用 GDI+ 在 512×512 透明画布上实时绘制，不依赖外部图片或网络。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace WtNative2
{
    public class PresetDef
    {
        public string Id, Name, Cat, Tags;
        public Action<Graphics> Draw;
    }

    public static class PresetLibrary
    {
        public const int S = 512;
        static readonly Color CRed = Color.FromArgb(0xc6, 0x28, 0x28);
        static readonly Color CDeepRed = Color.FromArgb(0x9e, 0x1b, 0x1b);
        static readonly Color CWhite = Color.FromArgb(0xf2, 0xf2, 0xf2);
        static readonly Color CBlack = Color.FromArgb(0x12, 0x12, 0x12);
        static readonly Color CYellow = Color.FromArgb(0xf2, 0xc9, 0x4c);
        static readonly Color CBlue = Color.FromArgb(0x1e, 0x4f, 0x9c);
        static readonly Color CGreen = Color.FromArgb(0x2e, 0x7d, 0x32);

        public static readonly List<PresetDef> Defs = BuildDefs();

        static string CacheDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "wt_preset_decals_v2");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }

        static string SafeFile(string id)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in id) sb.Append(char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_');
            return sb.ToString();
        }

        public static string Ensure(int index)
        {
            if (index < 0 || index >= Defs.Count) return "";
            PresetDef d = Defs[index];
            string path = Path.Combine(CacheDir(), SafeFile(d.Id) + ".png");
            if (File.Exists(path)) return path;
            RenderTo(d.Draw, path);
            return path;
        }

        public static string EnsureById(string id)
        {
            for (int i = 0; i < Defs.Count; ++i) if (Defs[i].Id == id) return Ensure(i);
            return "";
        }

        public static string EnsureCustom(string text, Color color)
        {
            string clean = (text ?? "").Trim();
            if (clean.Length > 12) clean = clean.Substring(0, 12);
            if (clean.Length == 0) return "";
            string key = "custom_" + Hash(clean + "|" + color.ToArgb());
            string path = Path.Combine(CacheDir(), key + ".png");
            RenderTo(g => StencilText(g, clean, color, CBlack, 420, 410), path);
            return path;
        }

        static int Hash(string s)
        {
            unchecked
            {
                int h = 7;
                foreach (char ch in s) h = h * 31 + ch;
                return Math.Abs(h);
            }
        }

        static void RenderTo(Action<Graphics> draw, string path)
        {
            using (Bitmap bmp = new Bitmap(S, S, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.Transparent);
                    draw(g);
                }
                string tmp = path + ".tmp";
                bmp.Save(tmp, ImageFormat.Png);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
        }

        // ---------------- 基础绘制工具 ----------------
        static GraphicsPath StarPath(float cx, float cy, float outer, float inner, int points = 5, double rot = -Math.PI / 2)
        {
            GraphicsPath p = new GraphicsPath();
            PointF[] pts = new PointF[points * 2];
            for (int i = 0; i < points * 2; ++i)
            {
                float r = (i % 2 == 0) ? outer : inner;
                double a = rot + i * Math.PI / points;
                pts[i] = new PointF(cx + (float)Math.Cos(a) * r, cy + (float)Math.Sin(a) * r);
            }
            p.AddPolygon(pts);
            return p;
        }

        static void FillShape(Graphics g, GraphicsPath p, Color? fill, Color? stroke = null, float lw = 0)
        {
            if (fill.HasValue) using (SolidBrush b = new SolidBrush(fill.Value)) g.FillPath(b, p);
            if (stroke.HasValue && lw > 0)
            {
                using (Pen pen = new Pen(stroke.Value, lw) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, p);
            }
        }

        static void FillPoly(Graphics g, Color fill, Color? stroke, float lw, params float[] xy)
        {
            PointF[] pts = new PointF[xy.Length / 2];
            for (int i = 0; i < pts.Length; ++i) pts[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddPolygon(pts);
                FillShape(g, p, fill, stroke, lw);
            }
        }

        static void Circle(Graphics g, float cx, float cy, float r, Color? fill, Color? stroke = null, float lw = 0)
        {
            if (fill.HasValue) using (SolidBrush b = new SolidBrush(fill.Value)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
            if (stroke.HasValue && lw > 0)
                using (Pen pen = new Pen(stroke.Value, lw)) g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
        }

        static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            float rr = Math.Min(r, Math.Min(w / 2, h / 2));
            GraphicsPath p = new GraphicsPath();
            if (rr <= 0.01f) { p.AddRectangle(new RectangleF(x, y, w, h)); return p; }
            float d = rr * 2;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static bool HasCjk(string s)
        {
            foreach (char ch in s) if (ch >= 0x2e80) return true;
            return false;
        }

        static FontFamily PickFamily(Graphics g, string text)
        {
            string[] names = HasCjk(text)
                ? new[] { "Microsoft YaHei", "SimHei", "Arial Black", "Arial" }
                : new[] { "Arial Black", "Impact", "Arial" };
            foreach (string n in names)
            {
                try
                {
                    FontFamily ff = new FontFamily(n);
                    return ff;
                }
                catch { }
            }
            return new FontFamily(GenericFontFamilies.SansSerif);
        }

        static void DrawTextCentered(Graphics g, string text, float em, Color color, Color? outline, float outlineW, PointF center)
        {
            using (FontFamily ff = PickFamily(g, text))
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddString(text, ff, (int)FontStyle.Bold, em, new PointF(0, 0), StringFormat.GenericTypographic);
                RectangleF bb = gp.GetBounds();
                using (Matrix m = new Matrix())
                {
                    m.Translate(center.X - (bb.Left + bb.Width / 2f), center.Y - (bb.Top + bb.Height / 2f));
                    gp.Transform(m);
                }
                if (outline.HasValue && outlineW > 0)
                    using (Pen pen = new Pen(outline.Value, outlineW) { LineJoin = LineJoin.Round }) g.DrawPath(pen, gp);
                using (SolidBrush b = new SolidBrush(color)) g.FillPath(b, gp);
            }
        }

        // label：圆角底板 + 描边 + 自动缩字号文字（对应原版 label()）
        static void Label(Graphics g, string text, Color? fill = null, Color? color = null, Color? border = null, float w = 400, float h = 150, float fs = 64)
        {
            Color f = fill ?? CBlack, c = color ?? CYellow, br = border ?? CYellow;
            using (GraphicsPath p = RoundRect((S - w) / 2f, (S - h) / 2f, w, h, 18))
            {
                using (SolidBrush b = new SolidBrush(f)) g.FillPath(b, p);
                using (Pen pen = new Pen(br, 10) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
            }
            float size = fs;
            using (FontFamily ff = PickFamily(g, text))
            {
                while (size > 24)
                {
                    using (GraphicsPath tp = new GraphicsPath())
                    {
                        tp.AddString(text, ff, (int)FontStyle.Bold, size, new PointF(0, 0), StringFormat.GenericTypographic);
                        if (tp.GetBounds().Width <= w - 42) break;
                    }
                    size -= 4;
                }
                DrawTextCentered(g, text, size, c, null, 0, new PointF(S / 2f, S / 2f + 2));
            }
        }

        // stencilText：文字 + 描边 + 两条横向漏喷断口（对应原版 stencilText()）
        // 先画进独立透明层，再把断口横带 alpha 清零（等价 canvas destination-out），最后叠回目标画布。
        static void StencilText(Graphics g, string text, Color color, Color? outline = null, float maxW = 400, float maxH = 400, bool cut = true)
        {
            float size = maxH;
            using (Bitmap layer = new Bitmap(S, S, PixelFormat.Format32bppArgb))
            {
                using (Graphics lg = Graphics.FromImage(layer))
                {
                    lg.SmoothingMode = SmoothingMode.AntiAlias;
                    lg.TextRenderingHint = TextRenderingHint.AntiAlias;
                    lg.Clear(Color.Transparent);
                    using (FontFamily ff = PickFamily(lg, text))
                    {
                        while (size > 28)
                        {
                            using (GraphicsPath tp = new GraphicsPath())
                            {
                                tp.AddString(text, ff, (int)FontStyle.Bold, size, new PointF(0, 0), StringFormat.GenericTypographic);
                                if (tp.GetBounds().Width <= maxW) break;
                            }
                            size -= 4;
                        }
                        float outlineW = Math.Max(8f, size * 0.1f);
                        DrawTextCentered(lg, text, size, color, outline, outlineW, new PointF(S / 2f, S / 2f + 2));
                        if (cut)
                        {
                            float tw;
                            using (GraphicsPath tp = new GraphicsPath())
                            {
                                tp.AddString(text, ff, (int)FontStyle.Bold, size, new PointF(0, 0), StringFormat.GenericTypographic);
                                tw = Math.Min(maxW, tp.GetBounds().Width);
                            }
                            float x0 = S / 2f - tw / 2f - 8, ww = tw + 16;
                            CutAlphaBand(layer, x0, S / 2f - size * 0.18f, ww, Math.Max(5f, size * 0.045f));
                            CutAlphaBand(layer, x0, S / 2f + size * 0.16f, ww, Math.Max(5f, size * 0.045f));
                        }
                    }
                }
                g.DrawImageUnscaled(layer, 0, 0);
            }
        }

        // 把位图指定横带内的像素清成全透明（模拟 canvas destination-out 断口）
        static void CutAlphaBand(Bitmap bmp, float fx, float fy, float fw, float fh)
        {
            int x0 = Math.Max(0, (int)Math.Floor(fx)), x1 = Math.Min(S, (int)Math.Ceiling(fx + fw));
            int y0 = Math.Max(0, (int)Math.Floor(fy)), y1 = Math.Min(S, (int)Math.Ceiling(fy + fh));
            if (x1 <= x0 || y1 <= y0) return;
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, S, S), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[(x1 - x0) * 4];
                for (int y = y0; y < y1; ++y)
                {
                    IntPtr p = IntPtr.Add(bd.Scan0, y * bd.Stride + x0 * 4);
                    System.Runtime.InteropServices.Marshal.Copy(p, row, 0, row.Length);
                    Array.Clear(row, 0, row.Length);
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, p, row.Length);
                }
            }
            finally { bmp.UnlockBits(bd); }
        }

        static void DrawTank(Graphics g, float cx, float cy, float scale, Color color)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy); g.ScaleTransform(scale, scale);
            using (SolidBrush b = new SolidBrush(color))
            {
                using (GraphicsPath p = RoundRect(-72, -10, 144, 34, 8)) g.FillPath(b, p);
                using (GraphicsPath p = RoundRect(-38, -34, 72, 26, 7)) g.FillPath(b, p);
                g.FillRectangle(b, 54, -24, 76, 10);
            }
            Circle(g, -44, 28, 20, color); Circle(g, 0, 28, 20, color); Circle(g, 44, 28, 20, color);
            g.Restore(st);
        }

        static void DrawPlane(Graphics g, float cx, float cy, float scale, Color color)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy); g.ScaleTransform(scale, scale);
            using (SolidBrush b = new SolidBrush(color))
            {
                FillPoly(g, color, null, 0, -80, 0, 80, 0, 48, 14, -42, 14);
                FillPoly(g, color, null, 0, -4, 0, -48, -56, -20, -56, 18, 0);
                FillPoly(g, color, null, 0, -4, 0, -48, 56, -20, 56, 18, 0);
                FillPoly(g, color, null, 0, -62, 0, -92, -28, -78, -28, -40, 0);
            }
            g.Restore(st);
        }

        static List<PresetDef> BuildDefs()
        {
            var list = new List<PresetDef>();
            Action<string, string, string, string, Action<Graphics>> add = (id, name, cat, tags, draw) =>
                list.Add(new PresetDef { Id = id, Name = name, Cat = cat, Tags = tags, Draw = draw });

            // ---- 标识（9）----
            add("mark_red_star", "红星", "标识", "红星 star red 五角星", g =>
            {
                using (GraphicsPath p = StarPath(256, 256, 188, 76)) FillShape(g, p, CRed, CWhite, 12);
            });
            add("mark_white_star", "白星", "标识", "白星 star white 五角星", g =>
            {
                using (GraphicsPath p = StarPath(256, 256, 188, 76)) FillShape(g, p, CWhite, CBlack, 12);
            });
            add("mark_roundel", "蓝白红圆环", "标识", "圆环 roundel 空军 机徽", g =>
            {
                Circle(g, 256, 256, 190, CBlue);
                Circle(g, 256, 256, 132, CWhite);
                Circle(g, 256, 256, 72, CRed);
            });
            add("mark_us_star", "蓝底白星", "标识", "美军 白星 蓝底 us star", g =>
            {
                Circle(g, 256, 256, 190, CBlue, CWhite, 10);
                using (GraphicsPath p = StarPath(256, 256, 158, 62)) FillShape(g, p, CWhite);
            });
            add("mark_cross", "黑白十字", "标识", "十字 cross 铁十字 balkenkreuz", g =>
            {
                using (SolidBrush w = new SolidBrush(CWhite)) { g.FillRectangle(w, 86, 208, 340, 96); g.FillRectangle(w, 208, 86, 96, 340); }
                using (SolidBrush k = new SolidBrush(CBlack)) { g.FillRectangle(k, 121, 226, 270, 60); g.FillRectangle(k, 226, 121, 60, 270); }
            });
            add("mark_triangle", "黄色三角", "标识", "三角 triangle warning 黄色", g =>
            {
                FillPoly(g, CYellow, CBlack, 14, 256, 58, 474, 430, 38, 430);
                DrawTextCentered(g, "!", 150, CBlack, null, 0, new PointF(256, 330));
            });
            add("mark_diamond", "白色菱形", "标识", "菱形 diamond 白色", g =>
                FillPoly(g, CWhite, CBlack, 12, 256, 48, 454, 256, 256, 464, 58, 256));
            add("mark_stripes", "红白斜条", "标识", "斜条 stripes 红白 警示", g =>
            {
                GraphicsState st = g.Save();
                using (GraphicsPath clip = new GraphicsPath())
                {
                    clip.AddRectangle(new RectangleF(80, 80, 352, 352));
                    g.SetClip(clip, CombineMode.Intersect);
                }
                g.TranslateTransform(256, 256);
                g.RotateTransform(-45f);
                for (int i = -8; i < 10; ++i)
                {
                    using (SolidBrush b = new SolidBrush((i % 2 == 0) ? CRed : CWhite))
                        g.FillRectangle(b, -360, i * 62, 720, 62);
                }
                g.Restore(st);
            });
            add("mark_checker", "黑白棋盘", "标识", "棋盘 checker 黑白", g =>
            {
                float x0 = 86, y0 = 86, cell = 42.5f;
                for (int y = 0; y < 8; ++y)
                    for (int x = 0; x < 8; ++x)
                        using (SolidBrush b = new SolidBrush(((x + y) % 2 != 0) ? CBlack : CWhite))
                            g.FillRectangle(b, x0 + x * cell, y0 + y * cell, cell + 1, cell + 1);
            });

            // ---- 数字 0-9（10）----
            for (int n = 0; n <= 9; ++n)
            {
                string ch = n.ToString();
                add("num_" + n, "数字 " + n, "数字", "数字 number 编号 " + n,
                    g => StencilText(g, ch, CWhite, CBlack, 340, 410));
            }

            // ---- 字母 A-H（8）----
            foreach (char c in "ABCDEFGH")
            {
                char ch = c;
                add("letter_" + ch, "字母 " + ch, "字母", "字母 letter 编号 " + ch,
                    g => StencilText(g, ch.ToString(), CWhite, CBlack, 330, 410));
            }

            // ---- 警示（7）----
            add("warn_no_step", "NO STEP", "警示", "no step 禁止踩踏 英文 警示", g => Label(g, "NO STEP", null, null, null, 420, 150, 66));
            add("warn_no_step_cn", "严禁踩踏", "警示", "严禁踩踏 中文 警示", g => Label(g, "严禁踩踏", null, null, null, 410, 150, 74));
            add("warn_danger", "DANGER", "警示", "danger 危险 红色 警示", g => Label(g, "DANGER", CRed, CWhite, CWhite, 420, 150, 64));
            add("warn_high_voltage", "高压危险", "警示", "高压 电 high voltage 危险", g =>
            {
                FillPoly(g, CYellow, CBlack, 14, 256, 52, 478, 440, 34, 440);
                FillPoly(g, CBlack, null, 0, 284, 138, 198, 290, 258, 290, 220, 390, 326, 238, 264, 238);
            });
            add("warn_lift", "吊装点", "警示", "吊装 lift 箭头 hoist", g =>
            {
                Label(g, "LIFT", null, null, null, 410, 140, 66);
                FillPoly(g, CYellow, null, 0, 256, 92, 310, 158, 276, 158, 276, 190, 236, 190, 236, 158, 202, 158);
            });
            add("warn_ground", "接地", "警示", "接地 ground 电气 符号", g =>
            {
                using (Pen pen = new Pen(CWhite, 18) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, 256, 90, 256, 280);
                    g.DrawLine(pen, 140, 280, 372, 280);
                    g.DrawLine(pen, 176, 334, 336, 334);
                    g.DrawLine(pen, 214, 388, 298, 388);
                }
            });
            add("warn_fire", "火焰警告", "警示", "火焰 fire 易燃 警告", g =>
            {
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddBezier(256, 56, 340, 150, 382, 208, 356, 300);
                    p.AddBezier(356, 300, 336, 372, 296, 432, 256, 456);
                    p.AddBezier(256, 456, 216, 432, 176, 372, 156, 300);
                    p.AddBezier(156, 300, 130, 208, 172, 150, 256, 56);
                    p.CloseFigure();
                    FillShape(g, p, CRed, CYellow, 12);
                }
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddBezier(256, 224, 304, 280, 304, 332, 256, 376);
                    p.AddBezier(256, 376, 208, 332, 208, 280, 256, 224);
                    p.CloseFigure();
                    FillShape(g, p, CYellow);
                }
            });

            // ---- 战术（12）----
            add("tac_kill_tank", "坦克击杀标", "战术", "击杀 kill 坦克 tank 战绩", g =>
            {
                DrawTank(g, 138, 260, 0.62f, CWhite); DrawTank(g, 256, 260, 0.62f, CWhite); DrawTank(g, 374, 260, 0.62f, CWhite);
            });
            add("tac_kill_air", "飞机击杀标", "战术", "击杀 kill 飞机 plane 战绩", g =>
            {
                DrawPlane(g, 138, 260, 0.55f, CWhite); DrawPlane(g, 256, 260, 0.55f, CWhite); DrawPlane(g, 374, 260, 0.55f, CWhite);
            });
            add("tac_bomb", "炸弹标", "战术", "炸弹 bomb 投弹 战绩", g =>
            {
                GraphicsState st = g.Save();
                g.TranslateTransform(256, 250);
                using (SolidBrush w = new SolidBrush(CWhite))
                {
                    g.FillEllipse(w, -64, -130, 128, 300);
                    FillPoly(g, CWhite, null, 0, -44, -100, 0, -168, 44, -100);
                }
                g.Restore(st);
                using (Pen pen = new Pen(CBlack, 12))
                    for (int i = 0; i < 3; ++i) g.DrawLine(pen, 180, 300 + i * 26, 332, 300 + i * 26);
            });
            add("tac_parachute", "伞兵标", "战术", "伞兵 parachute 空降", g =>
            {
                using (SolidBrush w = new SolidBrush(CWhite))
                {
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddArc(106, 60, 300, 300, 180, 180);
                        p.CloseFigure();
                        g.FillPath(w, p);
                    }
                }
                using (Pen pen = new Pen(CWhite, 10) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    foreach (float x in new float[] { 120, 190, 256, 322, 392 }) g.DrawLine(pen, x, 210, 256, 390);
                using (SolidBrush y = new SolidBrush(CYellow)) g.FillRectangle(y, 220, 372, 72, 58);
            });
            add("tac_anchor", "锚", "战术", "锚 anchor 海军", g =>
            {
                using (Pen pen = new Pen(CWhite, 26) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawEllipse(pen, 256 - 44, 128 - 44, 88, 88);
                    g.DrawLine(pen, 256, 172, 256, 390);
                    g.DrawLine(pen, 160, 220, 352, 220);
                    g.DrawArc(pen, 256 - 128, 300 - 128, 256, 256, 0.18f * 180f, 0.64f * 180f);
                }
            });
            add("tac_prop", "螺旋桨", "战术", "螺旋桨 propeller 飞机", g =>
            {
                GraphicsState st = g.Save();
                g.TranslateTransform(256, 256);
                using (SolidBrush w = new SolidBrush(CWhite))
                    for (int i = 0; i < 3; ++i)
                    {
                        g.RotateTransform(120f);
                        g.FillEllipse(w, -34, -150 - 120, 68, 240);
                    }
                g.Restore(st);
                Circle(g, 256, 256, 44, CYellow, CBlack, 10);
            });
            add("tac_crosshair", "准星", "战术", "准星 crosshair 瞄准", g =>
            {
                using (Pen pen = new Pen(CWhite, 12))
                {
                    g.DrawEllipse(pen, 256 - 136, 256 - 136, 272, 272);
                    g.DrawEllipse(pen, 256 - 52, 256 - 52, 104, 104);
                    g.DrawLine(pen, 256, 64, 256, 144); g.DrawLine(pen, 256, 368, 256, 448);
                    g.DrawLine(pen, 64, 256, 144, 256); g.DrawLine(pen, 368, 256, 448, 256);
                }
                Circle(g, 256, 256, 10, CRed);
            });
            add("tac_arrow", "箭头", "战术", "箭头 arrow 方向", g =>
                FillPoly(g, CYellow, CBlack, 12, 420, 256, 196, 96, 196, 196, 76, 196, 76, 316, 196, 316, 196, 416));
            add("tac_shark_eyes", "鲨鱼眼", "战术", "鲨鱼眼 shark eyes 机头", g =>
            {
                GraphicsState st = g.Save();
                g.TranslateTransform(256, 256);
                foreach (int flip in new int[] { -1, 1 })
                {
                    GraphicsState s2 = g.Save();
                    g.ScaleTransform(flip, 1);
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddBezier(-190, -20, -116.67f, -86.67f, -53.33f, -91.33f, 0, -34);
                        p.AddBezier(0, -34, -60, 15.33f, -130, -60, -190, -20);
                        p.CloseFigure();
                        using (SolidBrush w = new SolidBrush(CWhite)) g.FillPath(w, p);
                    }
                    DrawRotEllipse(g, -92, -36, 26, 44, -0.3, CRed);
                    DrawRotEllipse(g, -92, -36, 12, 26, -0.3, CBlack);
                    g.Restore(s2);
                }
                g.Restore(st);
            });
            add("tac_shark_mouth", "鲨鱼嘴", "战术", "鲨鱼嘴 shark mouth 牙齿", g =>
            {
                GraphicsState st = g.Save();
                g.TranslateTransform(256, 256);
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddBezier(-210, -40, -70, 40, 70, 40, 210, -40);
                    p.AddBezier(210, -40, 70, 113.33f, -70, 113.33f, -210, -40);
                    p.CloseFigure();
                    using (SolidBrush r = new SolidBrush(CRed)) g.FillPath(r, p);
                }
                using (SolidBrush w = new SolidBrush(CWhite))
                    for (int i = -4; i <= 4; ++i)
                    {
                        float x = i * 44;
                        PointF[] tri = { new PointF(x - 18, 24), new PointF(x, 92), new PointF(x + 18, 24) };
                        g.FillPolygon(w, tri);
                    }
                g.Restore(st);
            });
            add("tac_claw", "爪痕", "战术", "爪痕 claw 抓痕", g =>
            {
                using (Pen pen = new Pen(CRed, 26) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    for (int i = -1; i <= 1; ++i)
                    {
                        using (GraphicsPath p = new GraphicsPath())
                        {
                            p.AddBezier(150 + i * 80, 80, 196.67f + i * 80, 186.67f, 196.67f + i * 80, 304, 150 + i * 80, 432);
                            g.DrawPath(pen, p);
                        }
                    }
            });
            return list;
        }

        static void DrawRotEllipse(Graphics g, float cx, float cy, float rx, float ry, double rad, Color c)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddEllipse(-rx, -ry, rx * 2, ry * 2);
                using (Matrix m = new Matrix())
                {
                    m.Rotate((float)(rad * 180.0 / Math.PI));
                    m.Translate(cx, cy, MatrixOrder.Append);
                    p.Transform(m);
                }
                using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
            }
        }
    }

    // 2D 贴画页共用的贴花库选择器：46 预设 + 搜索/分类/随机 + 自定义文字颜色 + 本地贴花
    public static class DecalLibPicker
    {
        public class Picked { public string Path, Name; public bool Local; }
        class Item { public string Name, Cat, Tags, Path, Key; public bool Local; }

        public static Picked Pick(IWin32Window owner, string localDir, Color defaultTextColor)
        {
            Picked result = null;
            using (Form f = new Form())
            {
                f.Text = "贴花库 · 预设贴画 / 自定义文字 / 我的贴花（双击应用）";
                f.BackColor = Th.Panel; f.ForeColor = Th.Text; f.Font = Th.FBase;
                f.ClientSize = new Size(Th.S(780), Th.S(560));
                f.StartPosition = FormStartPosition.CenterParent; f.MinimizeBox = false; f.MaximizeBox = false;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                Color inpBg = Th.Rgb(0x0d, 0x10, 0x15);
                Label l1 = new Label { Text = "搜索", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true, Location = new Point(Th.S(14), Th.S(18)) }; f.Controls.Add(l1);
                TextBox tbSearch = new TextBox { BackColor = inpBg, ForeColor = Th.Text, BorderStyle = BorderStyle.FixedSingle, Font = Th.FSmall };
                tbSearch.SetBounds(Th.S(56), Th.S(14), Th.S(190), Th.S(26)); f.Controls.Add(tbSearch);
                Label l2 = new Label { Text = "分类", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true, Location = new Point(Th.S(258), Th.S(18)) }; f.Controls.Add(l2);
                ComboBox cbCat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = inpBg, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, Font = Th.FSmall };
                cbCat.Items.AddRange(new object[] { "全部", "标识", "数字", "字母", "警示", "战术", "自定义", "本地" });
                cbCat.SelectedIndex = 0; cbCat.SetBounds(Th.S(300), Th.S(13), Th.S(110), Th.S(26)); f.Controls.Add(cbCat);
                Button btnRandom = new Button { Text = "随机一张", BackColor = Th.Panel2, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, Font = Th.FSmall };
                btnRandom.FlatAppearance.BorderSize = 0; btnRandom.SetBounds(Th.S(422), Th.S(12), Th.S(92), Th.S(28)); f.Controls.Add(btnRandom);
                Label lblCount = new Label { ForeColor = Th.Dim, Font = Th.FSmall, TextAlign = ContentAlignment.MiddleRight };
                lblCount.SetBounds(Th.S(522), Th.S(16), Th.S(244), Th.S(20)); f.Controls.Add(lblCount);

                ImageList il = new ImageList { ImageSize = new Size(Th.S(102), Th.S(102)), ColorDepth = ColorDepth.Depth32Bit };
                ListView lv = new ListView { BackColor = Th.Panel2, ForeColor = Th.Text, BorderStyle = BorderStyle.None, View = View.LargeIcon, LargeImageList = il, MultiSelect = false };
                lv.SetBounds(Th.S(12), Th.S(50), Th.S(756), Th.S(392)); f.Controls.Add(lv);

                List<Item> all = new List<Item>();
                int seq = 0;
                Action<Item> add = it =>
                {
                    it.Key = "k" + (seq++); all.Add(it);
                    try
                    {
                        using (Bitmap src = new Bitmap(it.Path))
                        using (Bitmap sq = new Bitmap(Th.S(102), Th.S(102), PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(sq))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.Clear(Color.Transparent);
                                float k = Math.Min((float)Th.S(102) / src.Width, (float)Th.S(102) / src.Height);
                                int w = Math.Max(1, (int)(src.Width * k)), h = Math.Max(1, (int)(src.Height * k));
                                g.DrawImage(src, (Th.S(102) - w) / 2, (Th.S(102) - h) / 2, w, h);
                            }
                            il.Images.Add(it.Key, sq);
                        }
                    }
                    catch { }
                };
                for (int i = 0; i < PresetLibrary.Defs.Count; ++i)
                {
                    PresetDef d = PresetLibrary.Defs[i];
                    string p = PresetLibrary.Ensure(i);
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) add(new Item { Name = d.Name, Cat = d.Cat, Tags = d.Tags, Path = p });
                }
                try
                {
                    if (Directory.Exists(localDir))
                        foreach (string sp in Directory.GetFiles(localDir, "*.png"))
                        {
                            string sn = Path.GetFileNameWithoutExtension(sp);
                            if (sn.StartsWith("_")) continue;
                            if (all.Exists(x => string.Equals(x.Path, sp, StringComparison.OrdinalIgnoreCase))) continue;
                            add(new Item { Name = sn + " · 本地", Cat = "本地", Tags = "本地 我的贴花 " + sn, Path = sp, Local = true });
                        }
                }
                catch { }

                Action refresh = () =>
                {
                    string q = (tbSearch.Text ?? "").Trim().ToLowerInvariant();
                    string cat = cbCat.SelectedItem as string ?? "全部";
                    lv.BeginUpdate(); lv.Items.Clear(); int cnt = 0;
                    foreach (Item it in all)
                    {
                        if (cat != "全部" && it.Cat != cat) continue;
                        if (q.Length > 0 && (it.Name + " " + it.Cat + " " + it.Tags).ToLowerInvariant().IndexOf(q, StringComparison.Ordinal) < 0) continue;
                        lv.Items.Add(new ListViewItem(it.Name, it.Key) { Tag = it });
                        ++cnt;
                    }
                    lv.EndUpdate();
                    lblCount.Text = "显示 " + cnt + " / 共 " + all.Count + " 张（内置预设 " + PresetLibrary.Defs.Count + "）";
                };
                tbSearch.TextChanged += (s, e) => refresh();
                cbCat.SelectedIndexChanged += (s, e) => refresh();
                refresh();

                Label lc = new Label { Text = "自定义文字（最多 12 字）", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true, Location = new Point(Th.S(14), Th.S(456)) }; f.Controls.Add(lc);
                TextBox tbText = new TextBox { BackColor = inpBg, ForeColor = Th.Text, BorderStyle = BorderStyle.FixedSingle, Font = Th.FSmall, MaxLength = 12 };
                tbText.SetBounds(Th.S(180), Th.S(452), Th.S(150), Th.S(26)); f.Controls.Add(tbText);
                Color textColor = defaultTextColor;
                Button btnColor = new Button { Text = "文字颜色…", BackColor = textColor, ForeColor = (textColor.R + textColor.G + textColor.B > 360) ? Th.Rgb(0x18, 0x18, 0x18) : Color.White, FlatStyle = FlatStyle.Flat, Font = Th.FSmall };
                btnColor.FlatAppearance.BorderSize = 0; btnColor.SetBounds(Th.S(338), Th.S(451), Th.S(88), Th.S(28)); f.Controls.Add(btnColor);
                Button btnGen = new Button { Text = "生成文字贴花", BackColor = Th.Panel2, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, Font = Th.FSmall };
                btnGen.FlatAppearance.BorderSize = 0; btnGen.SetBounds(Th.S(434), Th.S(451), Th.S(108), Th.S(28)); f.Controls.Add(btnGen);
                Label lh = new Label { Text = "白字黑描边、带两条漏喷断口；生成后选中再点「用此贴花」", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true, Location = new Point(Th.S(550), Th.S(456)) }; f.Controls.Add(lh);
                btnColor.Click += (s, e) =>
                {
                    using (ColorDialog cd = new ColorDialog { Color = textColor, FullOpen = true })
                        if (cd.ShowDialog(f) == DialogResult.OK)
                        {
                            textColor = cd.Color; btnColor.BackColor = textColor;
                            btnColor.ForeColor = (textColor.R + textColor.G + textColor.B > 360) ? Th.Rgb(0x18, 0x18, 0x18) : Color.White;
                        }
                };
                btnGen.Click += (s, e) =>
                {
                    string t = (tbText.Text ?? "").Trim();
                    if (t.Length == 0) { MessageBox.Show(f, "先写要生成的文字（最多 12 个字）。", "自定义文字贴花", MessageBoxButtons.OK, MessageBoxIcon.Information); tbText.Focus(); return; }
                    string p = PresetLibrary.EnsureCustom(t, textColor);
                    if (string.IsNullOrEmpty(p)) return;
                    Item it = new Item { Name = "自定义 · " + t, Cat = "自定义", Tags = "自定义 文字 " + t, Path = p };
                    add(it); tbSearch.Text = ""; cbCat.SelectedItem = "自定义"; refresh();
                    foreach (ListViewItem row in lv.Items) if (row.Tag == it) { row.Selected = true; row.EnsureVisible(); break; }
                };
                btnRandom.Click += (s, e) =>
                {
                    if (lv.Items.Count == 0) return;
                    int idx = new Random(Guid.NewGuid().GetHashCode()).Next(lv.Items.Count);
                    lv.Items[idx].Selected = true; lv.Items[idx].EnsureVisible(); lv.Focus();
                };
                Button ok = new Button { Text = "用此贴花", BackColor = Th.Accent, ForeColor = Th.Rgb(0x1a, 0x0b, 0x00), FlatStyle = FlatStyle.Flat };
                ok.FlatAppearance.BorderSize = 0; ok.SetBounds(Th.S(12), Th.S(500), Th.S(130), Th.S(36)); f.Controls.Add(ok);
                Button cancel = new Button { Text = "关闭", BackColor = Th.Panel2, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
                cancel.FlatAppearance.BorderSize = 0; cancel.SetBounds(Th.S(152), Th.S(500), Th.S(90), Th.S(36)); f.Controls.Add(cancel);
                Label lt = new Label { Text = "选中后双击或点「用此贴花」；右侧面板的「删除画板贴花」只删本地保存的贴花", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true, Location = new Point(Th.S(256), Th.S(510)) }; f.Controls.Add(lt);
                f.AcceptButton = ok; f.CancelButton = cancel;
                ok.Click += (s, e) =>
                {
                    if (lv.SelectedItems.Count == 0) return;
                    Item it = lv.SelectedItems[0].Tag as Item; if (it == null) return;
                    result = new Picked { Path = it.Path, Name = it.Name, Local = it.Local };
                    f.DialogResult = DialogResult.OK; f.Close();
                };
                lv.DoubleClick += (s, e) => ok.PerformClick();
                f.ShowDialog(owner);
            }
            return result;
        }
    }
}