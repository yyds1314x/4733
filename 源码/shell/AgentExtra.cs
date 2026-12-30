// 战雷涂装工坊 · 桌面原生版 v26：Agent 全功能兼容层（对齐网页版 perf141 的 142 个动作 + 贴图修改/验证/UV 岛查询 4 个新动作）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

namespace WtNative2
{
    // ---------------- 轻量 JSON 解析/序列化 ----------------
    static class JX
    {
        public static object Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            int i = 0;
            object v = ParseVal(s, ref i);
            return v;
        }
        public static Dictionary<string, object> ParseObj(string s)
        {
            object v = Parse(s);
            return v as Dictionary<string, object>;
        }
        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        static object ParseVal(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{')
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                i++; Ws(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (i < s.Length)
                {
                    Ws(s, ref i);
                    if (i >= s.Length || s[i] != '"') break;
                    string k = ParseStr(s, ref i);
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    object val = ParseVal(s, ref i);
                    d[k] = val;
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; break; }
                    break;
                }
                return d;
            }
            if (c == '[')
            {
                List<object> a = new List<object>();
                i++; Ws(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (i < s.Length)
                {
                    object val = ParseVal(s, ref i);
                    a.Add(val);
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; break; }
                    break;
                }
                return a;
            }
            if (c == '"') return ParseStr(s, ref i);
            if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int st = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
            if (i == st) { i++; return null; }
            double dv; double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out dv);
            return dv;
        }
        static string ParseStr(string s, ref int i)
        {
            StringBuilder sb = new StringBuilder();
            i++; // skip quote
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'b') sb.Append('\b');
                    else if (e == 'f') sb.Append('\f');
                    else if (e == 'u' && i + 4 <= s.Length)
                    {
                        int cp; int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out cp);
                        sb.Append((char)cp); i += 4;
                    }
                    else sb.Append(e);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
        public static void Write(StringBuilder sb, object o)
        {
            if (o == null) { sb.Append("null"); return; }
            if (o is string) { WriteStr(sb, (string)o); return; }
            if (o is bool) { sb.Append(((bool)o) ? "true" : "false"); return; }
            if (o is double) { sb.Append(((double)o).ToString("0.######", CultureInfo.InvariantCulture)); return; }
            if (o is float) { sb.Append(((float)o).ToString("0.######", CultureInfo.InvariantCulture)); return; }
            if (o is int) { sb.Append(((int)o).ToString(CultureInfo.InvariantCulture)); return; }
            if (o is long) { sb.Append(((long)o).ToString(CultureInfo.InvariantCulture)); return; }
            if (o is Dictionary<string, object>)
            {
                sb.Append('{'); bool first = true;
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)o)
                {
                    if (!first) sb.Append(','); first = false;
                    WriteStr(sb, kv.Key); sb.Append(':'); Write(sb, kv.Value);
                }
                sb.Append('}'); return;
            }
            if (o is List<object>)
            {
                sb.Append('['); bool first = true;
                foreach (object it in (List<object>)o) { if (!first) sb.Append(','); first = false; Write(sb, it); }
                sb.Append(']'); return;
            }
            if (o is IEnumerable<object>)
            {
                sb.Append('['); bool first = true;
                foreach (object it in (IEnumerable<object>)o) { if (!first) sb.Append(','); first = false; Write(sb, it); }
                sb.Append(']'); return;
            }
            WriteStr(sb, o.ToString());
        }
        public static void WriteStr(StringBuilder sb, string s)
        {
            sb.Append('"');
            if (s != null) foreach (char c in s)
                {
                    if (c == '"') sb.Append("\\\"");
                    else if (c == '\\') sb.Append("\\\\");
                    else if (c == '\n') sb.Append("\\n");
                    else if (c == '\r') sb.Append("\\r");
                    else if (c == '\t') sb.Append("\\t");
                    else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                }
            sb.Append('"');
        }
        public static string ToStr(object o) { StringBuilder sb = new StringBuilder(); Write(sb, o); return sb.ToString(); }
    }

    static partial class Wt
    {
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_camera(IntPtr ctx, out float yaw, out float pitch, out float dist, out float fov, out float tx, out float ty, out float tz);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_camera_orbit(IntPtr ctx, float yaw, float pitch, float dist, float fov, float tx, float ty, float tz, int flags);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_model_bbox(IntPtr ctx, float[] min3, float[] max3);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_slot_faces(IntPtr ctx, int slot);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_uv_project(IntPtr ctx, int slot, float u, float v, out float ox, out float oy, out float od);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_place_add(IntPtr ctx, float u, float v, float widthPx, float rotDeg, float op, int flags, int slot);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_set_pixels_bgra(IntPtr ctx, int slot, int layer, int w, int h, byte[] bgra);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_grab_rgba(IntPtr ctx, byte[] buf, int maxBytes, out int w, out int h);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_grab_layer_bgra(IntPtr ctx, int slot, int layer, byte[] buf, int maxBytes, out int w, out int h);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] public static extern int wt_uv_islands_json(IntPtr ctx, int slot, string sort, int limit, StringBuilder buf, int cap);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] public static extern int wt_uv_lookup_json(IntPtr ctx, int slot, float u, float v, int limit, StringBuilder buf, int cap);

        [StructLayout(LayoutKind.Sequential)]
        public struct WtProjViewNative
        {
            public IntPtr path;
            public float dir0, dir1, dir2;
            public int hAxis;
            public float hMin, hMax;
            public int vAxis;
            public float vMin, vMax;
            public int flipH, flipV;
            public float threshold;
            public int priority;
            public int sample;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct WtIslandSelNative { public int slot; public int islandId; }
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int wt_project_views(IntPtr ctx, int slotFilter, WtProjViewNative[] views, int nViews,
            int hasBase, int br, int bg, int bb, int dryRun,
            WtIslandSelNative[] sels, int nSels, int[] triList, int nTris,
            int applyLayer, float minIslandAreaPct, float minTriArea, StringBuilder buf, int cap);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int wt_restore_outside_islands(IntPtr ctx, int slot, int layer,
            WtIslandSelNative[] sels, int nSels, int dryRun, StringBuilder buf, int cap);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int wt_pick_info(IntPtr ctx, int x, int y, out int slot, out int triIndex, out int islandId, out float u, out float v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int wt_island_geo_json(IntPtr ctx, int slot, StringBuilder buf, int cap);
    }

    partial class MainForm
    {
        Dictionary<string, object> agentArgs = new Dictionary<string, object>();
        int agentRev = 1;
        bool agentPaused = false;
        DateTime agentStartTime = DateTime.Now;
        List<string> agentJournal = new List<string>();
        int agentJobSeq = 0;

        class AgentJob
        {
            public string id, action, status = "queued", error = "";
            public Dictionary<string, object> prm;
            public string result = "";
            public DateTime created = DateTime.Now, started, ended;
        }
        Dictionary<string, AgentJob> agentJobs = new Dictionary<string, AgentJob>();

        static readonly string[] OldAgentActions = {
            "session.ping","session.schema","session.direction","session.state","session.snapshot","session.wait","session.batch","session.pause","session.resume","session.journal","session.cache","session.tab.set",
            "job.start","job.status","job.list","job.wait","legal.accept",
            "model.state","model.demo","model.focus","model.resetView","model.standardView","model.camera.get","model.camera.set","model.cockpit.detect","model.cockpit.view","model.camera.focus","model.view.set","model.shared.set","model.clearPaint",
            "view.shot","view.overlay.set","view.uvToScreen","view.screenToUv",
            "vehicle.list","vehicle.apply","vehicle.status","template.fromModel","template.state","template.load",
            "skin.settings.set","skin.slots.set","tool3.select","color3.set","brush3.set",
            "layer3.list","layer3.add","layer3.duplicate","layer3.delete","layer3.select","layer3.update","layer3.fill","layer3.clear","layer3.move","layer3.merge",
            "history.state","history.undo3D","history.redo3D","stroke3","region.select","region.info","region.fill","region.clear",
            "canvas.applyGenerated","canvas.clear3D","texture.get","texture.probe","texture.stats","texture.edit","texture.verify","point.pick","uv.islands","uv.lookup",
            "decal.library.list","decal.preset.list","decal.library.select","decal.library.import","decal3.stamp","decal3.list","decal3.select","decal3.update","decal3.place","decal3.fitToIsland","decal3.align","decal3.delete","decal3.duplicate","decal3.flip",
            "etch3.state","etch3.set","etch3.stamp","etch3.line","weather3.apply","material3.set","material3.reset",
            "export3d.zip","folder.name.get","folder.name.set","folder.name.clear","export3d.folder","export.zip","export.dds","export.ddsBlk","export.blk","export.png","project.export",
            "board.state","board.reset","board.tool.set","board.color.set","board.brush.set","board.stroke","board.undo","board.clear","board.decal.list","board.decal.place","board.decal.select","board.decal.update","board.decal.delete","board.text.stamp","board.layer.list","board.layer.add","board.layer.select","board.layer.visible","board.layer.clear","board.export.zip","board.export.folder","board.export.dds","board.export.ddsBlk",
            "autosave.state","autosave.save","autosave.restore","autosave.drop","autosave.set","coord.screenOfUV","coord.uvOfScreen","coord.boardDocToScreen","coord.boardScreenToDoc","diag.errors","diag.journal","diag.lastToast",
            "graphics.render","model.geometry","model.slot.set","paint.project","geom.fitRect","decal3.placeBatch",
            "paint.project3d","texture.cleanupOutside","point.pickInfo","uv.islands3d"
        };

        // ---------------- 参数读取 ----------------
        object AG(string k)
        {
            object v = null;
            if (agentArgs != null && agentArgs.TryGetValue(k, out v)) return v;
            return null;
        }
        bool AH(string k) { return agentArgs != null && agentArgs.ContainsKey(k) && agentArgs[k] != null; }
        string AS(string k, string def)
        {
            object v = AG(k);
            if (v == null) return def;
            if (v is string) return (string)v;
            if (v is bool) return ((bool)v) ? "true" : "false";
            if (v is double) return ((double)v).ToString(CultureInfo.InvariantCulture);
            return v.ToString();
        }
        double AN(string k, double def)
        {
            object v = AG(k);
            if (v == null) return def;
            if (v is double) return (double)v;
            if (v is bool) return ((bool)v) ? 1 : 0;
            if (v is string) { double d; if (double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d; }
            return def;
        }
        bool AB(string k, bool def)
        {
            object v = AG(k);
            if (v == null) return def;
            if (v is bool) return (bool)v;
            if (v is double) return Math.Abs((double)v) > 1e-9;
            if (v is string) { string s = ((string)v).ToLowerInvariant(); return s == "true" || s == "1" || s == "yes" || s == "on"; }
            return def;
        }
        List<object> AA(string k)
        {
            object v = AG(k);
            List<object> l = v as List<object>;
            if (l != null) return l;
            object[] oa = v as object[];
            if (oa != null) return new List<object>(oa);
            return null;
        }
        Dictionary<string, object> AO(string k) { return AG(k) as Dictionary<string, object>; }
        static string JM(object o) { return JX.ToStr(o); }
        static string JStr2(string s) { StringBuilder sb = new StringBuilder(); JX.WriteStr(sb, s); return sb.ToString(); }
        static string Err(string code, string msg) { return "{\"ok\":false,\"code\":\"" + code + "\",\"error\":" + JStr2(msg) + "}"; }

        static readonly HashSet<string> ReadOnlyActions = new HashSet<string>(new string[] {
            "session.ping","session.schema","session.direction","session.state","session.snapshot","session.journal","session.cache","legal.accept",
            "job.status","job.list","model.state","model.camera.get","model.cockpit.detect","vehicle.list","vehicle.status","template.state",
            "layer3.list","history.state","region.info","texture.get","texture.probe","texture.stats","texture.verify","point.pick","uv.islands","uv.lookup",
            "decal.library.list","decal.preset.list","decal3.list","etch3.state","folder.name.get","board.state","board.decal.list","board.layer.list",
            "autosave.state","coord.screenOfUV","coord.uvOfScreen","coord.boardDocToScreen","coord.boardScreenToDoc","diag.errors","diag.journal","diag.lastToast",
            "model.geometry","geom.fitRect","graphics.render","point.pickInfo","uv.islands3d"
        });

        void AgentJournalAdd(string action, bool ok)
        {
            try
            {
                agentJournal.Add(DateTime.Now.ToString("HH:mm:ss.fff") + " " + action + " " + (ok ? "ok" : "err"));
                if (agentJournal.Count > 200) agentJournal.RemoveRange(0, agentJournal.Count - 200);
            }
            catch { }
        }

        // ---------------- 入口 ----------------
        string AgentInvoke(string action, object prmObj)
        {
            Dictionary<string, object> prm = prmObj as Dictionary<string, object>;
            Dictionary<string, string> flat = new Dictionary<string, string>();
            if (prm != null) foreach (KeyValuePair<string, object> kv in prm)
                {
                    if (kv.Value == null) continue;
                    if (kv.Value is string) flat[kv.Key] = (string)kv.Value;
                    else if (kv.Value is bool) flat[kv.Key] = ((bool)kv.Value) ? "1" : "0";
                    else if (kv.Value is double) flat[kv.Key] = ((double)kv.Value).ToString(CultureInfo.InvariantCulture);
                }
            Dictionary<string, object> oldArgs = agentArgs;
            agentArgs = prm ?? new Dictionary<string, object>();
            try { return AgentDispatch(action, flat); }
            finally { agentArgs = oldArgs; }
        }

        string AgentExtendedDispatch(string a, Dictionary<string, string> p)
        {
            bool known = false;
            string canon = a;
            for (int i = 0; i < OldAgentActions.Length; ++i) if (string.Equals(OldAgentActions[i], a, StringComparison.OrdinalIgnoreCase)) { known = true; canon = OldAgentActions[i]; break; }
            if (!known) return null;
            if (agentPaused && canon != "session.resume" && canon != "session.pause" && !ReadOnlyActions.Contains(canon))
                return Err("E_PAUSED", "会话已暂停（session.pause），先 session.resume");
            string res;
            try { res = AgentDispatchExtendedCore(canon, p); }
            catch (Exception ex) { res = Err("E_INTERNAL", ex.GetType().Name + ": " + ex.Message + " @ " + ((ex.StackTrace ?? "").Split(new char[]{'\n'})[0]).Trim()); }
            if (res == null) res = Err("E_UNSUPPORTED", "动作未实现：" + a);
            bool ok = res.StartsWith("{\"ok\":true");
            AgentJournalAdd(canon, ok);
            if (ok && !ReadOnlyActions.Contains(canon)) agentRev++;
            return res;
        }

        // ---------------- 状态组装 ----------------
        string CameraJson()
        {
            if (ctx == IntPtr.Zero) return "null";
            float yaw = 0, pitch = 0, dist = 0, fov = 0, tx = 0, ty = 0, tz = 0;
            Wt.wt_get_camera(ctx, out yaw, out pitch, out dist, out fov, out tx, out ty, out tz);
            double cp = Math.Cos(pitch);
            double ex = tx + dist * cp * Math.Sin(yaw), ey = ty + dist * Math.Sin(pitch), ez = tz + dist * cp * Math.Cos(yaw);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"yaw\":").Append(yaw.ToString("0.######", CultureInfo.InvariantCulture));
            sb.Append(",\"pitch\":").Append(pitch.ToString("0.######", CultureInfo.InvariantCulture));
            sb.Append(",\"dist\":").Append(dist.ToString("0.######", CultureInfo.InvariantCulture));
            sb.Append(",\"fov\":").Append(fov.ToString("0.######", CultureInfo.InvariantCulture));
            sb.Append(",\"target\":[").Append(tx.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(ty.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(tz.ToString("0.###", CultureInfo.InvariantCulture)).Append("]");
            sb.Append(",\"eye\":[").Append(ex.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(ey.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(ez.ToString("0.###", CultureInfo.InvariantCulture)).Append("]}");
            return sb.ToString();
        }

        string LayersJson()
        {
            if (ctx == IntPtr.Zero || !HasModel()) return "[]";
            int slot = Wt.wt_slot_active(ctx), n = Wt.wt_layer_count(ctx), act = Wt.wt_layer_active(ctx);
            StringBuilder sb = new StringBuilder();
            sb.Append("[");
            for (int i = 0; i < n; ++i)
            {
                if (i > 0) sb.Append(',');
                string key = LayerKey(slot, i);
                string nm = layerNames.ContainsKey(key) ? layerNames[key] : (i == 0 ? "底图" : "涂装 " + i);
                sb.Append("{\"index\":").Append(i).Append(",\"id\":\"").Append(slot).Append(':').Append(i).Append("\",\"name\":").Append(JStr2(nm));
                sb.Append(",\"base\":").Append(i == 0 ? "true" : "false");
                sb.Append(",\"visible\":").Append(Wt.wt_layer_visible(ctx, i) != 0 ? "true" : "false");
                sb.Append(",\"opacity\":").Append((Wt.wt_layer_opacity(ctx, i) * 100.0).ToString("0.##", CultureInfo.InvariantCulture));
                sb.Append(",\"blend\":").Append(Wt.wt_layer_get_blend(ctx, i));
                sb.Append(",\"alphaLock\":").Append(Wt.wt_layer_get_alpha_lock(ctx, i) != 0 ? "true" : "false");
                sb.Append(",\"mask\":").Append(Wt.wt_layer_mask_has(ctx, i) != 0 ? "true" : "false");
                sb.Append(",\"maskEnabled\":").Append(Wt.wt_layer_mask_get_enabled(ctx, i) != 0 ? "true" : "false");
                sb.Append(",\"painted\":").Append(Wt.wt_layer_painted(ctx, i) != 0 ? "true" : "false");
                sb.Append(",\"active\":").Append(i == act ? "true" : "false").Append('}');
            }
            sb.Append("]");
            return sb.ToString();
        }

        string SkinJson()
        {
            int ddsFormat2 = 0, mipMode = 0, size = 0, bleed = 0, seamFill = 0, normalMap = 0; float normalStrength = 1;
            if (ctx != IntPtr.Zero && HasModel()) { try { Wt.wt_get_export_options(ctx, out ddsFormat2, out mipMode, out size, out bleed, out seamFill, out normalMap, out normalStrength); } catch { } }
            else { ddsFormat2 = ddsFormat; mipMode = expMip; size = expSize; bleed = expBleed; seamFill = expSeam ? 1 : 0; normalMap = expNormal; }
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ddsFormat\":").Append(ddsFormat2).Append(",\"mipMode\":").Append(mipMode).Append(",\"size\":").Append(size);
            sb.Append(",\"bleedPx\":").Append(bleed).Append(",\"seamFill\":").Append(seamFill != 0 ? "true" : "false").Append(",\"normalMap\":").Append(normalMap);
            sb.Append(",\"normalStrength\":").Append(normalStrength.ToString("0.##", CultureInfo.InvariantCulture));
            sb.Append(",\"folder\":").Append(JStr2(txtFolder != null ? txtFolder.Text : ""));
            sb.Append(",\"blkName\":").Append(JStr2(txtBlkName != null ? txtBlkName.Text : ""));
            sb.Append(",\"innerName\":").Append(JStr2(txtInnerName != null ? txtInnerName.Text : ""));
            sb.Append('}');
            return sb.ToString();
        }

        string SlotsJson()
        {
            if (ctx == IntPtr.Zero || !HasModel()) return "[]";
            StringBuilder sb = new StringBuilder(); sb.Append('[');
            int n = Wt.wt_slot_count(ctx), act = Wt.wt_slot_active(ctx);
            for (int i = 0; i < n; ++i)
            {
                if (i > 0) sb.Append(',');
                StringBuilder nb = new StringBuilder(200); int w = 0, h = 0;
                Wt.wt_slot_info(ctx, i, nb, 200, out w, out h);
                sb.Append("{\"index\":").Append(i).Append(",\"name\":").Append(JStr2(nb.ToString())).Append(",\"w\":").Append(w).Append(",\"h\":").Append(h).Append(",\"faces\":").Append(Wt.wt_slot_faces(ctx, i)).Append(",\"active\":").Append(i == act ? "true" : "false").Append('}');
            }
            sb.Append(']'); return sb.ToString();
        }

        string ModelStateJson()
        {
            if (ctx == IntPtr.Zero) return "{\"ok\":true,\"hasModel\":false,\"model\":false}";
            bool has = HasModel();
            int tris = 0, verts = 0; double sx = 0, sy = 0, sz = 0;
            if (has) Wt.wt_model_info(ctx, out tris, out verts, out sx, out sy, out sz);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"hasModel\":").Append(has ? "true" : "false").Append(",\"model\":").Append(has ? "true" : "false");
            sb.Append(",\"name\":").Append(JStr2(modelName ?? "")).Append(",\"path\":").Append(JStr2(modelPath ?? ""));
            sb.Append(",\"tris\":").Append(tris).Append(",\"verts\":").Append(verts);
            sb.Append(",\"size\":[").Append(sx.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(sy.ToString("0.###", CultureInfo.InvariantCulture)).Append(',').Append(sz.ToString("0.###", CultureInfo.InvariantCulture)).Append("]");
            sb.Append(",\"slotCount\":").Append(has ? Wt.wt_slot_count(ctx) : 0).Append(",\"activeSlot\":").Append(has ? Wt.wt_slot_active(ctx) : -1);
            sb.Append(",\"slots\":").Append(SlotsJson());
            sb.Append(",\"template\":").Append(JStr2(templateName ?? "")).Append(",\"templatePath\":").Append(JStr2(templatePath ?? ""));
            sb.Append(",\"layerCount\":").Append(has ? Wt.wt_layer_count(ctx) : 0).Append(",\"activeLayer\":").Append(has ? Wt.wt_layer_active(ctx) : -1);
            sb.Append(",\"layers\":").Append(has ? LayersJson() : "[]");
            sb.Append(",\"undo\":").Append(has ? Wt.wt_undo_count(ctx) : 0).Append(",\"redo\":").Append(has ? Wt.wt_redo_count(ctx) : 0);
            sb.Append(",\"agentPort\":").Append(agentPort).Append('}');
            return sb.ToString();
        }

        string HistoryJson()
        {
            int u = ctx != IntPtr.Zero && HasModel() ? Wt.wt_undo_count(ctx) : 0;
            int r = ctx != IntPtr.Zero && HasModel() ? Wt.wt_redo_count(ctx) : 0;
            return "{\"ok\":true,\"undoCount\":" + u + ",\"redoCount\":" + r + ",\"canUndo\":" + (u > 0 ? "true" : "false") + ",\"canRedo\":" + (r > 0 ? "true" : "false") + ",\"undo\":" + u + ",\"redo\":" + r + "}";
        }

        string RegionJson()
        {
            if (ctx == IntPtr.Zero || !HasModel()) return "{\"ok\":true,\"count\":0,\"activeSlot\":-1,\"activeFaces\":0,\"otherFaces\":0,\"slots\":[]}";
            int count = Wt.wt_region_count(ctx), aslot = -1, af = 0, of = 0;
            int[] os = new int[64], ofc = new int[64];
            int nother = Wt.wt_region_slot_stats(ctx, out aslot, out af, out of, os, ofc, 64);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"count\":").Append(count).Append(",\"activeSlot\":").Append(aslot).Append(",\"activeFaces\":").Append(af).Append(",\"otherFaces\":").Append(of).Append(",\"slots\":[");
            int lim = Math.Min(nother, 64);
            for (int i = 0; i < lim; ++i) { if (i > 0) sb.Append(','); sb.Append("{\"slot\":").Append(os[i]).Append(",\"faces\":").Append(ofc[i]).Append('}'); }
            sb.Append("]}");
            return sb.ToString();
        }

        // 收集所有槽位的贴花落点（不改变当前活动槽位）
        string DecalsJson(out int selectedSlot)
        {
            selectedSlot = -1;
            if (ctx == IntPtr.Zero || !HasModel()) return "[]";
            int orig = Wt.wt_slot_active(ctx);
            StringBuilder sb = new StringBuilder(); sb.Append('[');
            bool first = true;
            int n = Wt.wt_slot_count(ctx);
            for (int s = 0; s < n; ++s)
            {
                Wt.wt_slot_select(ctx, s);
                int c = Wt.wt_decal_place_count(ctx);
                int sel = Wt.wt_decal_place_selected(ctx);
                if (s == orig) selectedSlot = sel >= 0 ? sel : -1;
                for (int i = 0; i < c; ++i)
                {
                    float u = 0, v = 0, wp = 0, rot = 0, op = 0; int flags = 0, sl = 0;
                    if (Wt.wt_decal_place_get(ctx, i, out u, out v, out wp, out rot, out op, out flags, out sl) == 0) continue;
                    int w = 0, h = 0; StringBuilder nb = new StringBuilder(160); Wt.wt_slot_info(ctx, s, nb, 160, out w, out h);
                    sb.Append(first ? "" : ","); first = false;
                    sb.Append("{\"id\":\"s").Append(s).Append("#").Append(i).Append("\",\"slot\":").Append(s).Append(",\"index\":").Append(i);
                    sb.Append(",\"slotName\":").Append(JStr2(nb.ToString()));
                    sb.Append(",\"u\":").Append(u.ToString("0.######", CultureInfo.InvariantCulture)).Append(",\"v\":").Append(v.ToString("0.######", CultureInfo.InvariantCulture));
                    sb.Append(",\"widthPx\":").Append(wp.ToString("0.##", CultureInfo.InvariantCulture));
                    sb.Append(",\"widthPct\":").Append((w > 0 ? wp / w * 100.0 : 0).ToString("0.##", CultureInfo.InvariantCulture));
                    sb.Append(",\"rotation\":").Append(rot.ToString("0.##", CultureInfo.InvariantCulture));
                    sb.Append(",\"opacity\":").Append((op * 100.0).ToString("0.##", CultureInfo.InvariantCulture));
                    sb.Append(",\"mirror\":").Append((flags & 1) != 0 ? "true" : "false");
                    sb.Append(",\"flipH\":").Append((flags & 2) != 0 ? "true" : "false");
                    sb.Append(",\"flipV\":").Append((flags & 4) != 0 ? "true" : "false");
                    sb.Append(",\"tintOn\":").Append((flags & 8) != 0 ? "true" : "false");
                    sb.Append(",\"hidden\":").Append((flags & 16) != 0 ? "true" : "false");
                    sb.Append(",\"visible\":").Append((flags & 16) != 0 ? "false" : "true");
                    sb.Append(",\"singleScope\":").Append((flags & 32) != 0 ? "true" : "false");
                    sb.Append(",\"selected\":").Append(s == orig && i == sel ? "true" : "false");
                    sb.Append('}');
                }
            }
            Wt.wt_slot_select(ctx, orig);
            sb.Append(']');
            return sb.ToString();
        }

        string JobsJson(int limit)
        {
            List<AgentJob> list = new List<AgentJob>(agentJobs.Values);
            list.Sort((x, y) => x.created.CompareTo(y.created));
            if (list.Count > limit) list = list.GetRange(list.Count - limit, limit);
            StringBuilder sb = new StringBuilder(); sb.Append('[');
            for (int i = 0; i < list.Count; ++i)
            {
                if (i > 0) sb.Append(',');
                AgentJob j = list[i];
                sb.Append("{\"id\":").Append(JStr2(j.id)).Append(",\"action\":").Append(JStr2(j.action)).Append(",\"status\":").Append(JStr2(j.status));
                if (j.status == "done" && !string.IsNullOrEmpty(j.result)) sb.Append(",\"result\":").Append(j.result);
                if (!string.IsNullOrEmpty(j.error)) sb.Append(",\"error\":").Append(JStr2(j.error));
                sb.Append('}');
            }
            sb.Append(']'); return sb.ToString();
        }

        string AgentFullState(bool snapshot)
        {
            if (ctx == IntPtr.Zero) return "{\"ok\":true,\"model\":false,\"rev\":" + agentRev + "}";
            bool has = HasModel();
            int tris = 0, verts = 0; double sx = 0, sy = 0, sz = 0;
            if (has) Wt.wt_model_info(ctx, out tris, out verts, out sx, out sy, out sz);
            int r = 0, g = 0, b = 0; Wt.wt_get_color(ctx, out r, out g, out b);
            float bs = 0, bh = 0, bo = 0; Wt.wt_get_brush(ctx, out bs, out bh, out bo);
            int selSlot = -1;
            string decals = snapshot && AB("decals", true) ? DecalsJson(out selSlot) : "[]";
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"rev\":").Append(agentRev).Append(",\"busy\":false,\"ready\":true,\"paused\":").Append(agentPaused ? "true" : "false");
            sb.Append(",\"view\":").Append(JStr2(view2D ? "2D" : (stickerMode ? "sticker" : "3D"))).Append(",\"tab\":").Append(JStr2(stickerMode ? "sticker" : (view2D ? "board" : "three")));
            sb.Append(",\"model\":").Append(has ? "true" : "false").Append(",\"hasModel\":").Append(has ? "true" : "false").Append(",\"modelName\":").Append(JStr2(modelName ?? ""));
            sb.Append(",\"tris\":").Append(tris).Append(",\"verts\":").Append(verts).Append(",\"slotCount\":").Append(has ? Wt.wt_slot_count(ctx) : 0);
            sb.Append(",\"activeSlot\":").Append(has ? Wt.wt_slot_active(ctx) : -1).Append(",\"activeSlotName\":").Append(JStr2(has ? SlotName(Wt.wt_slot_active(ctx)) : ""));
            sb.Append(",\"slots\":").Append(has ? SlotsJson() : "[]");
            sb.Append(",\"tool\":").Append(JStr2(curTool >= 0 && curTool < ToolNames.Length ? ToolNames[curTool] : "")).Append(",\"toolIndex\":").Append(curTool);
            sb.Append(",\"color\":[").Append(r).Append(',').Append(g).Append(',').Append(b).Append("],\"colorHex\":").Append(JStr2("#" + r.ToString("x2") + g.ToString("x2") + b.ToString("x2")));
            sb.Append(",\"brush\":[").Append(bs.ToString("0.##", CultureInfo.InvariantCulture)).Append(',').Append((bh * 100).ToString("0.##", CultureInfo.InvariantCulture)).Append(',').Append((bo * 100).ToString("0.##", CultureInfo.InvariantCulture)).Append(']');
            sb.Append(",\"size\":").Append(bs.ToString("0.##", CultureInfo.InvariantCulture)).Append(",\"hardness\":").Append((bh * 100).ToString("0.##", CultureInfo.InvariantCulture)).Append(",\"opacity\":").Append((bo * 100).ToString("0.##", CultureInfo.InvariantCulture));
            sb.Append(",\"layers3\":").Append(has ? LayersJson() : "[]").Append(",\"layers\":").Append(has ? Wt.wt_layer_count(ctx) : 0).Append(",\"activeLayer\":").Append(has ? Wt.wt_layer_active(ctx) : -1);
            sb.Append(",\"history3\":").Append(HistoryJson()).Append(",\"undo\":").Append(has ? Wt.wt_undo_count(ctx) : 0).Append(",\"redo\":").Append(has ? Wt.wt_redo_count(ctx) : 0);
            sb.Append(",\"region\":").Append(RegionJson());
            sb.Append(",\"template\":").Append(JStr2(templateName ?? "")).Append(",\"folder\":").Append(JStr2(txtFolder != null ? txtFolder.Text : "")).Append(",\"modelPath\":").Append(JStr2(modelPath ?? ""));
            sb.Append(",\"agentPort\":").Append(agentPort).Append(",\"revName\":\"v25\"");
            if (snapshot)
            {
                sb.Append(",\"camera\":").Append(CameraJson());
                sb.Append(",\"decals\":").Append(decals);
                sb.Append(",\"selectedDecalIndex\":").Append(selSlot);
                sb.Append(",\"skin\":").Append(SkinJson());
                sb.Append(",\"autosave\":").Append(AutoSaveJson());
                sb.Append(",\"jobs\":").Append(JobsJson(Math.Max(1, (int)AN("jobsLimit", 5))));
            }
            sb.Append('}');
            return sb.ToString();
        }

        string AutoSaveJson()
        {
            bool exists = !string.IsNullOrEmpty(autoSavePath) && File.Exists(autoSavePath);
            return "{\"enabled\":" + (autoSaveOn ? "true" : "false") + ",\"path\":" + JStr2(autoSavePath ?? "") + ",\"exists\":" + (exists ? "true" : "false") + "}";
        }

        // ---------------- 默认涂装设计定向 ----------------
        string FindDirectionPath()
        {
            string[] cands = new string[] {
                Path.Combine(exeDir, "agent工具", "默认涂装设计定向.md"),
                Path.Combine(exeDir, "..", "agent工具", "默认涂装设计定向.md"),
                Path.Combine(exeDir, "..", "..", "agent工具", "默认涂装设计定向.md")
            };
            foreach (string c in cands) { try { if (File.Exists(c)) return Path.GetFullPath(c); } catch { } }
            return "";
        }
        string DirectionAction()
        {
            string path = FindDirectionPath();
            if (path == "") return Err("E_NOTFOUND", "未找到 agent工具\\默认涂装设计定向.md");
            string txt; try { txt = File.ReadAllText(path, Encoding.UTF8); } catch (Exception ex) { return Err("E_IO", ex.Message); }
            List<object> styles = new List<object>();
            MatchCollection mc = Regex.Matches(txt, @"^### \[([^\]]+)\]\s*(.+)$", RegexOptions.Multiline);
            foreach (Match m in mc)
            {
                Dictionary<string, object> st = new Dictionary<string, object>();
                st["id"] = m.Groups[1].Value.Trim(); st["name"] = m.Groups[2].Value.Trim();
                styles.Add(st);
            }
            string ver = "", date = "", title = "战雷涂装 · 默认设计定向";
            Match mv = Regex.Match(txt, @"版本：\s*([^·\r\n]+?)\s*·\s*([0-9\-]+)");
            if (mv.Success) { ver = mv.Groups[1].Value.Trim(); date = mv.Groups[2].Value.Trim(); }
            Match mt = Regex.Match(txt, @"^#\s+(.+)$", RegexOptions.Multiline);
            if (mt.Success) title = mt.Groups[1].Value.Trim();
            string want = AS("style", "").Trim();
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"version\":").Append(JStr2(ver)).Append(",\"date\":").Append(JStr2(date)).Append(",\"title\":").Append(JStr2(title));
            sb.Append(",\"styles\":["); for (int i = 0; i < styles.Count; ++i) { if (i > 0) sb.Append(','); sb.Append(JM(styles[i])); } sb.Append(']');
            sb.Append(",\"file\":").Append(JStr2(path));
            if (want != "")
            {
                string wl = want.ToLowerInvariant();
                string hitId = null;
                foreach (Dictionary<string, object> st in styles)
                {
                    string id = ((string)st["id"]).ToLowerInvariant(), nm = ((string)st["name"]).ToLowerInvariant();
                    if (id == wl || nm.Contains(wl)) { hitId = (string)st["id"]; break; }
                }
                if (hitId == null) return Err("E_PARAM", "没有这个风格：" + want + "；可选：" + string.Join(" / ", styles.ConvertAll(x => (string)((Dictionary<string, object>)x)["id"]).ToArray()));
                Match ms = Regex.Match(txt, @"^### \[" + Regex.Escape(hitId) + @"\][\s\S]*?(?=\n### \[|\n## )", RegexOptions.Multiline);
                sb.Append(",\"style\":").Append(JStr2(hitId)).Append(",\"section\":").Append(JStr2(ms.Success ? ms.Value.Trim() : ""));
            }
            else if (AB("meta", false)) sb.Append(",\"textBytes\":").Append(Encoding.UTF8.GetByteCount(txt));
            else sb.Append(",\"text\":").Append(JStr2(txt));
            sb.Append('}');
            return sb.ToString();
        }

        // ---------------- 默认导出根目录 ----------------
        string DefaultExportRoot() { string r = Path.Combine(exeDir, "导出"); try { Directory.CreateDirectory(r); } catch { } return r; }
        string CurFolderName()
        {
            string f = txtFolder != null ? txtFolder.Text.Trim() : "";
            if (f == "") f = !string.IsNullOrEmpty(modelName) ? modelName + " user_skin" : "wt_skin";
            foreach (char ch in Path.GetInvalidFileNameChars()) f = f.Replace(ch, '_');
            return f;
        }

        // ---------------- 图片/掩码辅助 ----------------
        byte[] BitmapToBgra(Bitmap src, int tw, int th)
        {
            byte[] buf = new byte[tw * th * 4];
            using (Bitmap dst = new Bitmap(tw, th, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(dst))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(src, new Rectangle(0, 0, tw, th));
                }
                BitmapData bd = dst.LockBits(new Rectangle(0, 0, tw, th), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < th; ++y) System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), buf, y * tw * 4, tw * 4);
                }
                finally { dst.UnlockBits(bd); }
            }
            return buf;
        }
        string DataUrlFromBitmap(Bitmap bmp, System.Drawing.Imaging.ImageFormat fmt)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, fmt);
                string mime = fmt == System.Drawing.Imaging.ImageFormat.Png ? "image/png" : "image/jpeg";
                return "data:" + mime + ";base64," + Convert.ToBase64String(ms.ToArray());
            }
        }
        Bitmap BitmapFromDataOrPath(string pathKey, string b64Key, string dataUrlKey, out string err)
        {
            err = "";
            string path = AS(pathKey, "");
            if (path != "" && File.Exists(path)) { try { return new Bitmap(path); } catch (Exception ex) { err = ex.Message; return null; } }
            string b64 = AS(b64Key, "");
            if (b64 == "") b64 = AS(dataUrlKey, "");
            if (b64 == "")
            {
                // 常见别名
                b64 = AS("imageData", ""); if (b64 == "") b64 = AS("pngBase64", ""); if (b64 == "") b64 = AS("imageBase64", ""); if (b64 == "") b64 = AS("png", ""); if (b64 == "") b64 = AS("image", "");
            }
            if (b64 == "") { err = "缺少图片数据"; return null; }
            try
            {
                int comma = b64.IndexOf(',');
                if (b64.StartsWith("data:") && comma > 0) b64 = b64.Substring(comma + 1);
                byte[] bytes = Convert.FromBase64String(b64);
                using (MemoryStream ms = new MemoryStream(bytes)) { return new Bitmap(ms); }
            }
            catch (Exception ex) { err = ex.Message; return null; }
        }
        byte[] MaskFromBmp(Bitmap src, out int mw, out int mh)
        {
            int lim = 512;
            float sc = Math.Min(1f, (float)lim / Math.Max(1, Math.Max(src.Width, src.Height)));
            mw = Math.Max(2, (int)Math.Round(src.Width * sc)); mh = Math.Max(2, (int)Math.Round(src.Height * sc));
            byte[] mask = new byte[mw * mh];
            using (Bitmap bmp = new Bitmap(mw, mh, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp)) { g.Clear(Color.Black); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(src, 0, 0, mw, mh); }
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, mw, mh), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    byte[] line = new byte[bd.Stride];
                    for (int y = 0; y < mh; ++y)
                    {
                        System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), line, 0, bd.Stride);
                        for (int x = 0; x < mw; ++x)
                        {
                            int bb = line[x * 4], gg = line[x * 4 + 1]; int rr = line[x * 4 + 2], aa = line[x * 4 + 3];
                            mask[y * mw + x] = (byte)Math.Max(0, Math.Min(255, (int)((rr * 0.299 + gg * 0.587 + bb * 0.114) * aa / 255.0)));
                        }
                    }
                }
                finally { bmp.UnlockBits(bd); }
            }
            return mask;
        }

        // ---------------- 扩展动作核心 ----------------
        string AgentDispatchExtendedCore(string a, Dictionary<string, string> p)
        {
            switch (a)
            {
                // ================= session =================
                case "session.ping":
                    return "{\"ok\":true,\"pong\":true,\"version\":\"native-2.0-v26\",\"agentPort\":" + agentPort + ",\"rev\":" + agentRev + ",\"time\":" + JStr2(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")) + "}";
                case "session.schema":
                    {
                        string mod = AS("module", "").ToLowerInvariant();
                        StringBuilder sb = new StringBuilder();
                        sb.Append("{\"ok\":true,\"total\":").Append(OldAgentActions.Length).Append(",\"actions\":[");
                        bool first = true; int cnt = 0;
                        foreach (string nm in OldAgentActions)
                        {
                            int dot = nm.IndexOf('.'); string mname = dot > 0 ? nm.Substring(0, dot) : nm; if (mod != "" && !(dot > 0 ? nm.StartsWith(mod + ".") : nm == mod)) continue;
                            if (!first) sb.Append(','); first = false; cnt++;
                            sb.Append("{\"name\":").Append(JStr2(nm)).Append(",\"module\":").Append(JStr2(mname)).Append('}');
                        }
                        sb.Append("],\"count\":").Append(cnt).Append(",\"legacy\":[\"state\",\"set_tool\",\"set_color\",\"set_brush\",\"stroke\",\"fill\",\"undo\",\"redo\",\"effect\",\"select_slot\",\"layer_add\",\"layer_select\",\"layer_delete\",\"layer_opacity\",\"layer_visible\",\"layer_move\",\"layer_merge\",\"layer_clear\",\"layer_blend\",\"layer_blur\",\"select_rect\",\"select_clear\",\"mask_from_sel\",\"mask_toggle\",\"mask_invert\",\"mask_delete\",\"decal_load\",\"decal_rot\",\"decal_flip\",\"decal_tint\",\"view\",\"fit\",\"orbit\",\"wire\",\"symmetry\",\"render\",\"export_png\",\"export_folder\",\"save_project\",\"load_project\",\"decal_place_count\",\"decal_place_clear\",\"etch_text\",\"shared_stats\",\"shared_slots\",\"shared_view\",\"shared_paint\",\"region_select\",\"region_fill\",\"region_clear\",\"flood_fill\"]}");
                        return sb.ToString();
                    }
                case "session.direction": return DirectionAction();
                case "session.state": return AgentFullState(false);
                case "session.snapshot": return AgentFullState(true);
                case "session.wait":
                    {
                        double ms = AN("ms", 0), revGt = AN("revGt", -1);
                        DateTime t0 = DateTime.Now;
                        int maxMs = (int)Math.Max(0, Math.Min(120000, ms > 0 ? ms : 60000));
                        while (true)
                        {
                            if (revGt >= 0 && agentRev > revGt) return "{\"ok\":true,\"rev\":" + agentRev + "}";
                            if (ms <= 0 && revGt >= 0) { Application.DoEvents(); if (agentRev > revGt) return "{\"ok\":true,\"rev\":" + agentRev + "}"; }
                            if ((DateTime.Now - t0).TotalMilliseconds >= maxMs) break;
                            Application.DoEvents(); Thread.Sleep(15);
                        }
                        if (revGt >= 0 && ms > 0) return "{\"ok\":false,\"code\":\"E_TIMEOUT\",\"error\":\"timeout\",\"rev\":" + agentRev + "}";
                        return "{\"ok\":true,\"rev\":" + agentRev + "}";
                    }
                case "session.batch": return AgentBatch(p);
                case "session.pause": agentPaused = true; return "{\"ok\":true,\"paused\":true}";
                case "session.resume": agentPaused = false; return "{\"ok\":true,\"paused\":false}";
                case "session.journal": return "{\"ok\":true,\"entries\":[" + JStr2(string.Join("|", agentJournal.ToArray())) + "],\"rev\":" + agentRev + "}";
                case "session.cache": return "{\"ok\":true,\"cleared\":false,\"note\":\"desktop native 无页面缓存\"}";
                case "session.tab.set":
                    {
                        string tab = AS("tab", "").ToLowerInvariant();
                        if (tab == "three" || tab == "3d" || tab == "preview") { if (stickerMode) ExitStickerMode(); SwitchView(false); }
                        else if (tab == "board" || tab == "2d" || tab == "texture") { if (stickerMode) ExitStickerMode(); SwitchView(true); }
                        else if (tab == "sticker" || tab == "stick") { if (!stickerMode) EnterStickerMode(); }
                        else return Err("E_PARAM", "tab 仅支持 three / board / sticker");
                        return "{\"ok\":true,\"tab\":" + JStr2(tab) + ",\"view\":" + JStr2(view2D ? "2D" : (stickerMode ? "sticker" : "3D")) + "}";
                    }

                // ================= job =================
                case "job.start": return AgentJobStart();
                case "job.status": return AgentJobStatus(AS("id", AS("jobId", "")));
                case "job.list":
                    return "{\"ok\":true,\"jobs\":" + JobsJson(50) + ",\"running\":" + CountRunningJobs() + "}";
                case "job.wait": return AgentJobWait(AS("id", AS("jobId", "")), AN("timeoutMs", AN("timeout", 60000)));

                case "legal.accept": return "{\"ok\":true,\"accepted\":true,\"version\":\"native-2.0-v26\"}";

                // ================= model =================
                case "model.state": return ModelStateJson();
                case "model.demo": if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪"); LoadDemoModel(); return "{\"ok\":true,\"model\":true,\"name\":" + JStr2(modelName ?? "") + ",\"tris\":" + ModelTris() + "}";
                case "model.focus": if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); Wt.wt_fit_view(ctx); Wt.wt_render(ctx); return "{\"ok\":true,\"camera\":" + CameraJson() + "}";
                case "model.resetView": if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); Wt.wt_set_view(ctx, 0); Wt.wt_fit_view(ctx); Wt.wt_render(ctx); return "{\"ok\":true,\"camera\":" + CameraJson() + "}";
                case "model.standardView": if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); int pv = ParseViewPreset(AS("preset", AS("view", "default"))); Wt.wt_set_view(ctx, pv); Wt.wt_render(ctx); return "{\"ok\":true,\"preset\":" + pv + ",\"camera\":" + CameraJson() + "}";
                case "model.camera.get": if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪"); return "{\"ok\":true,\"camera\":" + CameraJson() + "}";
                case "model.camera.set": return AgentCameraSet();
                case "model.cockpit.detect": return AgentCockpitDetect();
                case "model.cockpit.view": if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); Wt.wt_set_view(ctx, 7); Wt.wt_render(ctx); return "{\"ok\":true,\"preset\":7,\"camera\":" + CameraJson() + ",\"cockpit\":" + AgentCockpitDetectInner() + "}";
                case "model.camera.focus": return AgentCameraFocus();
                case "model.view.set": if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); int pv2 = ParseViewPreset(AS("preset", AS("view", "default"))); Wt.wt_set_view(ctx, pv2); Wt.wt_render(ctx); return "{\"ok\":true,\"preset\":" + pv2 + ",\"camera\":" + CameraJson() + "}";
                case "model.shared.set":
                    {
                        if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
                        if (AH("view")) { sharedView = AB("view", sharedView); Wt.wt_set_shared_view(ctx, sharedView ? 1 : 0); if (board != null) { board.showShared = sharedView; board.LoadSharedOverlay(); board.Invalidate(); } }
                        if (AH("paint")) { sharedPaintOn = AB("paint", sharedPaintOn); Wt.wt_set_shared_paint(ctx, sharedPaintOn ? 1 : 0); }
                        Wt.wt_render(ctx); UpdateSharedStats(); LayoutUi();
                        return "{\"ok\":true,\"sharedView\":" + (sharedView ? "true" : "false") + ",\"sharedPaint\":" + (sharedPaintOn ? "true" : "false") + "}";
                    }
                case "model.clearPaint": return AgentClearPaintNow();
                case "model.slot.set":
                    {
                        if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
                        int idx = ResolveSlotIndex(AN("slot", AN("index", -1)));
                        if (idx < 0) return Err("E_PARAM", "槽位不存在");
                        SelectSlot(idx); return "{\"ok\":true,\"activeSlot\":" + idx + ",\"slotName\":" + JStr2(SlotName(idx)) + "}";
                    }
                case "model.geometry": return AgentGeometry();
                case "model.cockpit":
                    return "{\"ok\":true,\"cockpit\":" + AgentCockpitDetectInner() + "}";

                // ================= view =================
                case "view.shot": return AgentShot();
                case "view.overlay.set":
                    {
                        if (AH("brushRing")) { showBrushRing = AB("brushRing", true); Wt.wt_set_show_brush_ring(ctx, showBrushRing ? 1 : 0); }
                        if (AH("grid")) { gridShow = AB("grid", gridShow); Wt.wt_set_grid(ctx, gridShow ? 1 : 0); }
                        if (AH("wireframe")) { Wt.wt_set_wireframe(ctx, AB("wireframe", false) ? 1 : 0); }
                        if (AH("show")) { showBrushRing = AB("show", true); Wt.wt_set_show_brush_ring(ctx, showBrushRing ? 1 : 0); }
                        if (ctx != IntPtr.Zero) Wt.wt_render(ctx);
                        return "{\"ok\":true,\"brushRing\":" + (showBrushRing ? "true" : "false") + ",\"grid\":" + (gridShow ? "true" : "false") + "}";
                    }
                case "view.uvToScreen": return AgentUvToScreen();
                case "view.screenToUv": return AgentScreenToUv();
                case "coord.screenOfUV": return AgentUvToScreen();
                case "coord.uvOfScreen": return AgentScreenToUv();

                // ================= vehicle / template =================
                case "vehicle.list": return AgentVehicleList();
                case "vehicle.apply":
                    {
                        string id = AS("id", AS("vehicle", AS("vehicleId", "")));
                        if (id == "") return Err("E_PARAM", "缺少 id");
                        List<string[]> vs = LoadVehicles(); bool found = false;
                        foreach (string[] v in vs) if (string.Equals(v[0], id, StringComparison.OrdinalIgnoreCase)) { found = true; id = v[0]; break; }
                        if (!found) return Err("E_NOTFOUND", "没有这个载具：" + id);
                        if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
                        ApplyVehicle(id, true);
                        return "{\"ok\":true,\"id\":" + JStr2(id) + ",\"template\":" + JStr2(templateName ?? "") + ",\"folder\":" + JStr2(txtFolder != null ? txtFolder.Text : "") + "}";
                    }
                case "vehicle.status":
                    {
                        string id = AS("id", "");
                        return "{\"ok\":true,\"id\":" + JStr2(id) + ",\"template\":" + JStr2(templateName ?? "") + ",\"templatePath\":" + JStr2(templatePath ?? "") + ",\"folder\":" + JStr2(txtFolder != null ? txtFolder.Text : "") + ",\"model\":" + JStr2(modelName ?? "") + ",\"hasTemplate\":" + (string.IsNullOrEmpty(templateName) ? "false" : "true") + "}";
                    }
                case "template.state":
                    {
                        bool has = !string.IsNullOrEmpty(templateName) || !string.IsNullOrEmpty(templatePath);
                        int blkLen = 0; try { if (!string.IsNullOrEmpty(templatePath) && File.Exists(templatePath)) blkLen = (int)new FileInfo(templatePath).Length; } catch { }
                        return "{\"ok\":true,\"hasTemplate\":" + (has ? "true" : "false") + ",\"name\":" + JStr2(templateName ?? "") + ",\"path\":" + JStr2(templatePath ?? "") + ",\"folder\":" + JStr2(txtFolder != null ? txtFolder.Text : "") + ",\"model\":" + JStr2(modelName ?? "") + ",\"blkBytes\":" + blkLen + "}";
                    }
                case "template.load": return AgentTemplateLoad();
                case "template.fromModel":
                    {
                        if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
                        string tpl = FindTemplate(modelName ?? "");
                        if (tpl != null && Wt.wt_load_blk_template(ctx, tpl) != 0) { templatePath = tpl; templateName = Path.GetFileName(tpl); return "{\"ok\":true,\"template\":" + JStr2(templateName) + ",\"path\":" + JStr2(templatePath) + "}"; }
                        return Err("E_UNSUPPORTED", "桌面内核不生成新 BLK 模板；请用 template.load 提供 .blk 模板文件");
                    }

                // ================= skin =================
                case "skin.settings.set": return AgentSkinSet();
                case "skin.slots.set": return AgentSkinSlots();

                // ================= tool / color / brush =================
                case "tool3.select": return AgentToolSelect();
                case "color3.set": return AgentColorSet();
                case "brush3.set": return AgentBrushSet();

                // ================= layers / history / stroke / region =================
                case "layer3.list": if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); return "{\"ok\":true,\"activeSlot\":" + Wt.wt_slot_active(ctx) + ",\"activeLayer\":" + Wt.wt_layer_active(ctx) + ",\"layers\":" + LayersJson() + "}";
                case "layer3.add": return AgentLayerOp("add");
                case "layer3.duplicate": return AgentLayerOp("duplicate");
                case "layer3.delete": return AgentLayerOp("delete");
                case "layer3.select": return AgentLayerOp("select");
                case "layer3.update": return AgentLayerOp("update");
                case "layer3.fill": return AgentLayerOp("fill");
                case "layer3.clear": return AgentLayerOp("clear");
                case "layer3.move": return AgentLayerOp("move");
                case "layer3.merge": return AgentLayerOp("merge");
                case "history.state": return HistoryJson();
                case "history.undo3D": if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); DoUndo(); return "{\"ok\":true,\"undoCount\":" + Wt.wt_undo_count(ctx) + ",\"redoCount\":" + Wt.wt_redo_count(ctx) + "}";
                case "history.redo3D": if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); DoRedo(); return "{\"ok\":true,\"undoCount\":" + Wt.wt_undo_count(ctx) + ",\"redoCount\":" + Wt.wt_redo_count(ctx) + "}";
                case "stroke3": return AgentStroke3();
                case "region.select":
                    {
                        if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
                        int mode = (int)AN("mode", 0);
                        if (AS("mode", "") == "add") mode = 1; else if (AS("mode", "") == "sub" || AS("mode", "") == "subtract") mode = 2;
                        int x = (int)Math.Round(AN("x", 0)), y = (int)Math.Round(AN("y", 0));
                        int n = Wt.wt_region_click(ctx, x, y, mode); Wt.wt_render(ctx);
                        return "{\"ok\":true,\"selected\":" + n + ",\"count\":" + n + ",\"region\":" + RegionJson() + "}";
                    }
                case "region.info": return RegionJson();
                case "region.fill":
                    {
                        if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
                        int ok = Wt.wt_region_fill(ctx); Wt.wt_render(ctx); RefreshLayers(true); if (board.Visible) board.Reload(); SyncUndo();
                        return "{\"ok\":" + (ok != 0 ? "true" : "false") + ",\"filled\":" + (ok != 0 ? "true" : "false") + ",\"count\":" + Wt.wt_region_count(ctx) + "}";
                    }
                case "region.clear": if (ctx != IntPtr.Zero) { Wt.wt_region_clear(ctx); Wt.wt_render(ctx); } return "{\"ok\":true,\"count\":0}";

                // ================= canvas / texture / pick =================
                case "canvas.applyGenerated": return AgentApplyImage(false);
                case "paint.project": return AgentProject3D(false);
                case "paint.project3d": return AgentProject3D(true);
                case "canvas.clear3D": return AgentClearPaintNow();
                case "texture.get": return AgentTextureGet();
            case "texture.probe": return AgentTextureProbe();
            case "texture.stats": return AgentTextureStats();
            case "texture.edit": return AgentTextureEdit();
            case "texture.verify": return AgentTextureVerify();
            case "texture.cleanupOutside": return AgentCleanupOutside();
            case "point.pickInfo": return AgentPickInfo();
                case "point.pick": return AgentScreenToUv();
                case "uv.islands": return AgentUvIslands();
                case "uv.lookup": return AgentUvLookup();
                case "uv.islands3d": return AgentUvIslands3D();

                // ================= decal library / decal3 =================
                case "decal.library.list": return AgentDecalLibList();
                case "decal.preset.list": return AgentDecalLibList();
                case "decal.library.select": return AgentDecalLibSelect();
                case "decal.library.import": return AgentDecalLibImport();
                case "decal3.stamp": return AgentDecalStamp();
                case "decal3.placeBatch": return AgentDecalPlaceBatch();
                case "decal3.list": { int ss; string dj = DecalsJson(out ss); return "{\"ok\":true,\"decals\":" + dj + ",\"count\":" + (dj == "[]" ? 0 : Regex.Matches(dj, "\"id\":").Count) + "}"; }
                case "decal3.select": return AgentDecalSelect();
                case "decal3.update": return AgentDecalUpdate();
                case "decal3.place": return AgentDecalMove();
                case "decal3.fitToIsland": return AgentDecalFit();
                case "decal3.align": return AgentDecalAlign();
                case "decal3.delete": return AgentDecalDelete();
                case "decal3.duplicate": return AgentDecalDuplicate();
                case "decal3.flip": return AgentDecalFlip();

                // ================= etch / weather / material =================
                case "etch3.state": return "{\"ok\":true,\"depth\":" + etchDepthVal.ToString("0.##", CultureInfo.InvariantCulture) + ",\"angle\":" + etchAngle.ToString("0.##", CultureInfo.InvariantCulture) + ",\"size\":" + etchSize.ToString("0.##", CultureInfo.InvariantCulture) + ",\"text\":" + JStr2(txtEtchText != null ? txtEtchText.Text : "") + ",\"colorOn\":" + (etchColorOn ? "true" : "false") + ",\"convex\":" + (etchConvex ? "true" : "false") + "}";
                case "etch3.set": return AgentEtchSet();
                case "etch3.stamp": return AgentEtchStamp();
                case "etch3.line": return AgentEtchLine();
                case "weather3.apply": return AgentWeatherApply();
                case "material3.set": return AgentMaterialSet();
                case "material3.reset": if (ctx != IntPtr.Zero) { ResetPbr(); } return "{\"ok\":true,\"reset\":true}";

                // ================= export =================
                case "folder.name.get": return "{\"ok\":true,\"folder\":" + JStr2(txtFolder != null ? txtFolder.Text : "") + ",\"name\":" + JStr2(CurFolderName()) + "}";
                case "folder.name.set": { string f = AS("folder", AS("name", "")); if (f == "") return Err("E_PARAM", "缺少 folder/name"); if (txtFolder != null) txtFolder.Text = f; savedFolder = f; return "{\"ok\":true,\"folder\":" + JStr2(f) + "}"; }
                case "folder.name.clear": if (txtFolder != null) txtFolder.Text = ""; savedFolder = ""; UpdateFolderDefault(); return "{\"ok\":true,\"folder\":" + JStr2(txtFolder != null ? txtFolder.Text : "") + "}";
                case "export3d.folder": return AgentExportFolder();
                case "export3d.zip": return AgentExportZip();
                case "export.zip": return AgentExportZip();
                case "export.dds": return AgentExportDds();
                case "export.ddsBlk": return AgentExportDdsBlk();
                case "export.blk": return AgentExportBlk();
                case "export.png": return AgentExportPng();
                case "project.export": return AgentExportProject();

                // ================= board (2D 贴画) =================
                case "board.state": return AgentBoardState();
                case "board.reset": return AgentBoardReset();
                case "board.tool.set": return AgentBoardTool();
                case "board.color.set": return AgentBoardColor();
                case "board.brush.set": return AgentBoardBrush();
                case "board.stroke": return AgentBoardStroke();
                case "board.undo": if (sticker == null) return Err("E_NOTREADY", "贴画未初始化"); sticker.UndoPublic(); return AgentBoardState();
                case "board.clear": return AgentBoardClear();
                case "board.decal.list": return AgentBoardDecalList();
                case "board.decal.place": return AgentBoardDecalPlace();
                case "board.decal.select": return AgentBoardDecalSelect();
                case "board.decal.update": return AgentBoardDecalUpdate();
                case "board.decal.delete": return AgentBoardDecalDelete();
                case "board.text.stamp": return AgentBoardText();
                case "board.layer.list": return AgentBoardLayerList();
                case "board.layer.add": return AgentBoardLayerAdd();
                case "board.layer.select": return AgentBoardLayerSel();
                case "board.layer.visible": return AgentBoardLayerVis();
                case "board.layer.clear": return AgentBoardLayerClear();
                case "board.export.zip": return AgentBoardExport("zip");
                case "board.export.folder": return AgentBoardExport("folder");
                case "board.export.dds": return AgentBoardExport("dds");
                case "board.export.ddsBlk": return AgentBoardExport("ddsBlk");
                case "coord.boardDocToScreen": return AgentBoardDocToScreen();
                case "coord.boardScreenToDoc": return AgentBoardScreenToDoc();

                // ================= autosave / diag =================
                case "autosave.state": return "{\"ok\":true,\"autosave\":" + AutoSaveJson() + ",\"enabled\":" + (autoSaveOn ? "true" : "false") + ",\"path\":" + JStr2(autoSavePath ?? "") + ",\"exists\":" + (!string.IsNullOrEmpty(autoSavePath) && File.Exists(autoSavePath) ? "true" : "false") + "}";
                case "autosave.save": if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); bool sok = SaveProjectTo(autoSavePath, true); return "{\"ok\":" + (sok ? "true" : "false") + ",\"path\":" + JStr2(autoSavePath ?? "") + "}";
                case "autosave.restore": if (string.IsNullOrEmpty(autoSavePath) || !File.Exists(autoSavePath)) return Err("E_NOTFOUND", "没有自动保存文件"); bool rok = LoadProjectFrom(autoSavePath, true); return "{\"ok\":" + (rok ? "true" : "false") + ",\"restored\":" + (rok ? "true" : "false") + "}";
                case "autosave.drop": DiscardAutoSave(); return "{\"ok\":true,\"dropped\":true,\"autosave\":" + AutoSaveJson() + "}";
                case "autosave.set": if (AH("enabled")) { bool en = AB("enabled", true); if (en != autoSaveOn) ToggleAutoSave(); } else if (AH("on")) { bool en2 = AB("on", true); if (en2 != autoSaveOn) ToggleAutoSave(); } return "{\"ok\":true,\"autosave\":" + AutoSaveJson() + "}";
                case "diag.errors": return "{\"ok\":true,\"errors\":[],\"count\":0}";
                case "diag.journal": return "{\"ok\":true,\"entries\":[" + JStr2(string.Join("|", agentJournal.ToArray())) + "],\"rev\":" + agentRev + "}";
                case "diag.lastToast": return "{\"ok\":true,\"toast\":" + JStr2(txtCanvasStatus != null ? txtCanvasStatus.Text : "") + "}";

                // ================= graphics / geom =================
                case "graphics.render": return AgentGraphicsRender();
                case "geom.fitRect": return AgentFitRect();
            }
            return null;
        }

        string AgentClearPaintNow()
        {
            if (!HasModel() || string.IsNullOrEmpty(modelPath)) return Err("E_NOMODEL", "未加载模型");
            LoadModel(modelPath);
            if (ctx != IntPtr.Zero) Wt.wt_render(ctx);
            RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
            return "{\"ok\":true,\"cleared\":true,\"clear\":true}";
        }
        int ModelTris() { int t = 0, v = 0; double a, b, c; if (ctx != IntPtr.Zero && HasModel()) Wt.wt_model_info(ctx, out t, out v, out a, out b, out c); return t; }

        int ParseViewPreset(string s)
        {
            if (s == "" || s == null) return 0;
            double d; if (double.TryParse(s, out d)) return Math.Max(0, Math.Min(7, (int)d));
            switch (s.Trim().ToLowerInvariant())
            {
                case "front": return 1; case "top": return 2; case "left": return 3; case "right": return 4;
                case "back": return 5; case "bottom": return 6; case "cockpit": case "inside": return 7;
                case "default": case "3/4": case "three": return 0;
            }
            return 0;
        }

        int ResolveSlotIndex(double raw)
        {
            if (ctx == IntPtr.Zero || !HasModel()) return -1;
            int n = Wt.wt_slot_count(ctx); int idx = (int)Math.Round(raw);
            if (raw < 0 || idx >= n) return -1;
            return idx;
        }
        // v25：槽位参数既可以传数字下标，也可以传贴图名/文件名（如 "su_100_body_c" / "su_100_body_c.dds"），对齐 perf141
        int ResolveSlotFlexible(object raw, int def)
        {
            if (ctx == IntPtr.Zero || !HasModel()) return def;
            if (raw == null) return def;
            if (raw is double) return ResolveSlotIndex((double)raw);
            if (raw is bool) return ResolveSlotIndex(((bool)raw) ? 1 : 0);
            string t = (raw.ToString() ?? "").Trim();
            if (t == "") return def;
            int num;
            if (int.TryParse(t, out num)) return ResolveSlotIndex(num);
            string low = t.ToLowerInvariant();
            if (low.EndsWith(".dds")) low = low.Substring(0, low.Length - 4);
            int n = Wt.wt_slot_count(ctx);
            for (int i = 0; i < n; ++i)
            {
                string nm = (SlotName(i) ?? "").ToLowerInvariant();
                if (nm == low || nm.StartsWith(low) || low.StartsWith(nm)) return i;
            }
            return -1;
        }
        int SlotArg(int def) { return AH("slot") ? ResolveSlotFlexible(AG("slot"), def) : def; }

        // ---------------- session.batch ----------------
        string AgentBatch(Dictionary<string, string> p)
        {
            List<object> acts = AA("actions");
            if (acts == null) return Err("E_PARAM", "缺少 actions 数组");
            if (AH("ifRev")) { double ifr = AN("ifRev", -1); if (Math.Abs(ifr - agentRev) > 0.5) return "{\"ok\":false,\"code\":\"E_CONFLICT\",\"error\":\"rev 不一致\",\"rev\":" + agentRev + "}"; }
            bool rollback = AB("rollbackOnError", false), stopOnError = AB("stopOnError", true), snap = AB("snapshotBefore", false);
            string snapPath = null;
            if ((rollback || snap) && HasModel())
            {
                snapPath = Path.Combine(Path.GetTempPath(), "wt_batch_" + Guid.NewGuid().ToString("N") + ".wtproj");
                try { SaveProjectTo(snapPath, true); } catch { }
            }
            List<string> results = new List<string>();
            bool failed = false, rolledBack = false;
            int errIdx = -1; string errRes = "";
            for (int i = 0; i < acts.Count; ++i)
            {
                Dictionary<string, object> item = acts[i] as Dictionary<string, object>;
                if (item == null) continue;
                string nm = "";
                if (item.ContainsKey("action") && item["action"] != null) nm = item["action"].ToString();
                object prm = null; item.TryGetValue("params", out prm);
                string r = AgentInvoke(nm, prm);
                results.Add(r);
                if (!r.StartsWith("{\"ok\":true"))
                {
                    failed = true; errIdx = i; errRes = r;
                    if (rollback && snapPath != null && File.Exists(snapPath))
                    {
                        try { rolledBack = LoadProjectFrom(snapPath, true); } catch { rolledBack = false; }
                    }
                    if (stopOnError) break;
                }
            }
            if (!rollback && snap && snapPath != null)
            {
                // 保留快照供手动恢复
            }
            else if (snapPath != null) { try { File.Delete(snapPath); } catch { } }
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":").Append(failed ? "false" : "true").Append(",\"rev\":").Append(agentRev).Append(",\"results\":[");
            for (int i = 0; i < results.Count; ++i) { if (i > 0) sb.Append(','); sb.Append(results[i]); }
            sb.Append(']');
            if (failed) sb.Append(",\"code\":\"E_BATCH\",\"error\":\"batch 中第 ").Append(errIdx).Append(" 个动作失败\",\"failedIndex\":").Append(errIdx).Append(",\"rolledBack\":").Append(rolledBack ? "true" : "false");
            if (snap && snapPath != null && !rolledBack) sb.Append(",\"snapshot\":").Append(JStr2(snapPath));
            sb.Append('}');
            return sb.ToString();
        }

        // ---------------- jobs ----------------
        int CountRunningJobs()
        {
            int n = 0; foreach (AgentJob j in agentJobs.Values) if (j.status == "running" || j.status == "queued") n++; return n;
        }
        string AgentJobStart()
        {
            string act = AS("action", "");
            object prm = AG("params"); if (prm == null) prm = AG("args");
            if (act == "") return Err("E_PARAM", "缺少 action");
            AgentJob job = new AgentJob { id = "job" + (++agentJobSeq), action = act, prm = prm as Dictionary<string, object> ?? new Dictionary<string, object>(), status = "running", started = DateTime.Now };
            agentJobs[job.id] = job;
            Task.Run((Action)(() =>
            {
                try
                {
                    string r = "";
                    if (IsHandleCreated && InvokeRequired) Invoke((Action)(() => { r = AgentInvoke(job.action, job.prm); }));
                    else r = AgentInvoke(job.action, job.prm);
                    job.result = r; job.status = r.StartsWith("{\"ok\":true") ? "done" : "error";
                    if (job.status == "error") job.error = "action failed";
                }
                catch (Exception ex) { job.status = "error"; job.error = ex.Message; }
                finally { job.ended = DateTime.Now; }
            }));
            return "{\"ok\":true,\"id\":" + JStr2(job.id) + ",\"jobId\":" + JStr2(job.id) + ",\"status\":\"running\"}";
        }
        string AgentJobStatus(string id)
        {
            AgentJob j; if (!agentJobs.TryGetValue(id ?? "", out j)) return Err("E_NOTFOUND", "没有这个 job：" + id);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"job\":{\"id\":").Append(JStr2(j.id)).Append(",\"action\":").Append(JStr2(j.action)).Append(",\"status\":").Append(JStr2(j.status));
            if (j.status != "running") sb.Append(",\"elapsedMs\":").Append((int)(j.ended - j.started).TotalMilliseconds);
            if (j.result != "") sb.Append(",\"result\":").Append(j.result);
            if (j.error != "") sb.Append(",\"error\":").Append(JStr2(j.error));
            sb.Append("}}");
            return sb.ToString();
        }
        string AgentJobWait(string id, double timeoutMs)
        {
            AgentJob j; if (!agentJobs.TryGetValue(id ?? "", out j)) return Err("E_NOTFOUND", "没有这个 job：" + id);
            DateTime t0 = DateTime.Now; int lim = (int)Math.Max(0, Math.Min(600000, timeoutMs));
            while ((j.status == "running" || j.status == "queued") && (DateTime.Now - t0).TotalMilliseconds < lim) { Application.DoEvents(); Thread.Sleep(15); }
            if (j.status == "running" || j.status == "queued") return "{\"ok\":false,\"code\":\"E_TIMEOUT\",\"error\":\"等待超时\",\"job\":{\"id\":" + JStr2(j.id) + ",\"status\":\"running\"}}";
            return AgentJobStatus(id);
        }

        // ---------------- camera ----------------
        string AgentCameraSet()
        {
            if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
            float cy, cp, cd, cf, ctx0, cty, ctz; Wt.wt_get_camera(ctx, out cy, out cp, out cd, out cf, out ctx0, out cty, out ctz);
            float ny = cy, np = cp, nd = cd, nf = cf, ntx = ctx0, nty = cty, ntz = ctz; int flags = 0;
            Dictionary<string, object> orbit = AO("orbit");
            Dictionary<string, object> targetObj = AO("target");
            if (orbit != null)
            {
                if (orbit.ContainsKey("yaw")) { ny = (float)ToD(orbit["yaw"], ny); flags |= 1; }
                if (orbit.ContainsKey("pitch")) { np = (float)ToD(orbit["pitch"], np); flags |= 2; }
                if (orbit.ContainsKey("dist")) { nd = (float)ToD(orbit["dist"], nd); flags |= 4; }
                if (orbit.ContainsKey("fov")) { nf = (float)ToD(orbit["fov"], nf); flags |= 8; }
            }
            if (AH("yaw")) { ny = (float)AN("yaw", ny); flags |= 1; }
            if (AH("pitch")) { np = (float)AN("pitch", np); flags |= 2; }
            if (AH("dist")) { nd = (float)AN("dist", nd); flags |= 4; }
            if (AH("fov")) { nf = (float)AN("fov", nf); flags |= 8; }
            if (targetObj != null)
            {
                if (targetObj.ContainsKey("x")) { ntx = (float)ToD(targetObj["x"], ntx); flags |= 16; }
                if (targetObj.ContainsKey("y")) { nty = (float)ToD(targetObj["y"], nty); flags |= 16; }
                if (targetObj.ContainsKey("z")) { ntz = (float)ToD(targetObj["z"], ntz); flags |= 16; }
            }
            double[] t3 = ParseVec3(AG("target"));
            if (t3 != null) { ntx = (float)t3[0]; nty = (float)t3[1]; ntz = (float)t3[2]; flags |= 16; }
            // 弧度/角度自动辨别：旧接口 yaw/pitch 为弧度
            if (flags == 0) return "{\"ok\":true,\"camera\":" + CameraJson() + ",\"note\":\"未提供可设置的相机参数\"}";
            Wt.wt_set_camera_orbit(ctx, ny, np, nd, nf, ntx, nty, ntz, flags);
            Wt.wt_render(ctx);
            return "{\"ok\":true,\"camera\":" + CameraJson() + "}";
        }
        double ToD(object o, double def)
        {
            if (o == null) return def;
            if (o is double) return (double)o;
            if (o is bool) return ((bool)o) ? 1 : 0;
            double d; if (double.TryParse(o.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return def;
        }
        double[] ParseVec3(object o)
        {
            List<object> l = o as List<object>;
            if (l != null && l.Count >= 3) return new double[] { ToD(l[0], 0), ToD(l[1], 0), ToD(l[2], 0) };
            Dictionary<string, object> d = o as Dictionary<string, object>;
            if (d != null && d.ContainsKey("x")) return new double[] { ToD(d["x"], 0), ToD(d["y"], 0), ToD(d["z"], 0) };
            return null;
        }
        string AgentCameraFocus()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            double[] t3 = ParseVec3(AG("target"));
            int flags = 0; float tx = 0, ty = 0, tz = 0;
            if (t3 != null) { tx = (float)t3[0]; ty = (float)t3[1]; tz = (float)t3[2]; flags |= 16; }
            if (AH("x") && AH("y") && AH("z")) { tx = (float)AN("x", 0); ty = (float)AN("y", 0); tz = (float)AN("z", 0); flags |= 16; }
            float cy, cp, cd, cf, cx, cyy, cz; Wt.wt_get_camera(ctx, out cy, out cp, out cd, out cf, out cx, out cyy, out cz);
            if (flags == 0) { Wt.wt_fit_view(ctx); Wt.wt_render(ctx); return "{\"ok\":true,\"camera\":" + CameraJson() + "}"; }
            if (AH("dist")) cd = (float)AN("dist", cd);
            Wt.wt_set_camera_orbit(ctx, cy, cp, cd, cf, tx, ty, tz, flags | (AH("dist") ? 4 : 0)); Wt.wt_render(ctx);
            return "{\"ok\":true,\"camera\":" + CameraJson() + "}";
        }
        string AgentCockpitDetectInner()
        {
            if (!HasModel()) return "{\"hasModel\":false}";
            int n = Wt.wt_slot_count(ctx);
            List<string> ins = new List<string>(); int insideSlot = -1;
            for (int i = 0; i < n; ++i)
            {
                string nm = SlotName(i) ?? "";
                string low = nm.ToLowerInvariant();
                if (low.Contains("inside") || low.Contains("cockpit") || low.Contains("interior") || low.Contains("cabin")) { ins.Add(nm); if (insideSlot < 0) insideSlot = i; }
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"found\":").Append(ins.Count > 0 ? "true" : "false").Append(",\"method\":\"slot-name-heuristic\"").Append(",\"insideSlots\":[");
            for (int i = 0; i < ins.Count; ++i) { if (i > 0) sb.Append(','); sb.Append(JStr2(ins[i])); }
            sb.Append("],\"insideSlot\":").Append(insideSlot).Append('}');
            return sb.ToString();
        }
        string AgentCockpitDetect()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            return "{\"ok\":true,\"cockpit\":" + AgentCockpitDetectInner() + ",\"slots\":" + SlotsJson() + "}";
        }
        string AgentGeometry()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            float[] mn = new float[3], mx = new float[3]; Wt.wt_model_bbox(ctx, mn, mx);
            return "{\"ok\":true,\"bbox\":{\"min\":[" + F3(mn[0]) + "," + F3(mn[1]) + "," + F3(mn[2]) + "],\"max\":[" + F3(mx[0]) + "," + F3(mx[1]) + "," + F3(mx[2]) + "],\"size\":[" + F3(mx[0] - mn[0]) + "," + F3(mx[1] - mn[1]) + "," + F3(mx[2] - mn[2]) + "]},\"tris\":" + ModelTris() + ",\"slots\":" + SlotsJson() + "}";
        }
        static string F3(float f) { return f.ToString("0.###", CultureInfo.InvariantCulture); }

        // ---------------- view ----------------
        string AgentShot()
        {
            if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
            string path = AS("path", "");
            if (path == "") path = Path.Combine(Path.GetTempPath(), "wt_shot_" + Guid.NewGuid().ToString("N") + ".png");
            int ok = Wt.wt_save_png(ctx, path);
            if (ok == 0) return Err("E_EXPORT", "截图失败：" + Wt.LastError());
            try
            {
                using (Bitmap bmp = new Bitmap(path))
                {
                    string url = AB("dataUrl", true) ? DataUrlFromBitmap(bmp, System.Drawing.Imaging.ImageFormat.Png) : "";
                    StringBuilder sb = new StringBuilder();
                    sb.Append("{\"ok\":true,\"path\":").Append(JStr2(path)).Append(",\"width\":").Append(bmp.Width).Append(",\"height\":").Append(bmp.Height);
                    if (url != "") sb.Append(",\"dataUrl\":").Append(JStr2(url));
                    sb.Append('}'); return sb.ToString();
                }
            }
            catch (Exception ex) { return Err("E_IO", ex.Message); }
        }
        string AgentUvToScreen()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = ResolveSlotIndex(AH("slot") ? AN("slot", Wt.wt_slot_active(ctx)) : Wt.wt_slot_active(ctx));
            if (slot < 0) slot = Wt.wt_slot_active(ctx);
            float u = (float)AN("u", 0), v = (float)AN("v", 0);
            float x, y, d;
            if (Wt.wt_uv_project(ctx, slot, u, v, out x, out y, out d) == 0) return "{\"ok\":false,\"code\":\"E_UV\",\"error\":\"该 UV 不落在槽位的任何三角面上\",\"u\":" + u.ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + v.ToString("0.######", CultureInfo.InvariantCulture) + ",\"slot\":" + slot + "}";
            float yaw, pitch, dist, fov, tx, ty, tz; Wt.wt_get_camera(ctx, out yaw, out pitch, out dist, out fov, out tx, out ty, out tz);
            int vw = 0, vh = 0; try { vw = vpHost != null ? vpHost.Width : 0; vh = vpHost != null ? vpHost.Height : 0; } catch { }
            bool on = x >= 0 && y >= 0 && x < Math.Max(1, vw) && y < Math.Max(1, vh) && d >= -1 && d <= 1;
            return "{\"ok\":true,\"x\":" + x.ToString("0.##", CultureInfo.InvariantCulture) + ",\"y\":" + y.ToString("0.##", CultureInfo.InvariantCulture) + ",\"depth\":" + d.ToString("0.####", CultureInfo.InvariantCulture) + ",\"onScreen\":" + (on ? "true" : "false") + ",\"slot\":" + slot + ",\"viewport\":[" + vw + "," + vh + "]}";
        }
        string AgentScreenToUv()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int x = (int)Math.Round(AN("x", -1)), y = (int)Math.Round(AN("y", -1));
            float u = 0, v = 0; int slot = -1;
            int ok = Wt.wt_test_pick(ctx, x, y, out u, out v, out slot);
            if (ok == 0) return "{\"ok\":false,\"code\":\"E_PICK\",\"error\":\"该屏幕点没有命中模型\",\"x\":" + x + ",\"y\":" + y + "}";
            return "{\"ok\":true,\"x\":" + x + ",\"y\":" + y + ",\"u\":" + u.ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + v.ToString("0.######", CultureInfo.InvariantCulture) + ",\"slot\":" + slot + ",\"slotName\":" + JStr2(SlotName(slot)) + ",\"hit\":" + (ok != 0 ? "true" : "false") + "}";
        }

        // ---------------- vehicle / template ----------------
        string AgentVehicleList()
        {
            string q = AS("query", AS("q", "")).Trim().ToLowerInvariant();
            int limit = (int)AN("limit", 200);
            List<string[]> vs = LoadVehicles();
            StringBuilder sb = new StringBuilder(); sb.Append("{\"ok\":true,\"total\":").Append(vs.Count).Append(",\"vehicles\":[");
            int cnt = 0;
            foreach (string[] v in vs)
            {
                string hay = (v[0] + " " + v[1] + " " + v[2] + " " + v[3]).ToLowerInvariant();
                if (q != "" && !hay.Contains(q)) continue;
                if (cnt >= limit) break;
                if (cnt > 0) sb.Append(',');
                sb.Append("{\"id\":").Append(JStr2(v[0])).Append(",\"name\":").Append(JStr2(v[1])).Append(",\"nation\":").Append(JStr2(v[2])).Append(",\"category\":").Append(JStr2(v[4])).Append(",\"class\":").Append(JStr2(v[3])).Append(",\"rank\":").Append(JStr2(v[5])).Append('}');
                cnt++;
            }
            sb.Append("],\"count\":").Append(cnt).Append(",\"shown\":").Append(cnt).Append('}');
            return sb.ToString();
        }
        string AgentTemplateLoad()
        {
            if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
            string path = AS("path", AS("file", ""));
            if (path == "" || !File.Exists(path))
            {
                string b64 = AS("base64", ""); if (b64 == "") b64 = AS("dataUrl", ""); if (b64 == "") b64 = AS("data", "");
                if (b64 == "") return Err("E_PARAM", "缺少模板文件 path 或 base64/dataUrl");
                try
                {
                    int comma = b64.IndexOf(',');
                    if (b64.StartsWith("data:") && comma > 0) b64 = b64.Substring(comma + 1);
                    byte[] bytes = Convert.FromBase64String(b64);
                    string nm = AS("name", "template.blk");
                    string tmp = Path.Combine(Path.GetTempPath(), "wt_tpl_" + Guid.NewGuid().ToString("N") + "_" + Path.GetFileName(nm));
                    File.WriteAllBytes(tmp, bytes);
                    if (tmp.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        string dir = Path.Combine(Path.GetTempPath(), "wt_tpl_" + Guid.NewGuid().ToString("N"));
                        ZipFile.ExtractToDirectory(tmp, dir);
                        string blk = null; try { string[] fs = Directory.GetFiles(dir, "*.blk", SearchOption.AllDirectories); if (fs.Length > 0) blk = fs[0]; } catch { }
                        if (blk != null) ImportTemplateFromDir(Path.GetDirectoryName(blk));
                        else return Err("E_PARAM", "ZIP 里没有 .blk 模板");
                    }
                    else path = tmp;
                }
                catch (Exception ex) { return Err("E_IO", ex.Message); }
            }
            if (!string.IsNullOrEmpty(path))
            {
                if (!LoadBlkAsTemplate(path)) return Err("E_LOAD", "模板加载失败：" + Wt.LastError());
            }
            return "{\"ok\":true,\"template\":" + JStr2(templateName ?? "") + ",\"path\":" + JStr2(templatePath ?? "") + ",\"folder\":" + JStr2(txtFolder != null ? txtFolder.Text : "") + "}";
        }

        // ---------------- skin ----------------
        string AgentSkinSet()
        {
            if (AH("ddsFormat")) { string df = AS("ddsFormat", "0").ToLowerInvariant(); int v = df == "bc1" || df == "dxt1" ? 0 : (df == "bc3" || df == "dxt5" ? 1 : (int)AN("ddsFormat", ddsFormat)); ddsFormat = Math.Max(0, Math.Min(2, v)); if (cbDds != null) cbDds.SelectedIndex = ddsFormat; }
            if (AH("mipMode")) { expMip = Math.Max(0, Math.Min(1, (int)AN("mipMode", expMip))); if (cbExpMip != null) cbExpMip.SelectedIndex = expMip; }
            if (AH("size") || AH("expSize")) { int s = (int)AN("size", AN("expSize", expSize)); expSize = s > 0 ? s : 0; SyncSizePicker(); }
            if (AH("bleedPx")) { expBleed = Math.Max(0, Math.Min(16, (int)AN("bleedPx", expBleed))); if (cbExpBleed != null) cbExpBleed.SelectedIndex = (int)Math.Floor(expBleed / 4.0); }
            if (AH("seamFill")) { expSeam = AB("seamFill", expSeam); if (btnExpSeam != null) { btnExpSeam.On = expSeam; btnExpSeam.Invalidate(); } }
            if (AH("normalMap")) { expNormal = AB("normalMap", expNormal != 0) ? 1 : 0; if (btnExpNormal != null) { btnExpNormal.On = expNormal != 0; btnExpNormal.Invalidate(); } }
            if (AH("normalStrength") && rowExpNormalStr != null) rowExpNormalStr.SetValue(Math.Max(1, Math.Min(6, (float)AN("normalStrength", 1))), false);
            if (AH("blkName") && txtBlkName != null) txtBlkName.Text = AS("blkName", "");
            if (AH("innerName") && txtInnerName != null) txtInnerName.Text = AS("innerName", "");
            if (AH("folder") && txtFolder != null) { txtFolder.Text = AS("folder", ""); savedFolder = txtFolder.Text; }
            PushExportOptions();
            SyncExportChoiceLabels(); SyncExportSlotLabel();
            return "{\"ok\":true,\"skin\":" + SkinJson() + "}";
        }
        void SyncSizePicker()
        {
            if (cbExpSize == null) return;
            int[] vs = { 2048, 0, 256, 512, 1024, 4096 };
            for (int i = 0; i < vs.Length; ++i) if (vs[i] == expSize) { cbExpSize.SelectedIndex = i; break; }
        }
        string AgentSkinSlots()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            string mode = AS("mode", "").ToLowerInvariant();
            List<object> slots = AA("slots");
            if (slots != null)
            {
                List<int> ids = new List<int>();
                foreach (object o in slots)
                {
                    if (o is List<object>) { foreach (object u in (List<object>)o) { int ii = (int)ToD(u, -1); if (ii >= 0 && ii < Wt.wt_slot_count(ctx)) ids.Add(ii); } }
                    else { int ii = (int)ToD(o, -1); if (ii >= 0 && ii < Wt.wt_slot_count(ctx)) ids.Add(ii); }
                }
                if (ids.Count == 0) return Err("E_PARAM", "slots 为空或越界");
                Wt.wt_set_export_filter(ctx, ids.ToArray(), ids.Count);
                return "{\"ok\":true,\"mode\":\"custom\",\"slots\":[" + string.Join(",", ids.ConvertAll(x => x.ToString()).ToArray()) + "]}";
            }
            if (mode == "all" || slots == null && AS("mode", "") == "all") { ClearSlotFilter(); return "{\"ok\":true,\"mode\":\"all\"}"; }
            if (mode == "main") { SelectMainSlotOnly(); return "{\"ok\":true,\"mode\":\"main\",\"slots\":[" + Wt.wt_slot_active(ctx) + "]}"; }
            if (AS("slot", "") != "" || AH("slot"))
            {
                int ii = ResolveSlotIndex(AN("slot", -1)); if (ii < 0) return Err("E_PARAM", "槽位不存在");
                Wt.wt_set_export_filter(ctx, new int[] { ii }, 1); return "{\"ok\":true,\"mode\":\"custom\",\"slots\":[" + ii + "]}";
            }
            ClearSlotFilter(); return "{\"ok\":true,\"mode\":\"all\"}";
        }

        // ---------------- tool / color / brush ----------------
        string AgentToolSelect()
        {
            if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
            string t = AS("tool", AS("name", "")).ToLowerInvariant();
            string[] names = { "brush", "pen", "paint", "air", "airbrush", "eraser", "line", "pick", "eyedropper", "fill", "decal", "etch", "blur", "region", "block", "select" };
            int[] ids = { 0, 0, 0, 1, 1, 2, 3, 4, 4, 5, 6, 7, 8, 9, 9, 10 };
            int id = -1; for (int i = 0; i < names.Length; ++i) if (names[i] == t) { id = ids[i]; break; }
            if (id < 0) return Err("E_PARAM", "未知工具：" + t + "（brush/airbrush/eraser/line/pick/fill/decal/etch/blur/region/select）");
            SelectTool(id, true);
            return "{\"ok\":true,\"tool\":" + JStr2(ToolNames[id]) + ",\"toolIndex\":" + id + "}";
        }
        string AgentColorSet()
        {
            int r = (int)AN("r", -1), g = (int)AN("g", -1), b = (int)AN("b", -1);
            string hex = AS("hex", AS("color", ""));
            if (hex.StartsWith("#")) hex = hex.Substring(1);
            if (hex.Length == 8) hex = hex.Substring(0, 6);
            if (hex.Length == 6 && r < 0) { try { r = Convert.ToInt32(hex.Substring(0, 2), 16); g = Convert.ToInt32(hex.Substring(2, 2), 16); b = Convert.ToInt32(hex.Substring(4, 2), 16); } catch { } }
            if (r < 0 || g < 0 || b < 0)
            {
                List<object> arr = AA("rgb"); if (arr != null && arr.Count >= 3) { r = (int)ToD(arr[0], 0); g = (int)ToD(arr[1], 0); b = (int)ToD(arr[2], 0); }
            }
            if (r < 0 || g < 0 || b < 0) return Err("E_PARAM", "需要 hex 或 r,g,b");
            if (ctx != IntPtr.Zero) SetColor(Color.FromArgb(Math.Min(255, r), Math.Min(255, g), Math.Min(255, b)), true);
            return "{\"ok\":true,\"color\":[" + r + "," + g + "," + b + "],\"hex\":" + JStr2("#" + Math.Min(255, r).ToString("x2") + Math.Min(255, g).ToString("x2") + Math.Min(255, b).ToString("x2")) + "}";
        }
        string AgentBrushSet()
        {
            if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
            if (AH("size")) { brushSize = (int)Math.Max(1, Math.Min(500, Math.Round(AN("size", brushSize)))); if (rowSize != null) rowSize.SetValue(brushSize, true); }
            if (AH("hardness")) { double hv = AN("hardness", brushHard); if (hv <= 1) hv *= 100; brushHard = (int)Math.Max(0, Math.Min(100, Math.Round(hv))); if (rowHard != null) rowHard.SetValue(brushHard, true); }
            if (AH("opacity") || AH("alpha")) { double ov = AN("opacity", AN("alpha", brushOp)); if (ov <= 1) ov *= 100; brushOp = (int)Math.Max(0, Math.Min(100, Math.Round(ov))); if (rowAlpha != null) rowAlpha.SetValue(brushOp, true); }
            if (AH("spacing")) Wt.wt_set_brush_spacing(ctx, (float)AN("spacing", 11));
            if (AH("shape")) { string sh = AS("shape", "").ToLowerInvariant(); int sv = sh == "round" ? 0 : sh == "square" ? 1 : sh == "noise" ? 2 : sh == "stripe" ? 3 : sh == "decal" ? 4 : (int)AN("shape", 0); Wt.wt_set_brush_shape(ctx, sv); }
            if (AH("continuous")) Wt.wt_set_continuous(ctx, AB("continuous", true) ? 1 : 0);
            if (AH("airbrush")) Wt.wt_set_airbrush(ctx, AB("airbrush", false) ? 1 : 0);
            if (AH("jitter") || AH("angle") || AH("smooth") || AH("marker"))
            {
                float j, a2, sm; int mk; Wt.wt_get_brush_dynamics(ctx, out j, out a2, out sm, out mk);
                if (AH("jitter")) j = (float)Math.Max(0, Math.Min(100, AN("jitter", 0)));
                if (AH("angle")) a2 = (float)AN("angle", 0);
                if (AH("smooth")) sm = (float)Math.Max(0, Math.Min(100, AN("smooth", 0)));
                if (AH("marker")) mk = AB("marker", false) ? 1 : 0;
                Wt.wt_set_brush_dynamics(ctx, j, a2, sm, mk);
            }
            PushBrush();
            float bs, bh, bo; Wt.wt_get_brush(ctx, out bs, out bh, out bo);
            return "{\"ok\":true,\"size\":" + bs.ToString("0.##", CultureInfo.InvariantCulture) + ",\"hardness\":" + (bh * 100).ToString("0.##", CultureInfo.InvariantCulture) + ",\"opacity\":" + (bo * 100).ToString("0.##", CultureInfo.InvariantCulture) + "}";
        }

        // ---------------- layer3 ----------------
        string AgentLayerOp(string op)
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int n = Wt.wt_layer_count(ctx);
            int idx = AH("index") ? (int)Math.Round(AN("index", 1)) : (AH("id") ? ParseLayerId(AS("id", "")) : -1);
            int act = Wt.wt_layer_active(ctx);
            if (op == "add")
            {
                LayerAdd();
                return "{\"ok\":true,\"index\":" + Wt.wt_layer_active(ctx) + ",\"layers\":" + LayersJson() + "}";
            }
            if (idx < 0) idx = act;
            if (op == "duplicate")
            {
                if (idx != act) { Wt.wt_layer_select(ctx, idx); RefreshLayers(true); }
                LayerDup();
                return "{\"ok\":true,\"index\":" + Wt.wt_layer_active(ctx) + ",\"layers\":" + LayersJson() + "}";
            }
            if (op == "delete")
            {
                if (idx == 0) return Err("E_PARAM", "底图不能删除");
                if (idx != act) { Wt.wt_layer_select(ctx, idx); RefreshLayers(true); }
                LayerDel();
                return "{\"ok\":true,\"layers\":" + LayersJson() + ",\"activeLayer\":" + Wt.wt_layer_active(ctx) + "}";
            }
            if (op == "select")
            {
                if (idx < 0 || idx >= n) return Err("E_PARAM", "图层不存在");
                Wt.wt_layer_select(ctx, idx); RefreshLayers(true);
                return "{\"ok\":true,\"activeLayer\":" + Wt.wt_layer_active(ctx) + "}";
            }
            if (op == "update")
            {
                if (idx < 0 || idx >= n) return Err("E_PARAM", "图层不存在");
                Dictionary<string, object> patch = AO("patch");
                Dictionary<string, object> src = patch != null ? patch : agentArgs;
                bool changed = false;
                if (src.ContainsKey("name")) { string nm = src["name"] == null ? "" : src["name"].ToString(); layerNames[LayerKey(Wt.wt_slot_active(ctx), idx)] = nm; changed = true; }
                if (src.ContainsKey("visible")) { Wt.wt_layer_set_visible(ctx, idx, ToD(src["visible"], 1) != 0 ? 1 : 0); changed = true; }
                if (src.ContainsKey("opacity")) { double o = ToD(src["opacity"], 100); if (src.ContainsKey("opacity") && o > 1.0001) o /= 100.0; else if (o <= 1.0001 && o >= 0 && IsPercentOpacity(src["opacity"])) o = o; Wt.wt_layer_set_opacity(ctx, idx, (float)Math.Max(0, Math.Min(1, o))); changed = true; }
                if (src.ContainsKey("blend")) { Wt.wt_layer_set_blend(ctx, idx, BlendFromObj(src["blend"])); changed = true; }
                if (src.ContainsKey("alphaLock")) { Wt.wt_layer_set_alpha_lock(ctx, idx, ToD(src["alphaLock"], 0) != 0 ? 1 : 0); changed = true; }
                if (src.ContainsKey("solo")) { if (ToD(src["solo"], 0) != 0) Wt.wt_layer_set_solo(ctx, idx); }
                if (changed) { Wt.wt_render(ctx); RefreshLayers(true); SyncLayerProps(); if (board.Visible) board.Reload(); }
                return "{\"ok\":true,\"layers\":" + LayersJson() + "}";
            }
            if (op == "fill")
            {
                if (idx < 1) return Err("E_PARAM", "底图不能填充");
                if (idx != act) { Wt.wt_layer_select(ctx, idx); RefreshLayers(true); }
                Wt.wt_fill_active(ctx); Wt.wt_render(ctx); RefreshLayers(true); if (board.Visible) board.Reload();
                return "{\"ok\":true,\"filled\":true,\"index\":" + idx + "}";
            }
            if (op == "clear")
            {
                if (idx < 1) { /* 清空底图不允许 */ return Err("E_PARAM", "底图不能清空"); }
                Wt.wt_layer_clear(ctx, idx); Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
                return "{\"ok\":true,\"cleared\":true,\"index\":" + idx + "}";
            }
            if (op == "move")
            {
                if (idx != act) { Wt.wt_layer_select(ctx, idx); RefreshLayers(true); }
                int dir = (int)AN("dir", 0); string ds = AS("dir", AS("direction", "")).ToLowerInvariant();
                bool up = ds == "up" || ds == "上" || dir > 0 || (dir == 0 && AB("up", false));
                if (up) LayerMoveUp(); else LayerMoveDown();
                return "{\"ok\":true,\"activeLayer\":" + Wt.wt_layer_active(ctx) + ",\"layers\":" + LayersJson() + "}";
            }
            if (op == "merge")
            {
                if (idx != act) { Wt.wt_layer_select(ctx, idx); RefreshLayers(true); }
                LayerMerge();
                return "{\"ok\":true,\"activeLayer\":" + Wt.wt_layer_active(ctx) + ",\"layers\":" + LayersJson() + "}";
            }
            return Err("E_PARAM", "未知图层操作");
        }
        bool IsPercentOpacity(object o)
        {
            // 约定：0..1 视为比例（除非整数 1?），大于 1 视为百分比；0.5 视为 50%
            double d = ToD(o, 100); return d >= 0 && d <= 1.0001;
        }
        int ParseLayerId(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            int c = id.LastIndexOf(':');
            int v; if (c >= 0 && int.TryParse(id.Substring(c + 1), out v)) return v;
            if (int.TryParse(id, out v)) return v;
            return -1;
        }
        int BlendFromObj(object o)
        {
            if (o is double) return Math.Max(0, Math.Min(11, (int)(double)o));
            string s = (o ?? "").ToString().ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
            switch (s)
            {
                case "normal": case "正常": return 0;
                case "multiply": case "正片叠底": return 1;
                case "screen": case "滤色": return 2;
                case "overlay": case "叠加": return 3;
                case "softlight": case "柔光": return 4;
                case "hardlight": case "强光": return 5;
                case "lighten": case "变亮": return 6;
                case "darken": case "变暗": return 7;
                case "difference": case "差值": return 8;
                case "colordodge": case "颜色减淡": return 9;
                case "colorburn": case "颜色加深": return 10;
                case "add": case "lineardodge": case "相加": return 11;
            }
            int v2; if (int.TryParse(s, out v2)) return Math.Max(0, Math.Min(11, v2));
            return 0;
        }

        // ---------------- stroke3 ----------------
        string AgentStroke3()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            // v25：目标槽位固定为显式 slot 参数或当前激活槽位；屏幕拾取落到其他槽位的点会被跳过（不再自动换槽位，对齐 perf141）
            int targetSlot = SlotArg(Wt.wt_slot_active(ctx));
            int slotCount = Wt.wt_slot_count(ctx);
            if (targetSlot < 0 || targetSlot >= slotCount) return Err("E_PARAM", "槽位不存在");
            if (AH("tool"))
            {
                string tl = AS("tool", "").Trim().ToLowerInvariant();
                if (tl != "") { int ti = tl == "brush" ? 0 : tl == "eraser" ? 1 : tl == "pick" ? 2 : tl == "line" ? 3 : tl == "fill" ? 4 : tl == "decal" ? 5 : tl == "etch" ? 6 : tl == "blur" ? 7 : tl == "region" ? 8 : tl == "select" ? 9 : -1; if (ti >= 0) SelectTool(ti, true); }
            }
            bool isBlur = Wt.wt_get_tool(ctx) == 7;
            if (AH("x") && AH("y") && !AH("points"))
            {
                double x = AN("x", 0), y = AN("y", 0);
                float u, v; int sl;
                if (Wt.wt_test_pick(ctx, (int)x, (int)y, out u, out v, out sl) == 0) return Err("E_PICK", "未命中模型");
                if (sl != targetSlot) return Err("E_PICK", "命中槽位 " + sl + " 不是目标槽位 " + targetSlot + "（未绘制）");
                if (Wt.wt_slot_active(ctx) != targetSlot) Wt.wt_slot_select(ctx, targetSlot);
                Wt.wt_stroke_begin(ctx); Wt.wt_stroke_uv(ctx, u, v, u, v); Wt.wt_stroke_end(ctx);
                Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
                return "{\"ok\":true,\"slot\":" + targetSlot + ",\"u\":" + u.ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + v.ToString("0.######", CultureInfo.InvariantCulture) + "}";
            }
            List<object> pts = AA("points");
            if (pts == null) return Err("E_PARAM", "缺少 points 数组");
            List<float[]> uvs = new List<float[]>();
            int skipped = 0;
            for (int i = 0; i < pts.Count; ++i)
            {
                float u = 0, v = 0; int sl = -1;
                Dictionary<string, object> pt = pts[i] as Dictionary<string, object>;
                if (pt != null)
                {
                    if (pt.ContainsKey("x") && pt.ContainsKey("y"))
                    {
                        if (Wt.wt_test_pick(ctx, (int)Math.Round(ToD(pt["x"], 0)), (int)Math.Round(ToD(pt["y"], 0)), out u, out v, out sl) == 0) { ++skipped; continue; }
                    }
                    else if (pt.ContainsKey("u") && pt.ContainsKey("v"))
                    {
                        u = (float)ToD(pt["u"], 0); v = (float)ToD(pt["v"], 0);
                        sl = pt.ContainsKey("slot") ? ResolveSlotFlexible(pt["slot"], targetSlot) : targetSlot;
                    }
                    else { ++skipped; continue; }
                }
                else if (pts[i] is List<object>)
                {
                    List<object> la = (List<object>)pts[i];
                    if (la.Count >= 2)
                    {
                        // [x,y] 屏幕坐标（拾取到的槽位必须与目标槽位一致）
                        if (Wt.wt_test_pick(ctx, (int)Math.Round(ToD(la[0], 0)), (int)Math.Round(ToD(la[1], 0)), out u, out v, out sl) == 0) { ++skipped; continue; }
                    }
                    else { ++skipped; continue; }
                }
                else { ++skipped; continue; }
                if (sl != targetSlot) { ++skipped; continue; }
                uvs.Add(new float[] { u, v });
            }
            if (uvs.Count == 0) return Err("E_PICK", "points 中没有命中目标槽位 " + targetSlot + " 的有效点（跳过 " + skipped + " 点）");
            if (Wt.wt_slot_active(ctx) != targetSlot) Wt.wt_slot_select(ctx, targetSlot);
            int seg = 0;
            Wt.wt_stroke_begin(ctx);
            if (uvs.Count == 1) { Wt.wt_stroke_uv(ctx, uvs[0][0], uvs[0][1], uvs[0][0], uvs[0][1]); seg = 1; }
            for (int i = 1; i < uvs.Count; ++i)
            {
                Wt.wt_stroke_uv(ctx, uvs[i - 1][0], uvs[i - 1][1], uvs[i][0], uvs[i][1]);
                seg++;
            }
            Wt.wt_stroke_end(ctx);
            Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
            return "{\"ok\":true,\"segments\":" + seg + ",\"points\":" + uvs.Count + ",\"skipped\":" + skipped + ",\"slot\":" + targetSlot + ",\"blur\":" + (isBlur ? "true" : "false") + "}";
        }

        // ---------------- canvas / texture ----------------
        string AgentApplyImage(bool projectMode)
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            string err;
            Bitmap bmp = BitmapFromDataOrPath("path", "base64", "dataUrl", out err);
            if (bmp == null)
            {
                // paint.project 可能带 views[0].imageData / pngBase64
                List<object> views = AA("views");
                if (views != null && views.Count > 0)
                {
                    Dictionary<string, object> v0 = views[0] as Dictionary<string, object>;
                    if (v0 != null)
                    {
                        string b64 = null;
                        string[] keys = { "imageData", "dataUrl", "pngBase64", "png", "image" };
                        foreach (string k in keys) if (v0.ContainsKey(k) && v0[k] != null) { b64 = v0[k].ToString(); break; }
                        if (b64 != null)
                        {
                            try
                            {
                                int comma = b64.IndexOf(',');
                                if (b64.StartsWith("data:") && comma > 0) b64 = b64.Substring(comma + 1);
                                using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(b64))) bmp = new Bitmap(ms);
                                err = "";
                            }
                            catch (Exception ex) { err = ex.Message; }
                        }
                    }
                }
            }
            if (bmp == null) return Err("E_PARAM", "缺少图片数据：" + err);
            try
            {
                int slot = ResolveSlotIndex(AH("slot") ? AN("slot", Wt.wt_slot_active(ctx)) : Wt.wt_slot_active(ctx));
                if (slot < 0) slot = Wt.wt_slot_active(ctx);
                int layer = AH("layer") || AH("layerId") ? (int)Math.Round(AH("layer") ? AN("layer", 1) : ParseLayerId(AS("layerId", "1"))) : Math.Max(1, Wt.wt_layer_active(ctx));
                if (layer < 1) layer = 1;
                int sw = 0, sh = 0; StringBuilder nb = new StringBuilder(160); Wt.wt_slot_info(ctx, slot, nb, 160, out sw, out sh);
                byte[] bgra = BitmapToBgra(bmp, sw, sh);
                int ok = Wt.wt_layer_set_pixels_bgra(ctx, slot, layer, sw, sh, bgra);
                if (ok == 0) return Err("E_APPLY", "写入图层失败");
                Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
                return "{\"ok\":true,\"applied\":true,\"slot\":" + slot + ",\"layer\":" + layer + ",\"width\":" + sw + ",\"height\":" + sh + ",\"projectMode\":" + (projectMode ? "true" : "false") + (projectMode ? ",\"note\":\"桌面版用首个视图整图写入当前图层近似正交投影\"" : "") + "}";
            }
            finally { try { bmp.Dispose(); } catch { } }
        }
        string AgentTextureGet()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = ResolveSlotIndex(AH("slot") ? AN("slot", Wt.wt_slot_active(ctx)) : Wt.wt_slot_active(ctx));
            if (slot < 0) slot = Wt.wt_slot_active(ctx);
            int w = 0, h = 0; StringBuilder nb = new StringBuilder(160); Wt.wt_slot_info(ctx, slot, nb, 160, out w, out h);
            byte[] buf = new byte[w * h * 4];
            int ow = 0, oh = 0;
            int ok = Wt.wt_grab_slot_bgra(ctx, slot, buf, buf.Length, out ow, out oh);
            if (ok == 0) return Err("E_GRAB", "读取贴图失败");
            int maxSize = (int)AN("maxSize", AN("size", 0));
            bool omitData = AB("omitData", false);
            using (Bitmap bmp = new Bitmap(ow, oh, PixelFormat.Format32bppArgb))
            {
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, ow, oh), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try { for (int y = 0; y < oh; ++y) System.Runtime.InteropServices.Marshal.Copy(buf, y * ow * 4, IntPtr.Add(bd.Scan0, y * bd.Stride), ow * 4); }
                finally { bmp.UnlockBits(bd); }
                if (maxSize > 0 && maxSize < Math.Max(ow, oh))
                {
                    float sc = (float)maxSize / Math.Max(ow, oh);
                    int nw = Math.Max(1, (int)(ow * sc)), nh = Math.Max(1, (int)(oh * sc));
                    using (Bitmap small = new Bitmap(nw, nh, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(bmp, 0, 0, nw, nh); }
                        string du = omitData ? "" : DataUrlFromBitmap(small, System.Drawing.Imaging.ImageFormat.Png);
                        return "{\"ok\":true,\"slot\":" + slot + ",\"slotName\":" + JStr2(nb.ToString()) + ",\"width\":" + nw + ",\"height\":" + nh + ",\"composite\":true,\"omitData\":" + (omitData ? "true" : "false") + ",\"dataUrl\":" + JStr2(du) + ",\"dataURL\":" + JStr2(du) + "}";
                    }
                }
                string url = omitData ? "" : DataUrlFromBitmap(bmp, System.Drawing.Imaging.ImageFormat.Png);
                return "{\"ok\":true,\"slot\":" + slot + ",\"slotName\":" + JStr2(nb.ToString()) + ",\"width\":" + ow + ",\"height\":" + oh + ",\"composite\":true,\"omitData\":" + (omitData ? "true" : "false") + ",\"dataUrl\":" + JStr2(url) + ",\"dataURL\":" + JStr2(url) + "}";
            }
        }

        // ================= v25：Agent 贴图修改 / 验证 / UV 岛与重叠面查询 =================
        int TexLayerRead(bool defaultComposite)
        {
            if (!AH("layer") && !AH("layerId")) return defaultComposite ? 0 : Math.Max(1, Wt.wt_layer_active(ctx));
            if (AH("layer"))
            {
                object raw = AG("layer");
                string s = raw as string;
                if (s != null)
                {
                    string t = s.Trim().ToLowerInvariant();
                    if (t == "active" || t == "current") return Math.Max(1, Wt.wt_layer_active(ctx));
                    if (t == "composite" || t == "merged" || t == "all" || t == "0") return 0;
                    int li; if (int.TryParse(t, out li)) return li;
                }
                else if (raw is double) return (int)Math.Round((double)raw);
            }
            if (AH("layerId")) return ParseLayerId(AS("layerId", ""));
            return defaultComposite ? 0 : Math.Max(1, Wt.wt_layer_active(ctx));
        }
        byte[] ReadTexPixels(int slot, int layer, out int W, out int H)
        {
            W = 0; H = 0;
            StringBuilder nb = new StringBuilder(160);
            Wt.wt_slot_info(ctx, slot, nb, 160, out W, out H);
            if (W < 1 || H < 1) return null;
            byte[] buf = new byte[W * H * 4];
            int gw = 0, gh = 0;
            if (layer >= 1)
            {
                if (Wt.wt_grab_layer_bgra(ctx, slot, layer, buf, buf.Length, out gw, out gh) == 0) return null;
            }
            else
            {
                if (Wt.wt_grab_slot_bgra(ctx, slot, buf, buf.Length, out gw, out gh) == 0) return null;
            }
            return buf;
        }
        static string BgraHex(byte[] px, int off, bool withAlpha)
        {
            if (withAlpha) return "#" + px[off + 2].ToString("X2") + px[off + 1].ToString("X2") + px[off].ToString("X2") + px[off + 3].ToString("X2");
            return "#" + px[off + 2].ToString("X2") + px[off + 1].ToString("X2") + px[off].ToString("X2");
        }
        static uint BgraHash(byte[] b)
        {
            uint h = 2166136261u;
            for (int i = 0; i < b.Length; ++i) { h ^= b[i]; h *= 16777619u; }
            return h;
        }
        bool TryParseColor(object raw, out Color col)
        {
            col = Color.Black;
            if (raw == null) return false;
            string s = raw as string;
            if (s != null)
            {
                s = s.Trim();
                if (s == "") return false;
                if (s[0] == '#')
                {
                    string h = s.Substring(1);
                    if (h.Length == 3) h = "" + h[0] + h[0] + h[1] + h[1] + h[2] + h[2];
                    if (h.Length == 6 || h.Length == 8)
                    {
                        try
                        {
                            int r = Convert.ToInt32(h.Substring(0, 2), 16), g = Convert.ToInt32(h.Substring(2, 2), 16), b = Convert.ToInt32(h.Substring(4, 2), 16);
                            int a = h.Length == 8 ? Convert.ToInt32(h.Substring(6, 2), 16) : 255;
                            col = Color.FromArgb(a, r, g, b); return true;
                        }
                        catch { return false; }
                    }
                    return false;
                }
                Color named = Color.FromName(s);
                if (named.IsKnownColor) { col = named; return true; }
                return false;
            }
            List<object> la = raw as List<object>;
            if (la != null && la.Count >= 3)
            {
                int r = Math.Max(0, Math.Min(255, (int)Math.Round(ToD(la[0], 0)))), g = Math.Max(0, Math.Min(255, (int)Math.Round(ToD(la[1], 0)))), b = Math.Max(0, Math.Min(255, (int)Math.Round(ToD(la[2], 0))));
                int a = la.Count >= 4 ? Math.Max(0, Math.Min(255, (int)Math.Round(ToD(la[3], 255)))) : 255;
                col = Color.FromArgb(a, r, g, b); return true;
            }
            Dictionary<string, object> d = raw as Dictionary<string, object>;
            if (d != null && d.ContainsKey("r"))
            {
                int r = (int)Math.Max(0, Math.Min(255, ToD(d["r"], 0))), g = (int)Math.Max(0, Math.Min(255, ToD(d.ContainsKey("g") ? d["g"] : 0, 0))), b = (int)Math.Max(0, Math.Min(255, ToD(d.ContainsKey("b") ? d["b"] : 0, 0)));
                int a = d.ContainsKey("a") ? (int)Math.Max(0, Math.Min(255, ToD(d["a"], 255))) : 255;
                col = Color.FromArgb(a, r, g, b); return true;
            }
            return false;
        }
        double ToAlpha01(object raw, double def)
        {
            if (raw == null) return def;
            double v = ToD(raw, def * 100);
            if (v > 1.0) v /= 100.0;
            return Math.Max(0.0, Math.Min(1.0, v));
        }
        Color WithAlpha(Color c, double factor)
        {
            int a = (int)Math.Round(c.A * Math.Max(0, Math.Min(1, factor)));
            return Color.FromArgb(a, c.R, c.G, c.B);
        }
        byte[] BgraFromBitmapExact(Bitmap bmp, int w, int h)
        {
            byte[] outBuf = new byte[w * h * 4];
            using (Bitmap copy = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(copy)) { g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; g.DrawImage(bmp, 0, 0, w, h); }
                BitmapData bd = copy.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try { for (int y = 0; y < h; ++y) Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), outBuf, y * w * 4, w * 4); }
                finally { copy.UnlockBits(bd); }
            }
            return outBuf;
        }
        Bitmap BitmapFromPixels(byte[] bgra, int w, int h)
        {
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try { for (int y = 0; y < h; ++y) Marshal.Copy(bgra, y * w * 4, IntPtr.Add(bd.Scan0, y * bd.Stride), w * 4); }
            finally { bmp.UnlockBits(bd); }
            return bmp;
        }

        string AgentTextureProbe()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = SlotArg(Wt.wt_slot_active(ctx));
            if (slot < 0) return Err("E_PARAM", "槽位不存在");
            int layer = TexLayerRead(true);
            int W = 0, H = 0; byte[] px = ReadTexPixels(slot, layer, out W, out H);
            if (px == null) return Err("E_GRAB", "读取贴图失败（图层不存在？）");
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"slot\":").Append(slot).Append(",\"slotName\":").Append(JStr2(SlotName(slot) ?? "")).Append(",\"layer\":").Append(layer).Append(",\"composite\":").Append(layer == 0 ? "true" : "false").Append(",\"width\":").Append(W).Append(",\"height\":").Append(H).Append(",\"samples\":[");
            List<object> pts = AA("points");
            if (pts == null && (AH("u") || AH("v") || AH("x") || AH("y")))
            {
                pts = new List<object>();
                Dictionary<string, object> one = new Dictionary<string, object>();
                foreach (string k in new string[] { "u", "v", "x", "y" }) if (AH(k)) one[k] = AG(k);
                pts.Add(one);
            }
            int n = 0;
            if (pts != null)
            {
                for (int i = 0; i < pts.Count; ++i)
                {
                    int x = -1, y = -1; double u = 0, v = 0;
                    Dictionary<string, object> d = pts[i] as Dictionary<string, object>;
                    List<object> la = pts[i] as List<object>;
                    if (d != null)
                    {
                        if (d.ContainsKey("u") || d.ContainsKey("v")) { u = ToD(d.ContainsKey("u") ? d["u"] : 0, 0); v = ToD(d.ContainsKey("v") ? d["v"] : 0, 0); x = (int)Math.Floor(u * W); y = (int)Math.Floor(v * H); }
                        else if (d.ContainsKey("x") && d.ContainsKey("y")) { x = (int)Math.Floor(ToD(d["x"], 0)); y = (int)Math.Floor(ToD(d["y"], 0)); u = W > 0 ? (x + 0.5) / W : 0; v = H > 0 ? (y + 0.5) / H : 0; }
                        else continue;
                    }
                    else if (la != null && la.Count >= 2) { x = (int)Math.Floor(ToD(la[0], 0)); y = (int)Math.Floor(ToD(la[1], 0)); u = W > 0 ? (x + 0.5) / W : 0; v = H > 0 ? (y + 0.5) / H : 0; }
                    else continue;
                    bool inside = x >= 0 && x < W && y >= 0 && y < H;
                    int cx = Math.Max(0, Math.Min(W - 1, x)), cy = Math.Max(0, Math.Min(H - 1, y));
                    int off = (cy * W + cx) * 4;
                    if (n > 0) sb.Append(',');
                    sb.Append("{\"u\":").Append(u.ToString("0.######", CultureInfo.InvariantCulture)).Append(",\"v\":").Append(v.ToString("0.######", CultureInfo.InvariantCulture));
                    sb.Append(",\"x\":").Append(x).Append(",\"y\":").Append(y).Append(",\"inside\":").Append(inside ? "true" : "false");
                    sb.Append(",\"hex\":").Append(JStr2(BgraHex(px, off, false))).Append(",\"hexa\":").Append(JStr2(BgraHex(px, off, true)));
                    sb.Append(",\"rgba\":[").Append(px[off + 2]).Append(',').Append(px[off + 1]).Append(',').Append(px[off]).Append(',').Append(px[off + 3]).Append("]}");
                    n++;
                }
            }
            sb.Append("]");
            Dictionary<string, object> rect = AO("rect");
            if (rect != null)
            {
                int rx = 0, ry = 0, rw = W, rh = H;
                if (rect.ContainsKey("u") || rect.ContainsKey("u0"))
                {
                    double u0 = ToD(rect.ContainsKey("u0") ? rect["u0"] : rect["u"], 0), v0 = ToD(rect.ContainsKey("v0") ? rect["v0"] : rect["v"], 0);
                    double u1 = rect.ContainsKey("u1") ? ToD(rect["u1"], 1) : (rect.ContainsKey("uw") ? u0 + ToD(rect["uw"], 0) : 1);
                    double v1 = rect.ContainsKey("v1") ? ToD(rect["v1"], 1) : (rect.ContainsKey("vh") ? v0 + ToD(rect["vh"], 0) : 1);
                    rx = (int)Math.Floor(u0 * W); ry = (int)Math.Floor(v0 * H); rw = Math.Max(1, (int)Math.Ceiling((u1 - u0) * W)); rh = Math.Max(1, (int)Math.Ceiling((v1 - v0) * H));
                }
                else if (rect.ContainsKey("x")) { rx = (int)Math.Floor(ToD(rect["x"], 0)); ry = (int)Math.Floor(ToD(rect.ContainsKey("y") ? rect["y"] : 0, 0)); rw = (int)Math.Max(1, ToD(rect.ContainsKey("w") ? rect["w"] : W, W)); rh = (int)Math.Max(1, ToD(rect.ContainsKey("h") ? rect["h"] : H, H)); }
                rx = Math.Max(0, Math.Min(W - 1, rx)); ry = Math.Max(0, Math.Min(H - 1, ry));
                int rx1 = Math.Max(rx + 1, Math.Min(W, rx + rw)), ry1 = Math.Max(ry + 1, Math.Min(H, ry + rh));
                long sumR = 0, sumG = 0, sumB = 0, sumA = 0, cnt = 0, nonTrans = 0, opaque = 0; int minR = 255, minG = 255, minB = 255, minA = 255, maxR = 0, maxG = 0, maxB = 0, maxA = 0;
                for (int y = ry; y < ry1; ++y) for (int x = rx; x < rx1; ++x)
                {
                    int off = (y * W + x) * 4; int b = px[off], g = px[off + 1], r = px[off + 2], a = px[off + 3];
                    sumR += r; sumG += g; sumB += b; sumA += a; cnt++;
                    if (a > 0) nonTrans++; if (a == 255) opaque++;
                    if (r < minR) minR = r; if (g < minG) minG = g; if (b < minB) minB = b; if (a < minA) minA = a;
                    if (r > maxR) maxR = r; if (g > maxG) maxG = g; if (b > maxB) maxB = b; if (a > maxA) maxA = a;
                }
                if (cnt > 0)
                {
                    sb.Append(",\"rect\":{\"x\":").Append(rx).Append(",\"y\":").Append(ry).Append(",\"w\":").Append(rx1 - rx).Append(",\"h\":").Append(ry1 - ry);
                    sb.Append(",\"pixels\":").Append(cnt).Append(",\"nonTransparent\":").Append(nonTrans).Append(",\"opaque\":").Append(opaque);
                    sb.Append(",\"mean\":[").Append(sumR / cnt).Append(',').Append(sumG / cnt).Append(',').Append(sumB / cnt).Append(',').Append(sumA / cnt).Append(']');
                    sb.Append(",\"min\":[").Append(minR).Append(',').Append(minG).Append(',').Append(minB).Append(',').Append(minA).Append(']');
                    sb.Append(",\"max\":[").Append(maxR).Append(',').Append(maxG).Append(',').Append(maxB).Append(',').Append(maxA).Append("]}");
                }
            }
            sb.Append("}");
            return sb.ToString();
        }

        string AgentTextureStats()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = SlotArg(Wt.wt_slot_active(ctx));
            if (slot < 0) return Err("E_PARAM", "槽位不存在");
            int layer = TexLayerRead(true);
            if (layer >= Math.Max(1, Wt.wt_layer_count(ctx))) return Err("E_PARAM", "图层不存在");
            int W = 0, H = 0; byte[] px = ReadTexPixels(slot, layer, out W, out H);
            if (px == null) return Err("E_GRAB", "读取贴图失败");
            long n = (long)W * H, nonTrans = 0, opaque = 0, sumR = 0, sumG = 0, sumB = 0, sumA = 0;
            int maxA = 0;
            for (long i = 0; i < n; ++i)
            {
                int off = (int)(i * 4); int b = px[off], g = px[off + 1], r = px[off + 2], a = px[off + 3];
                if (a > 0) { nonTrans++; sumR += r; sumG += g; sumB += b; sumA += a; }
                if (a == 255) opaque++;
                if (a > maxA) maxA = a;
            }
            double denom = Math.Max(1, nonTrans);
            return "{\"ok\":true,\"slot\":" + slot + ",\"slotName\":" + JStr2(SlotName(slot) ?? "") + ",\"layer\":" + layer + ",\"composite\":" + (layer == 0 ? "true" : "false") + ",\"width\":" + W + ",\"height\":" + H + ",\"pixels\":" + n + ",\"nonTransparent\":" + nonTrans + ",\"opaque\":" + opaque + ",\"alphaCoverage\":" + ((double)nonTrans / n).ToString("0.######", CultureInfo.InvariantCulture) + ",\"maxAlpha\":" + maxA + ",\"meanVisible\":[" + (sumR / denom).ToString("0.##", CultureInfo.InvariantCulture) + "," + (sumG / denom).ToString("0.##", CultureInfo.InvariantCulture) + "," + (sumB / denom).ToString("0.##", CultureInfo.InvariantCulture) + "," + (sumA / denom).ToString("0.##", CultureInfo.InvariantCulture) + "],\"hash\":" + JStr2(BgraHash(px).ToString("X8")) + "}";
        }

        string AgentTextureEdit()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = SlotArg(Wt.wt_slot_active(ctx));
            if (slot < 0) return Err("E_PARAM", "槽位不存在");
            int layer = TexLayerRead(false);
            if (layer < 1) return Err("E_PARAM", "底图层（layer 0）只读，texture.edit 只能修改绘画图层（layer >= 1）");
            if (layer > 15) return Err("E_PARAM", "layer 超出范围");
            int layerCountNow = Wt.wt_layer_count(ctx);
            int guard = 0;
            while (Wt.wt_layer_count(ctx) <= layer && guard < 16) { LayerAdd(); guard++; }
            List<object> ops = AA("ops");
            if (ops == null && AH("op"))
            {
                ops = new List<object>();
                Dictionary<string, object> one = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in agentArgs) one[kv.Key] = kv.Value;
                ops.Add(one);
            }
            if (ops == null || ops.Count == 0) return Err("E_PARAM", "缺少 ops 数组（绘制操作列表）");
            int W = 0, H = 0; byte[] oldPx = ReadTexPixels(slot, layer, out W, out H);
            if (oldPx == null) return Err("E_GRAB", "读取图层失败");
            byte[] newPx;
            int applied = 0; List<string> opErrors = new List<string>();
            using (Bitmap bmp = BitmapFromPixels(oldPx, W, H))
            {
                foreach (object oo in ops)
                {
                    Dictionary<string, object> op = oo as Dictionary<string, object>;
                    if (op == null) { opErrors.Add("op 不是对象"); continue; }
                    Dictionary<string, object> p = op;
                    if (op.ContainsKey("params") && op["params"] is Dictionary<string, object>)
                    {
                        p = new Dictionary<string, object>();
                        foreach (KeyValuePair<string, object> kv in op) p[kv.Key] = kv.Value;
                        foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)op["params"]) p[kv.Key] = kv.Value;
                    }
                    string kind = (p.ContainsKey("op") ? p["op"] : (p.ContainsKey("type") ? p["type"] : p.ContainsKey("cmd") ? p["cmd"] : "")).ToString().Trim().ToLowerInvariant();
                    bool uv = (p.ContainsKey("space") && p["space"].ToString().ToLowerInvariant() == "uv");
                    double ax = uv ? W : 1.0, ay = uv ? H : 1.0;
                    double alpha = p.ContainsKey("alpha") ? ToAlpha01(p["alpha"], 1.0) : (p.ContainsKey("opacity") ? ToAlpha01(p["opacity"], 1.0) : 1.0);
                    try
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.PixelOffsetMode = PixelOffsetMode.Half;
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            if (kind == "rect" || kind == "roundrect" || kind == "box")
                            {
                                double wRaw = p.ContainsKey("w") ? ToD(p["w"], 0) : (p.ContainsKey("width") ? ToD(p["width"], 0) : 0);
                                double hRaw = p.ContainsKey("h") ? ToD(p["h"], 0) : (p.ContainsKey("height") ? ToD(p["height"], 0) : 0);
                                float rx = (float)(ToD(p["x"], 0) * ax), ry = (float)(ToD(p["y"], 0) * ay), rw = (float)(wRaw * ax), rh = (float)(hRaw * ay);
                                float rad = (float)(p.ContainsKey("radius") ? ToD(p["radius"], 0) * (uv ? W : 1) : 0);
                                Object fillRaw = p.ContainsKey("fill") ? p["fill"] : (p.ContainsKey("color") ? p["color"] : null);
                                Color fc;
                                if (fillRaw != null && TryParseColor(fillRaw, out fc))
                                {
                                    using (SolidBrush br = new SolidBrush(WithAlpha(fc, alpha)))
                                    {
                                        if (rad > 0.5f)
                                        {
                                            float d = Math.Min(rad * 2, Math.Min(rw, rh));
                                            using (GraphicsPath gp = new GraphicsPath())
                                            {
                                                gp.AddArc(rx, ry, d, d, 180, 90); gp.AddArc(rx + rw - d, ry, d, d, 270, 90);
                                                gp.AddArc(rx + rw - d, ry + rh - d, d, d, 0, 90); gp.AddArc(rx, ry + rh - d, d, d, 90, 90); gp.CloseFigure();
                                                g.FillPath(br, gp);
                                            }
                                        }
                                        else g.FillRectangle(br, rx, ry, rw, rh);
                                    }
                                }
                                Object strokeRaw = p.ContainsKey("stroke") ? p["stroke"] : null; Color sc;
                                if (strokeRaw != null && TryParseColor(strokeRaw, out sc))
                                {
                                    float swd = (float)Math.Max(1, ToD(p.ContainsKey("strokeWidth") ? p["strokeWidth"] : 2, 2));
                                    using (Pen pen = new Pen(WithAlpha(sc, alpha), swd)) g.DrawRectangle(pen, rx, ry, rw, rh);
                                }
                            }
                            else if (kind == "line" || kind == "polyline")
                            {
                                List<object> pts = p.ContainsKey("points") ? p["points"] as List<object> : null;
                                Color lineCol; if (!TryParseColor(p.ContainsKey("color") ? p["color"] : (p.ContainsKey("stroke") ? p["stroke"] : "#000000"), out lineCol)) lineCol = Color.Black;
                                float lw = (float)Math.Max(1, ToD(p.ContainsKey("width") ? p["width"] : (p.ContainsKey("size") ? p["size"] : 4), 4));
                                List<PointF> pf = new List<PointF>();
                                if (pts != null) foreach (object pt in pts)
                                {
                                    List<object> la = pt as List<object>;
                                    if (la != null && la.Count >= 2) pf.Add(new PointF((float)(ToD(la[0], 0) * ax), (float)(ToD(la[1], 0) * ay)));
                                }
                                else if (p.ContainsKey("x1") && p.ContainsKey("y1") && p.ContainsKey("x2") && p.ContainsKey("y2"))
                                {
                                    pf.Add(new PointF((float)(ToD(p["x1"], 0) * ax), (float)(ToD(p["y1"], 0) * ay)));
                                    pf.Add(new PointF((float)(ToD(p["x2"], 0) * ax), (float)(ToD(p["y2"], 0) * ay)));
                                }
                                bool closed = p.ContainsKey("closed") && ToD(p["closed"], 0) != 0;
                                if (pf.Count >= 2)
                                {
                                    using (Pen pen = new Pen(WithAlpha(lineCol, alpha), lw))
                                    {
                                        pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                                        if (closed) g.DrawPolygon(pen, pf.ToArray()); else g.DrawLines(pen, pf.ToArray());
                                    }
                                }
                                else if (pf.Count == 1)
                                {
                                    using (SolidBrush br = new SolidBrush(WithAlpha(lineCol, alpha))) g.FillEllipse(br, pf[0].X - lw / 2, pf[0].Y - lw / 2, lw, lw);
                                }
                            }
                            else if (kind == "polygon" || kind == "poly")
                            {
                                List<object> pts = p["points"] as List<object>;
                                List<PointF> pf = new List<PointF>();
                                if (pts != null) foreach (object pt in pts)
                                {
                                    List<object> la = pt as List<object>;
                                    if (la != null && la.Count >= 2) pf.Add(new PointF((float)(ToD(la[0], 0) * ax), (float)(ToD(la[1], 0) * ay)));
                                    Dictionary<string, object> pd = pt as Dictionary<string, object>;
                                    if (pd != null && pd.ContainsKey("x")) pf.Add(new PointF((float)(ToD(pd["x"], 0) * ax), (float)(ToD(pd.ContainsKey("y") ? pd["y"] : 0, 0) * ay)));
                                }
                                if (pf.Count >= 3)
                                {
                                    Color fc; Object fr = p.ContainsKey("fill") ? p["fill"] : (p.ContainsKey("color") ? p["color"] : null);
                                    if (fr != null && TryParseColor(fr, out fc)) using (SolidBrush br = new SolidBrush(WithAlpha(fc, alpha))) g.FillPolygon(br, pf.ToArray());
                                    Color sc; Object sr = p.ContainsKey("stroke") ? p["stroke"] : null;
                                    if (sr != null && TryParseColor(sr, out sc)) { float swd = (float)Math.Max(1, ToD(p.ContainsKey("strokeWidth") ? p["strokeWidth"] : 2, 2)); using (Pen pen = new Pen(WithAlpha(sc, alpha), swd)) { pen.LineJoin = LineJoin.Round; g.DrawPolygon(pen, pf.ToArray()); } }
                                }
                            }
                            else if (kind == "circle" || kind == "ellipse" || kind == "dot")
                            {
                                float cx = (float)(ToD(p.ContainsKey("cx") ? p["cx"] : p.ContainsKey("x") ? p["x"] : 0, 0) * ax);
                                float cy = (float)(ToD(p.ContainsKey("cy") ? p["cy"] : p.ContainsKey("y") ? p["y"] : 0, 0) * ay);
                                float rr = (float)(ToD(p.ContainsKey("r") ? p["r"] : p.ContainsKey("radius") ? p["radius"] : 0, 0) * (uv ? W : 1));
                                float rw2 = p.ContainsKey("rx") ? (float)(ToD(p["rx"], 0) * ax) : rr, rh2 = p.ContainsKey("ry") ? (float)(ToD(p["ry"], 0) * ay) : rr;
                                Color fc; Object fr = p.ContainsKey("fill") ? p["fill"] : (p.ContainsKey("color") ? p["color"] : null);
                                if (fr != null && TryParseColor(fr, out fc)) using (SolidBrush br = new SolidBrush(WithAlpha(fc, alpha))) g.FillEllipse(br, cx - rw2, cy - rh2, rw2 * 2, rh2 * 2);
                                Color sc; Object sr = p.ContainsKey("stroke") ? p["stroke"] : null;
                                if (sr != null && TryParseColor(sr, out sc)) { float swd = (float)Math.Max(1, ToD(p.ContainsKey("strokeWidth") ? p["strokeWidth"] : 2, 2)); using (Pen pen = new Pen(WithAlpha(sc, alpha), swd)) g.DrawEllipse(pen, cx - rw2, cy - rh2, rw2 * 2, rh2 * 2); }
                            }
                            else if (kind == "text")
                            {
                                string txt = p.ContainsKey("text") ? (p["text"] == null ? "" : p["text"].ToString()) : "";
                                if (txt != "") {
                                    float size = (float)Math.Max(4, ToD(p.ContainsKey("size") ? p["size"] : (p.ContainsKey("fontSize") ? p["fontSize"] : 40), 40));
                                    string fontName = p.ContainsKey("font") ? p["font"].ToString() : "Microsoft YaHei";
                                    bool bold = p.ContainsKey("bold") && ToD(p["bold"], 0) != 0, italic = p.ContainsKey("italic") && ToD(p["italic"], 0) != 0;
                                    Color fc; if (!TryParseColor(p.ContainsKey("color") ? p["color"] : (p.ContainsKey("fill") ? p["fill"] : "#FFFFFF"), out fc)) fc = Color.White;
                                    fc = WithAlpha(fc, alpha);
                                    float tx = (float)(ToD(p.ContainsKey("x") ? p["x"] : 0, 0) * ax), ty = (float)(ToD(p.ContainsKey("y") ? p["y"] : 0, 0) * ay);
                                    string align = (p.ContainsKey("align") ? p["align"].ToString() : "left").ToLowerInvariant();
                                    FontFamily fam = null; bool ownFam = false;
                                    try { fam = new FontFamily(fontName); ownFam = true; } catch { fam = FontFamily.GenericSansSerif; }
                                    try
                                    {
                                        using (GraphicsPath gp = new GraphicsPath())
                                        {
                                            int style = (bold ? (int)FontStyle.Bold : 0) | (italic ? (int)FontStyle.Italic : 0);
                                            StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone();
                                            sf.FormatFlags |= StringFormatFlags.NoClip;
                                            gp.AddString(txt, fam, style, size, new PointF(0, 0), sf);
                                            RectangleF gb = gp.GetBounds();
                                            float ox = align == "center" ? -gb.X - gb.Width / 2f : (align == "right" ? -gb.X - gb.Width : -gb.X);
                                            float oy = -gb.Y;
                                            using (Matrix mx = new Matrix()) { mx.Translate(tx + ox, ty + oy); gp.Transform(mx); }
                                            Object orRaw = p.ContainsKey("outline") ? p["outline"] : (p.ContainsKey("outlineColor") ? p["outlineColor"] : null);
                                            Color oc;
                                            if (orRaw != null && TryParseColor(orRaw, out oc))
                                            {
                                                float ow = (float)Math.Max(1, ToD(p.ContainsKey("outlineWidth") ? p["outlineWidth"] : 3, 3));
                                                using (Pen pen = new Pen(WithAlpha(oc, alpha), ow)) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, gp); }
                                            }
                                            using (SolidBrush br = new SolidBrush(fc)) g.FillPath(br, gp);
                                            sf.Dispose();
                                        }
                                    }
                                    finally { if (ownFam) { try { fam.Dispose(); } catch { } } }
                                }
                            }
                            else if (kind == "image" || kind == "paste")
                            {
                                string b64 = null;
                                foreach (string k in new string[] { "imageData", "dataUrl", "pngBase64", "base64", "image", "path", "file" })
                                {
                                    if (p.ContainsKey(k) && p[k] != null && p[k].ToString() != "") { b64 = p[k].ToString(); break; }
                                }
                                if (b64 != null)
                                {
                                    Bitmap src = null;
                                    try
                                    {
                                        if (b64.StartsWith("data:") || (!File.Exists(b64) && b64.Length > 100))
                                        {
                                            string tmpb = b64; int comma = tmpb.IndexOf(','); if (tmpb.StartsWith("data:") && comma > 0) tmpb = tmpb.Substring(comma + 1);
                                            using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(tmpb))) src = new Bitmap(ms);
                                        }
                                        else src = new Bitmap(b64);
                                    }
                                    catch (Exception ex) { opErrors.Add("image 读取失败: " + ex.Message); src = null; }
                                    if (src != null)
                                    {
                                        try
                                        {
                                            float ix = (float)(ToD(p.ContainsKey("x") ? p["x"] : 0, 0) * ax), iy = (float)(ToD(p.ContainsKey("y") ? p["y"] : 0, 0) * ay);
                                            float iw = p.ContainsKey("w") ? (float)(ToD(p["w"], 0) * ax) : (p.ContainsKey("width") ? (float)(ToD(p["width"], 0) * (uv ? W : 1)) : src.Width);
                                            float ih = p.ContainsKey("h") ? (float)(ToD(p["h"], 0) * ay) : (p.ContainsKey("height") ? (float)(ToD(p["height"], 0) * (uv ? H : 1)) : src.Height);
                                            float rot = (float)ToD(p.ContainsKey("rotation") ? p["rotation"] : (p.ContainsKey("rot") ? p["rot"] : 0), 0);
                                            float opa = (float)(p.ContainsKey("opacity") ? ToAlpha01(p["opacity"], 1.0) : alpha);
                                            System.Drawing.Imaging.ImageAttributes ia2 = null;
                                            if (opa < 0.999f)
                                            {
                                                ia2 = new System.Drawing.Imaging.ImageAttributes();
                                                System.Drawing.Imaging.ColorMatrix cm = new System.Drawing.Imaging.ColorMatrix();
                                                cm.Matrix33 = opa; ia2.SetColorMatrix(cm);
                                            }
                                            System.Drawing.Drawing2D.GraphicsState st = g.Save();
                                            if (Math.Abs(rot) > 0.01f) { g.TranslateTransform(ix + iw / 2, iy + ih / 2); g.RotateTransform(rot); g.TranslateTransform(-(ix + iw / 2), -(iy + ih / 2)); }
                                            if (ia2 != null) g.DrawImage(src, new Rectangle((int)Math.Round(ix), (int)Math.Round(iy), (int)Math.Round(iw), (int)Math.Round(ih)), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia2);
                                            else g.DrawImage(src, ix, iy, iw, ih);
                                            g.Restore(st);
                                            if (ia2 != null) ia2.Dispose();
                                        }
                                        finally { src.Dispose(); }
                                    }
                                }
                            }
                            else if (kind == "clearrect" || kind == "erase" || kind == "eraseRect")
                            {
                                float rx = (float)(ToD(p["x"], 0) * ax), ry = (float)(ToD(p["y"], 0) * ay), rw = (float)(ToD(p.ContainsKey("w") ? p["w"] : p["width"], 0) * ax), rh = (float)(ToD(p.ContainsKey("h") ? p["h"] : p["height"], 0) * ay);
                                CompositingMode oldMode = g.CompositingMode; g.CompositingMode = CompositingMode.SourceCopy;
                                using (SolidBrush br = new SolidBrush(Color.FromArgb(0, 0, 0, 0))) g.FillRectangle(br, rx, ry, rw, rh);
                                g.CompositingMode = oldMode;
                            }
                            else if (kind == "replaceColor" || kind == "recolor")
                            {
                                Color fromC, toC;
                                if (!TryParseColor(p["from"], out fromC) || !TryParseColor(p["to"], out toC)) opErrors.Add("replaceColor 缺少 from/to 颜色");
                                else
                                {
                                    int tol = (int)Math.Max(0, ToD(p.ContainsKey("tolerance") ? p["tolerance"] : 24, 24));
                                    int rx0 = 0, ry0 = 0, rx1 = W, ry1 = H;
                                    if (p.ContainsKey("x")) { double rcw = p.ContainsKey("w") ? ToD(p["w"], W) : (p.ContainsKey("width") ? ToD(p["width"], W) : W); double rch = p.ContainsKey("h") ? ToD(p["h"], H) : (p.ContainsKey("height") ? ToD(p["height"], H) : H); rx0 = Math.Max(0, (int)(ToD(p["x"], 0) * ax)); ry0 = Math.Max(0, (int)(ToD(p["y"], 0) * ay)); rx1 = Math.Min(W, rx0 + (int)(rcw * ax)); ry1 = Math.Min(H, ry0 + (int)(rch * ay)); }
                                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                                    try
                                    {
                                        byte[] row = new byte[W * 4];
                                        for (int y = ry0; y < ry1 && y < H; ++y)
                                        {
                                            Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), row, 0, W * 4);
                                            for (int x = rx0; x < rx1 && x < W; ++x)
                                            {
                                                int off = x * 4; int b = row[off], g2 = row[off + 1], r = row[off + 2], a = row[off + 3];
                                                if (a == 0) continue;
                                                if (Math.Abs(r - fromC.R) <= tol && Math.Abs(g2 - fromC.G) <= tol && Math.Abs(b - fromC.B) <= tol)
                                                {
                                                    double t = p.ContainsKey("blend") ? Math.Max(0, Math.Min(1, ToD(p["blend"], 1))) : 1.0;
                                                    row[off] = (byte)Math.Round(b * (1 - t) + toC.B * t); row[off + 1] = (byte)Math.Round(g2 * (1 - t) + toC.G * t); row[off + 2] = (byte)Math.Round(r * (1 - t) + toC.R * t);
                                                    if (fromC.A < 255 || toC.A < 255) row[off + 3] = toC.A;
                                                }
                                            }
                                            Marshal.Copy(row, 0, IntPtr.Add(bd.Scan0, y * bd.Stride), W * 4);
                                        }
                                    }
                                    finally { bmp.UnlockBits(bd); }
                                }
                            }
                            else { opErrors.Add("不支持的 op: " + kind); continue; }
                        }
                        applied++;
                    }
                    catch (Exception ex) { opErrors.Add(kind + ": " + ex.Message); }
                }
                newPx = BgraFromBitmapExact(bmp, W, H);
            }
            if (applied == 0) return Err("E_PARAM", "没有可执行的绘制操作：" + string.Join("；", opErrors.ToArray()));
            int changed = 0, x0 = W, y0 = H, x1 = -1, y1 = -1;
            for (int y = 0; y < H; ++y) for (int x = 0; x < W; ++x)
            {
                int off = (y * W + x) * 4;
                if (newPx[off] != oldPx[off] || newPx[off + 1] != oldPx[off + 1] || newPx[off + 2] != oldPx[off + 2] || newPx[off + 3] != oldPx[off + 3])
                {
                    changed++; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                }
            }
            if (changed == 0) return "{\"ok\":true,\"applied\":" + applied + ",\"slot\":" + slot + ",\"layer\":" + layer + ",\"changedPx\":0,\"note\":\"操作执行成功但像素没有变化\"}";
            int ok = Wt.wt_layer_set_pixels_bgra(ctx, slot, layer, W, H, newPx);
            if (ok == 0) return Err("E_APPLY", "写回图层失败");
            Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
            StringBuilder sbe = new StringBuilder();
            sbe.Append("{\"ok\":true,\"applied\":").Append(applied).Append(",\"slot\":").Append(slot).Append(",\"slotName\":").Append(JStr2(SlotName(slot) ?? "")).Append(",\"layer\":").Append(layer).Append(",\"width\":").Append(W).Append(",\"height\":").Append(H).Append(",\"changedPx\":").Append(changed).Append(",\"bbox\":[").Append(x0).Append(',').Append(y0).Append(',').Append(x1).Append(',').Append(y1).Append("],\"hash\":").Append(JStr2(BgraHash(newPx).ToString("X8")));
            if (opErrors.Count > 0) { sbe.Append(",\"warnings\":["); for (int i = 0; i < opErrors.Count; ++i) { if (i > 0) sbe.Append(','); sbe.Append(JStr2(opErrors[i])); } sbe.Append("]"); }
            sbe.Append("}");
            return sbe.ToString();
        }

        // ================= v26：3D→UV 多视图/多槽位受限投影、溢出清理、3D 拾取详情 =================
        static int AxisIndexOf(object o)
        {
            if (o == null) return -1;
            if (o is double) return (int)Math.Round((double)o);
            string t = o.ToString().Trim().ToLowerInvariant();
            if (t == "x") return 0; if (t == "y") return 1; if (t == "z") return 2;
            int n; if (int.TryParse(t, out n)) return n;
            return -1;
        }
        string PrepareViewPath(Dictionary<string, object> v, List<string> temps)
        {
            string[] pathKeys = { "path", "file", "filePath" };
            foreach (string k in pathKeys)
            {
                if (v.ContainsKey(k) && v[k] != null)
                {
                    string pth = v[k].ToString();
                    if (!string.IsNullOrEmpty(pth) && File.Exists(pth)) return pth;
                }
            }
            string[] dataKeys = { "imageData", "dataUrl", "dataURL", "pngBase64", "png", "image", "base64" };
            foreach (string k in dataKeys)
            {
                if (v.ContainsKey(k) && v[k] != null)
                {
                    string b64 = v[k].ToString();
                    if (string.IsNullOrEmpty(b64)) continue;
                    try
                    {
                        int comma = b64.IndexOf(',');
                        if (b64.StartsWith("data:") && comma > 0) b64 = b64.Substring(comma + 1);
                        byte[] bytes = Convert.FromBase64String(b64.Trim());
                        string tmp = Path.Combine(Path.GetTempPath(), "wt_projview_" + Guid.NewGuid().ToString("N") + ".png");
                        File.WriteAllBytes(tmp, bytes);
                        temps.Add(tmp);
                        return tmp;
                    }
                    catch { }
                }
            }
            return null;
        }
        bool HasAnyViewImage(Dictionary<string, object> v)
        {
            string[] keys = { "imageData", "dataUrl", "dataURL", "pngBase64", "png", "image", "base64", "path", "file", "filePath" };
            foreach (string k in keys) if (v.ContainsKey(k) && v[k] != null) return true;
            return false;
        }
        string AgentUvIslands3D()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = -1;
            if (AH("slot") && AS("slot", "all").ToLowerInvariant() != "all")
            {
                slot = ResolveSlotFlexible(AG("slot"), -1);
                if (slot < 0) return Err("E_PARAM", "槽位不存在");
            }
            int need = Wt.wt_island_geo_json(ctx, slot, null, 0);
            if (need <= 0) return Err("E_STATE", "UV 岛几何查询失败");
            StringBuilder sb = new StringBuilder(need + 32);
            int got = Wt.wt_island_geo_json(ctx, slot, sb, sb.Capacity);
            if (got <= 0) return Err("E_STATE", "UV 岛几何查询失败");
            return sb.ToString();
        }
        string AgentProject3D(bool richApi)
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            List<object> vl = AA("views");
            if (vl == null || vl.Count == 0) return Err("E_PARAM", "缺少 views 数组（每项含 imageData/dataUrl/path 与 dir/hAxis/vAxis/范围）");
            int slotFilter = -1;
            if (AH("slot") && AS("slot", "all").ToLowerInvariant() != "all")
            {
                slotFilter = ResolveSlotFlexible(AG("slot"), -1);
                if (slotFilter < 0) return Err("E_PARAM", "槽位不存在：" + AS("slot", ""));
            }
            else if (AH("slots"))
            {
                List<object> sl = AA("slots");
                if (sl != null && sl.Count == 1) { slotFilter = ResolveSlotFlexible(sl[0], -1); if (slotFilter < 0) return Err("E_PARAM", "槽位不存在"); }
                else if (sl != null && sl.Count > 1) slotFilter = -1;
            }
            float[] mn = new float[3], mx = new float[3];
            Wt.wt_model_bbox(ctx, mn, mx);
            Wt.WtProjViewNative[] arr = new Wt.WtProjViewNative[vl.Count];
            List<IntPtr> allocs = new List<IntPtr>();
            List<string> temps = new List<string>();
            try
            {
                for (int i = 0; i < vl.Count; ++i)
                {
                    Dictionary<string, object> v = vl[i] as Dictionary<string, object>;
                    if (v == null) return Err("E_PARAM", "views[" + i + "] 不是对象");
                    string pth = PrepareViewPath(v, temps);
                    if (pth == null) return Err("E_PARAM", "views[" + i + "] 缺少可读图片（imageData/dataUrl/path）");
                    Wt.WtProjViewNative nv = new Wt.WtProjViewNative();
                    nv.path = Marshal.StringToHGlobalUni(pth); allocs.Add(nv.path);
                    float d0 = 0, d1 = 1, d2 = 0;
                    if (v.ContainsKey("dir"))
                    {
                        object dobj = v["dir"];
                        List<object> da = dobj as List<object>;
                        if (da != null && da.Count >= 3) { d0 = (float)ToD(da[0], 0); d1 = (float)ToD(da[1], 1); d2 = (float)ToD(da[2], 0); }
                        else if (dobj is string)
                        {
                            string ds = ((string)dobj).ToLowerInvariant();
                            if (ds == "left") { d0 = -1; d1 = 0; d2 = 0; }
                            else if (ds == "right") { d0 = 1; d1 = 0; d2 = 0; }
                            else if (ds == "top" || ds == "up") { d0 = 0; d1 = 1; d2 = 0; }
                            else if (ds == "front") { d0 = 0; d1 = 0; d2 = 1; }
                            else if (ds == "back" || ds == "rear") { d0 = 0; d1 = 0; d2 = -1; }
                        }
                    }
                    else if (v.ContainsKey("dirX"))
                    {
                        d0 = (float)ToD(v["dirX"], 0); d1 = (float)ToD(v.ContainsKey("dirY") ? v["dirY"] : 1, 1); d2 = (float)ToD(v.ContainsKey("dirZ") ? v["dirZ"] : 0, 0);
                    }
                    nv.dir0 = d0; nv.dir1 = d1; nv.dir2 = d2;
                    int hi = AxisIndexOf(v.ContainsKey("hAxis") ? v["hAxis"] : (v.ContainsKey("h") ? v["h"] : "x"));
                    if (hi < 0 || hi > 2) return Err("E_PARAM", "views[" + i + "].hAxis 需为 x/y/z");
                    int vi = AxisIndexOf(v.ContainsKey("vAxis") ? v["vAxis"] : (v.ContainsKey("v") ? v["v"] : null));
                    if (vi < 0)
                    {
                        if (hi == 0) vi = Math.Abs(d2) > 0.5f ? 1 : 2; else vi = 1;
                        if (vi == hi) vi = hi == 2 ? 1 : 2;
                    }
                    if (vi < 0 || vi > 2 || vi == hi) return Err("E_PARAM", "views[" + i + "].vAxis 需为与 hAxis 不同的 x/y/z");
                    nv.hAxis = hi; nv.vAxis = vi;
                    nv.hMin = (float)ToD(v.ContainsKey("hMin") ? v["hMin"] : mn[hi], mn[hi]);
                    nv.hMax = (float)ToD(v.ContainsKey("hMax") ? v["hMax"] : mx[hi], mx[hi]);
                    nv.vMin = (float)ToD(v.ContainsKey("vMin") ? v["vMin"] : mn[vi], mn[vi]);
                    nv.vMax = (float)ToD(v.ContainsKey("vMax") ? v["vMax"] : mx[vi], mx[vi]);
                    nv.flipH = ABIn(v, "flipH", false) ? 1 : 0;
                    nv.flipV = ABIn(v, "flipV", false) ? 1 : 0;
                    nv.threshold = (float)ToD(v.ContainsKey("threshold") ? v["threshold"] : 0.15, 0.15);
                    nv.priority = (int)Math.Round(ToD(v.ContainsKey("priority") ? v["priority"] : 0, 0));
                    nv.sample = (int)Math.Round(ToD(v.ContainsKey("sample") ? v["sample"] : 0, 0));
                    arr[i] = nv;
                }
                // islands
                List<Wt.WtIslandSelNative> sels = new List<Wt.WtIslandSelNative>();
                List<object> il = AA("islands");
                if (il == null) il = AA("islandIds");
                if (il != null)
                {
                    int defSlot = slotFilter >= 0 ? slotFilter : Wt.wt_slot_active(ctx);
                    foreach (object io in il)
                    {
                        Dictionary<string, object> idict = io as Dictionary<string, object>;
                        if (idict != null)
                        {
                            int sl = idict.ContainsKey("slot") ? ResolveSlotFlexible(idict["slot"], defSlot) : defSlot;
                            int iid = (int)Math.Round(ToD(idict.ContainsKey("id") ? idict["id"] : (idict.ContainsKey("islandId") ? idict["islandId"] : -1), -1));
                            if (sl >= 0 && iid >= 0) sels.Add(new Wt.WtIslandSelNative { slot = sl, islandId = iid });
                        }
                        else
                        {
                            int iid = (int)Math.Round(ToD(io, -1));
                            if (iid >= 0) sels.Add(new Wt.WtIslandSelNative { slot = defSlot, islandId = iid });
                        }
                    }
                }
                // baseColor
                int hasBase = 0, br = 0, bg = 0, bb = 0;
                if (AH("baseColor") || AH("fillColor"))
                {
                    object bc = AH("baseColor") ? AG("baseColor") : AG("fillColor");
                    Color col;
                    List<object> ca = bc as List<object>;
                    if (ca != null && ca.Count >= 3)
                    {
                        double rr = ToD(ca[0], 0), gg = ToD(ca[1], 0), bl = ToD(ca[2], 0);
                        if (rr <= 1 && gg <= 1 && bl <= 1) { rr *= 255; gg *= 255; bl *= 255; }
                        br = (int)Math.Round(rr); bg = (int)Math.Round(gg); bb = (int)Math.Round(bl); hasBase = 1;
                    }
                    else if (TryParseColor(bc, out col)) { br = col.R; bg = col.G; bb = col.B; hasBase = 1; }
                }
                int dryRun = AB("dryRun", false) ? 1 : 0;
                int applyLayer = AH("layer") ? Math.Max(0, (int)Math.Round(AN("layer", 0))) : 0;
                float minIsl = (float)AN("minIslandAreaPct", 0);
                float minTri = (float)AN("minTriArea", 0);
                Wt.WtIslandSelNative[] selsArr = sels.Count > 0 ? sels.ToArray() : null;
                // 只调用一次（C++ 函数会真正写入/修改），用足够大的缓冲避免二次执行
                StringBuilder sb = new StringBuilder(65536);
                int got = Wt.wt_project_views(ctx, slotFilter, arr, arr.Length, hasBase, br, bg, bb, dryRun,
                    selsArr, sels.Count, null, 0, applyLayer, minIsl, minTri, sb, sb.Capacity);
                if (got <= 0) return Err("E_PROJECT", "投影失败（参数无效或图片无法解码）");
                if (got > sb.Capacity) { string partial = sb.ToString(); int brace = partial.LastIndexOf('}'); if (brace > 0) return partial.Substring(0, brace + 1); }
                if (dryRun == 0)
                {
                    Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
                }
                return sb.ToString();
            }
            finally
            {
                foreach (IntPtr h in allocs) { try { Marshal.FreeHGlobal(h); } catch { } }
                foreach (string t in temps) { try { if (File.Exists(t)) File.Delete(t); } catch { } }
            }
        }
        static bool ABIn(Dictionary<string, object> d, string k, bool def)
        {
            if (!d.ContainsKey(k) || d[k] == null) return def;
            object v = d[k];
            if (v is bool) return (bool)v;
            if (v is double) return Math.Abs((double)v) > 1e-9;
            string t = v.ToString().ToLowerInvariant();
            return t == "true" || t == "1" || t == "yes" || t == "on";
        }
        string AgentCleanupOutside()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = SlotArg(-1);
            if (slot < 0) return Err("E_PARAM", "槽位不存在");
            int layer = AH("layer") ? (int)Math.Round(AN("layer", 0)) : 0;
            List<Wt.WtIslandSelNative> sels = new List<Wt.WtIslandSelNative>();
            List<object> il = AA("islands");
            if (il == null) il = AA("islandIds");
            if (il != null)
            {
                foreach (object io in il)
                {
                    Dictionary<string, object> idict = io as Dictionary<string, object>;
                    if (idict != null)
                    {
                        int sl = idict.ContainsKey("slot") ? ResolveSlotFlexible(idict["slot"], slot) : slot;
                        int iid = (int)Math.Round(ToD(idict.ContainsKey("id") ? idict["id"] : (idict.ContainsKey("islandId") ? idict["islandId"] : -1), -1));
                        if (sl >= 0 && iid >= 0) sels.Add(new Wt.WtIslandSelNative { slot = sl, islandId = iid });
                    }
                    else
                    {
                        int iid = (int)Math.Round(ToD(io, -1));
                        if (iid >= 0) sels.Add(new Wt.WtIslandSelNative { slot = slot, islandId = iid });
                    }
                }
            }
            if (sels.Count == 0) return Err("E_PARAM", "需要 islands（要保留的 UV 岛编号数组，可用 uv.islands 查询）");
            int dryRun = AB("dryRun", false) ? 1 : 0;
            Wt.WtIslandSelNative[] selsArr = sels.ToArray();
            StringBuilder sb = new StringBuilder(8192);
            int got = Wt.wt_restore_outside_islands(ctx, slot, layer, selsArr, selsArr.Length, dryRun, sb, sb.Capacity);
            if (got <= 0) return Err("E_CLEAN", "清理失败（槽位/UV 岛参数无效）");
            if (dryRun == 0) { Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload(); }
            return sb.ToString();
        }
        string AgentPickInfo()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int x = (int)Math.Round(AN("x", -1)), y = (int)Math.Round(AN("y", -1));
            int sl = -1, tri = -1, isl = -1; float u = 0, vv = 0;
            int ok = Wt.wt_pick_info(ctx, x, y, out sl, out tri, out isl, out u, out vv);
            if (ok == 0) return "{\"ok\":false,\"code\":\"E_PICK\",\"error\":\"该屏幕点没有命中模型\",\"x\":" + x + ",\"y\":" + y + "}";
            return "{\"ok\":true,\"x\":" + x + ",\"y\":" + y + ",\"slot\":" + sl + ",\"slotName\":" + JStr2(SlotName(sl) ?? "") + ",\"triIndex\":" + tri + ",\"islandId\":" + isl + ",\"u\":" + u.ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + vv.ToString("0.######", CultureInfo.InvariantCulture) + "}";
        }

        string AgentTextureVerify()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = SlotArg(Wt.wt_slot_active(ctx));
            if (slot < 0) return Err("E_PARAM", "槽位不存在");
            int layer = TexLayerRead(true);
            int W = 0, H = 0; byte[] px = ReadTexPixels(slot, layer, out W, out H);
            if (px == null) return Err("E_GRAB", "读取贴图失败");
            int Wc = 0, Hc = 0; byte[] compPx = layer == 0 ? px : ReadTexPixels(slot, 0, out Wc, out Hc);
            List<object> checks = AA("checks");
            if (checks == null && AH("expect") && (AH("u") || AH("v") || AH("x") || AH("y")))
            {
                checks = new List<object>();
                Dictionary<string, object> one = new Dictionary<string, object>();
                foreach (string k in new string[] { "u", "v", "x", "y", "expect", "tolerance", "name" }) if (AH(k)) one[k] = AG(k);
                checks.Add(one);
            }
            int passed = 0, failed = 0;
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"slot\":").Append(slot).Append(",\"slotName\":").Append(JStr2(SlotName(slot) ?? "")).Append(",\"layer\":").Append(layer).Append(",\"composite\":").Append(layer == 0 ? "true" : "false").Append(",\"checks\":[");
            int nc = 0;
            if (checks != null)
            {
                for (int i = 0; i < checks.Count; ++i)
                {
                    Dictionary<string, object> ck = checks[i] as Dictionary<string, object>;
                    if (ck == null) continue;
                    int x = -1, y = -1; double u = 0, v = 0;
                    if (ck.ContainsKey("u") || ck.ContainsKey("v")) { u = ToD(ck.ContainsKey("u") ? ck["u"] : 0, 0); v = ToD(ck.ContainsKey("v") ? ck["v"] : 0, 0); x = (int)Math.Floor(u * W); y = (int)Math.Floor(v * H); }
                    else if (ck.ContainsKey("x") && ck.ContainsKey("y")) { x = (int)Math.Floor(ToD(ck["x"], 0)); y = (int)Math.Floor(ToD(ck["y"], 0)); u = W > 0 ? (x + 0.5) / W : 0; v = H > 0 ? (y + 0.5) / H : 0; }
                    else { failed++; if (nc > 0) sb.Append(','); sb.Append("{\"name\":").Append(JStr2(ck.ContainsKey("name") ? ck["name"].ToString() : ("#" + i))).Append(",\"pass\":false,\"error\":\"缺少坐标 u,v 或 x,y\"}"); nc++; continue; }
                    Color exp = Color.Black; bool hasExp = ck.ContainsKey("expect") && TryParseColor(ck["expect"], out exp);
                    double tolD = ck.ContainsKey("tolerance") ? ToD(ck["tolerance"], 16) : AN("tolerance", 16);
                    int tol = (int)Math.Max(0, tolD);
                    bool inside = x >= 0 && x < W && y >= 0 && y < H;
                    int cx = Math.Max(0, Math.Min(W - 1, x)), cy = Math.Max(0, Math.Min(H - 1, y));
                    int off = (cy * W + cx) * 4; int b = px[off], g = px[off + 1], r = px[off + 2], a = px[off + 3];
                    int d = hasExp ? Math.Max(Math.Abs(r - exp.R), Math.Max(Math.Abs(g - exp.G), Math.Abs(b - exp.B))) : 0;
                    bool pass = inside && hasExp && d <= tol;
                    if (pass) passed++; else failed++;
                    if (nc > 0) sb.Append(',');
                    sb.Append("{\"name\":").Append(JStr2(ck.ContainsKey("name") ? ck["name"].ToString() : ("#" + i)));
                    sb.Append(",\"u\":").Append(u.ToString("0.######", CultureInfo.InvariantCulture)).Append(",\"v\":").Append(v.ToString("0.######", CultureInfo.InvariantCulture)).Append(",\"x\":").Append(x).Append(",\"y\":").Append(y).Append(",\"inside\":").Append(inside ? "true" : "false");
                    sb.Append(",\"actual\":").Append(JStr2(BgraHex(px, off, false))).Append(",\"rgba\":[").Append(r).Append(',').Append(g).Append(',').Append(b).Append(',').Append(a).Append(']');
                    if (hasExp) sb.Append(",\"expect\":").Append(JStr2("#" + exp.R.ToString("X2") + exp.G.ToString("X2") + exp.B.ToString("X2"))).Append(",\"tolerance\":").Append(tol).Append(",\"maxDelta\":").Append(d);
                    else sb.Append(",\"expect\":null,\"error\":\"expect 颜色无法解析\"");
                    sb.Append(",\"pass\":").Append(pass ? "true" : "false").Append('}');
                    nc++;
                }
            }
            sb.Append("],\"passed\":").Append(passed).Append(",\"failed\":").Append(failed);
            // 3D 屏幕点 → 拾取（槽位/UV/三角/UV岛）→ 对应槽位贴图颜色 的跨贴图联合验证
            List<object> sp = AA("screenPoints");
            if (sp != null && sp.Count > 0)
            {
                StringBuilder ss = new StringBuilder(); ss.Append(",\"screenResults\":[");
                int ns = 0, nsp = 0;
                for (int i = 0; i < sp.Count; ++i)
                {
                    Dictionary<string, object> sd = sp[i] as Dictionary<string, object>;
                    if (sd == null || !sd.ContainsKey("x") || !sd.ContainsKey("y")) continue;
                    int sx = (int)Math.Round(ToD(sd["x"], 0)), sy = (int)Math.Round(ToD(sd["y"], 0));
                    float pu = 0, pv = 0; int psl = -1, pTri = -1, pIsl = -1;
                    bool hit = Wt.wt_pick_info(ctx, sx, sy, out psl, out pTri, out pIsl, out pu, out pv) != 0;
                    bool okThis = hit;
                    string reason = "";
                    if (sd.ContainsKey("expectSlot"))
                    {
                        int es = ResolveSlotFlexible(sd["expectSlot"], -1);
                        if (es < 0 || psl != es) { okThis = false; reason += "槽位不符(" + psl + "≠" + es + ") "; }
                    }
                    if (hit && sd.ContainsKey("expectIsland"))
                    {
                        int ei = (int)Math.Round(ToD(sd["expectIsland"], -999));
                        if (pIsl != ei) { okThis = false; reason += "UV岛不符(" + pIsl + "≠" + ei + ") "; }
                    }
                    if (hit)
                    {
                        byte[] tpx = null; int tw = 0, th = 0; int readLayer = layer;
                        if (psl == slot) { tpx = px; tw = W; th = H; }
                        else
                        {
                            tpx = ReadTexPixels(psl, layer, out tw, out th);
                            if (tpx == null) { readLayer = 0; tpx = ReadTexPixels(psl, 0, out tw, out th); }
                        }
                        int tx = 0, ty = 0, toff = 0, dd = 0; bool tpass = true;
                        Color e2 = Color.Black; bool hasE2 = sd.ContainsKey("expectTexture") && TryParseColor(sd["expectTexture"], out e2);
                        int tol2 = sd.ContainsKey("tolerance") ? (int)ToD(sd["tolerance"], 24) : 24;
                        if (tpx == null || tw <= 0 || th <= 0)
                        {
                            okThis = false; reason += "读取拾取槽位贴图失败 ";
                        }
                        else
                        {
                            tx = (int)Math.Floor(pu * tw); ty = (int)Math.Floor(pv * th); tx = Math.Max(0, Math.Min(tw - 1, tx)); ty = Math.Max(0, Math.Min(th - 1, ty));
                            toff = (ty * tw + tx) * 4;
                            if (hasE2)
                            {
                                dd = Math.Max(Math.Abs(tpx[toff + 2] - e2.R), Math.Max(Math.Abs(tpx[toff + 1] - e2.G), Math.Abs(tpx[toff] - e2.B)));
                                tpass = dd <= tol2;
                                if (!tpass) { okThis = false; reason += "贴图色差 " + dd + " > " + tol2 + " "; }
                            }
                        }
                        if (ns > 0) ss.Append(',');
                        ss.Append("{\"screen\":[").Append(sx).Append(',').Append(sy).Append("],\"pickSlot\":").Append(psl).Append(",\"pickSlotName\":").Append(JStr2(SlotName(psl) ?? ""));
                        ss.Append(",\"triIndex\":").Append(pTri).Append(",\"islandId\":").Append(pIsl).Append(",\"u\":").Append(pu.ToString("0.######", CultureInfo.InvariantCulture)).Append(",\"v\":").Append(pv.ToString("0.######", CultureInfo.InvariantCulture));
                        ss.Append(",\"texel\":[").Append(tx).Append(',').Append(ty).Append("],\"textureHex\":").Append(JStr2(tpx != null ? BgraHex(tpx, toff, false) : ""));
                        if (hasE2) ss.Append(",\"expectTexture\":").Append(JStr2("#" + e2.R.ToString("X2") + e2.G.ToString("X2") + e2.B.ToString("X2"))).Append(",\"maxDelta\":").Append(dd).Append(",\"texturePass\":").Append(tpass ? "true" : "false");
                        ss.Append(",\"pass\":").Append(okThis ? "true" : "false");
                        if (reason != "") ss.Append(",\"reason\":").Append(JStr2(reason.Trim()));
                        ss.Append('}'); ns++;
                    }
                    else
                    {
                        if (ns > 0) ss.Append(',');
                        ss.Append("{\"screen\":[").Append(sx).Append(',').Append(sy).Append("],\"pickSlot\":-1,\"pass\":false,\"reason\":\"屏幕点未命中模型\"}"); ns++;
                    }
                    if (okThis) nsp++; else failed++;
                }
                ss.Append("],\"screenChecked\":").Append(ns).Append(",\"screenPassed\":").Append(nsp);
                sb.Append(ss.ToString());
            }
            sb.Append(",\"verified\":").Append(failed == 0 && (passed > 0 || (sp != null && sp.Count > 0)) ? "true" : "false").Append("}");
            return sb.ToString();
        }

        string AgentUvIslands()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = AH("slot") ? ResolveSlotFlexible(AG("slot"), -1) : -1;
            if (AH("slot") && slot < 0) return Err("E_PARAM", "槽位不存在");
            string sort = AS("sort", "area");
            int limit = (int)AN("limit", 40);
            int need = Wt.wt_uv_islands_json(ctx, slot, sort, limit, null, 0);
            if (need <= 0) return Err("E_STATE", "UV 岛查询失败");
            StringBuilder sb = new StringBuilder(need + 16);
            int got = Wt.wt_uv_islands_json(ctx, slot, sort, limit, sb, sb.Capacity);
            if (got <= 0) return Err("E_STATE", "UV 岛查询失败");
            string js = sb.ToString();
            if (js.StartsWith("{")) js = "{\"ok\":true," + js.Substring(1);
            return js;
        }
        string AgentUvLookup()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            if (!AH("u") || !AH("v")) return Err("E_PARAM", "需要 u,v（0..1 归一化贴图坐标）");
            int slot = AH("slot") ? ResolveSlotFlexible(AG("slot"), -1) : -1;
            if (AH("slot") && slot < 0) return Err("E_PARAM", "槽位不存在");
            float u = (float)AN("u", 0), v = (float)AN("v", 0);
            int limit = (int)AN("limit", 16);
            int need = Wt.wt_uv_lookup_json(ctx, slot, u, v, limit, null, 0);
            if (need <= 0) return Err("E_STATE", "UV 查询失败");
            StringBuilder sb = new StringBuilder(need + 16);
            int got = Wt.wt_uv_lookup_json(ctx, slot, u, v, limit, sb, sb.Capacity);
            if (got <= 0) return Err("E_STATE", "UV 查询失败");
            string js = sb.ToString();
            if (js.Contains("\"count\":0")) return Err("E_STATE", "这个 UV 点没有落在任何三角面上（返回 0 个候选面）");
            if (js.StartsWith("{")) js = "{\"ok\":true," + js.Substring(1);
            return js;
        }

        // ---------------- decal library / decal3 ----------------
        string AgentDecalLibList()
        {
            StringBuilder sb = new StringBuilder(); sb.Append("{\"ok\":true,\"presets\":[");
            for (int i = 0; i < PresetLibrary.Defs.Count; ++i)
            {
                if (i > 0) sb.Append(',');
                PresetDef d = PresetLibrary.Defs[i];
                string thumb = PresetLibrary.Ensure(i);
                sb.Append("{\"index\":").Append(i).Append(",\"id\":").Append(JStr2(d.Id)).Append(",\"name\":").Append(JStr2(d.Name)).Append(",\"category\":").Append(JStr2(d.Cat ?? "")).Append(",\"tags\":").Append(JStr2(d.Tags ?? "")).Append(",\"path\":").Append(JStr2(thumb ?? "")).Append('}');
            }
            sb.Append("],\"selected\":").Append(JStr2(decalName ?? "")).Append(",\"selectedPath\":").Append(JStr2(decalPath ?? ""));
            sb.Append(",\"local\":[");
            try
            {
                string dir = Path.Combine(exeDir, "stickers");
                if (Directory.Exists(dir))
                {
                    string[] fs = Directory.GetFiles(dir, "*.png");
                    for (int i = 0; i < fs.Length; ++i) { if (i > 0) sb.Append(','); sb.Append("{\"id\":").Append(JStr2("local:" + Path.GetFileNameWithoutExtension(fs[i]))).Append(",\"name\":").Append(JStr2(Path.GetFileNameWithoutExtension(fs[i]))).Append(",\"path\":").Append(JStr2(fs[i])).Append('}'); }
                }
            }
            catch { }
            sb.Append("]}");
            return sb.ToString();
        }
        bool SelectDecalFromSpec(out string msg)
        {
            msg = "";
            string id = AS("id", AS("presetId", AS("imageId", AS("name", ""))));
            string path = AS("path", AS("file", ""));
            if (path == "" && id == "")
            {
                if (AH("index")) { int idx = (int)AN("index", -1); if (idx >= 0 && idx < PresetLibrary.Defs.Count) { path = PresetLibrary.Ensure(idx); id = PresetLibrary.Defs[idx].Id; } }
            }
            if (path == "" && id != "")
            {
                // 预设：按 id / name / index
                string low = id.ToLowerInvariant();
                for (int i = 0; i < PresetLibrary.Defs.Count; ++i)
                {
                    PresetDef d = PresetLibrary.Defs[i];
                    if (d.Id.ToLowerInvariant() == low || d.Name.ToLowerInvariant() == low || d.Id.ToLowerInvariant().Contains(low) || d.Name.ToLowerInvariant().Contains(low)) { path = PresetLibrary.Ensure(i); break; }
                }
                if (path == "")
                {
                    string local = Path.Combine(exeDir, "stickers", id.Replace("local:", "") + ".png");
                    if (File.Exists(local)) path = local;
                }
            }
            if (path == "" || !File.Exists(path)) { msg = "找不到贴花：" + (id != "" ? id : path); return false; }
            int ok = Wt.wt_decal_load(ctx, path);
            if (ok == 0) { msg = "贴花加载失败：" + Wt.LastError(); return false; }
            decalPath = path; decalName = Path.GetFileName(path);
            SyncDecalLabels();
            return true;
        }
        string AgentDecalLibSelect()
        {
            if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
            string msg; if (!SelectDecalFromSpec(out msg)) return Err("E_NOTFOUND", msg);
            return "{\"ok\":true,\"selected\":" + JStr2(decalName ?? "") + ",\"path\":" + JStr2(decalPath ?? "") + ",\"hasDecal\":" + (Wt.wt_decal_has(ctx) != 0 ? "true" : "false") + "}";
        }
        string AgentDecalLibImport()
        {
            if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
            string err; Bitmap bmp = BitmapFromDataOrPath("path", "base64", "dataUrl", out err);
            if (bmp == null) return Err("E_PARAM", "缺少图片数据：" + err);
            try
            {
                string nm = AS("name", "decal_" + DateTime.Now.ToString("HHmmss"));
                foreach (char ch in Path.GetInvalidFileNameChars()) nm = nm.Replace(ch, '_');
                if (!nm.ToLowerInvariant().EndsWith(".png")) nm += ".png";
                string dir = Path.Combine(exeDir, "stickers"); Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, nm);
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                int ok = Wt.wt_decal_load(ctx, path);
                if (ok == 0) return Err("E_LOAD", "导入后加载失败：" + Wt.LastError());
                decalPath = path; decalName = Path.GetFileName(path); SyncDecalLabels();
                return "{\"ok\":true,\"id\":" + JStr2("local:" + Path.GetFileNameWithoutExtension(path)) + ",\"path\":" + JStr2(path) + ",\"name\":" + JStr2(Path.GetFileName(path)) + "}";
            }
            finally { try { bmp.Dispose(); } catch { } }
        }
        string AgentDecalStamp()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            string msg = "";
            // 如果同时给了 presetId/id/path，则先加载；否则沿用当前已加载贴花
            if (AH("presetId") || AH("id") || AH("imageId") || AH("path") || AH("file") || AH("imageData") || AH("dataUrl") || AH("pngBase64"))
            {
                if (AH("imageData") || AH("dataUrl") || AH("pngBase64"))
                {
                    string err; Bitmap bmp = BitmapFromDataOrPath("path", "base64", "dataUrl", out err);
                    if (bmp == null) return Err("E_PARAM", "贴花图片无法读取：" + err);
                    try
                    {
                        string tmp = Path.Combine(Path.GetTempPath(), "wt_decal_" + Guid.NewGuid().ToString("N") + ".png");
                        bmp.Save(tmp, System.Drawing.Imaging.ImageFormat.Png);
                        if (Wt.wt_decal_load(ctx, tmp) == 0) return Err("E_LOAD", "贴花加载失败：" + Wt.LastError());
                        decalPath = tmp; decalName = "临时贴花";
                    }
                    finally { bmp.Dispose(); }
                }
                else if (!SelectDecalFromSpec(out msg)) return Err("E_NOTFOUND", msg);
            }
            if (Wt.wt_decal_has(ctx) == 0) return Err("E_NODECAL", "尚未选择贴花（先 decal.library.select / decal3.stamp 传 presetId）");
            int slot = AH("slot") ? ResolveSlotIndex(AN("slot", -1)) : -1;
            float u = 0, v = 0;
            if (AH("x") && AH("y"))
            {
                if (Wt.wt_test_pick(ctx, (int)Math.Round(AN("x", 0)), (int)Math.Round(AN("y", 0)), out u, out v, out slot) == 0) return Err("E_PICK", "屏幕点击未命中模型");
            }
            else if (AH("u") && AH("v"))
            {
                u = (float)AN("u", 0); v = (float)AN("v", 0);
                if (slot < 0) slot = Wt.wt_slot_active(ctx);
            }
            else return Err("E_PARAM", "需要 x,y 或 u,v");
            if (slot < 0) slot = Wt.wt_slot_active(ctx);
            EnsureDecalTool();
            if (Wt.wt_slot_active(ctx) != slot) SelectSlot(slot);
            int sw = 0, sh = 0; StringBuilder nb = new StringBuilder(160); Wt.wt_slot_info(ctx, slot, nb, 160, out sw, out sh);
            float widthPx = 0;
            if (AH("widthPx")) widthPx = (float)AN("widthPx", 0);
            else if (AH("widthPct")) widthPx = (float)(AN("widthPct", 0) / 100.0 * sw);
            else if (AH("width")) widthPx = (float)AN("width", 0);
            else widthPx = Math.Max(16f, (float)(sw * 0.25));
            float rot = (float)AN("rotation", AN("rot", AN("rotDeg", 0)));
            float op = (float)AN("opacity", 100); if (op > 1) op /= 100f;
            int flags = 0;
            if (AB("mirror", false)) flags |= 1;
            if (AB("flipH", false)) flags |= 2;
            if (AB("flipV", false)) flags |= 4;
            if (AB("tintOn", false) || AH("tintColor") || AH("tint")) flags |= 8;
            if (AB("hidden", false) || AB("visible", true) == false) flags |= 16;
            string scope = AS("scope", "").ToLowerInvariant();
            if (AB("singleScope", false) || scope == "single" || scope == "face" || scope == "island") flags |= 32;
            if (flags != 0 && flags >= 0)
            {
                // 染色先在全局暂存，落点创建时读取当前贴花染色设置
                if ((flags & 8) != 0)
                {
                    string hex = AS("tintColor", AS("tint", "#ffffff")); if (hex.StartsWith("#")) hex = hex.Substring(1);
                    if (hex.Length == 6) { try { int r = Convert.ToInt32(hex.Substring(0, 2), 16), g = Convert.ToInt32(hex.Substring(2, 2), 16), b = Convert.ToInt32(hex.Substring(4, 2), 16); Wt.wt_decal_set_tint(ctx, 1, r, g, b); } catch { } }
                }
            }
            int idx = Wt.wt_decal_place_add(ctx, u, v, widthPx, rot, op, flags, slot);
            if (idx < 0) return Err("E_DECAL", "贴花落点创建失败");
            Wt.wt_render(ctx); RefreshPlaces(); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
            return "{\"ok\":true,\"id\":" + JStr2("s" + slot + "#" + idx) + ",\"slot\":" + slot + ",\"index\":" + idx + ",\"u\":" + u.ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + v.ToString("0.######", CultureInfo.InvariantCulture) + ",\"widthPx\":" + widthPx.ToString("0.##", CultureInfo.InvariantCulture) + ",\"rotation\":" + rot.ToString("0.##", CultureInfo.InvariantCulture) + ",\"opacity\":" + (op * 100).ToString("0.##", CultureInfo.InvariantCulture) + "}";
        }
        string AgentDecalPlaceBatch()
        {
            List<object> items = AA("items"); if (items == null) items = AA("decals");
            if (items == null) return Err("E_PARAM", "缺少 items/decals 数组");
            Dictionary<string, object> saved = agentArgs;
            List<string> res = new List<string>(); bool okAll = true;
            foreach (object it in items)
            {
                Dictionary<string, object> d = it as Dictionary<string, object>; if (d == null) continue;
                Dictionary<string, object> merged = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in saved) if (!(kv.Value is List<object>)) merged[kv.Key] = kv.Value;
                foreach (KeyValuePair<string, object> kv in d)
                {
                    if (kv.Key == "params" && kv.Value is Dictionary<string, object>) { foreach (KeyValuePair<string, object> k2 in (Dictionary<string, object>)kv.Value) merged[k2.Key] = k2.Value; }
                    else merged[kv.Key] = kv.Value;
                }
                agentArgs = merged;
                string r = AgentDecalStamp(); res.Add(r); if (!r.StartsWith("{\"ok\":true")) okAll = false;
            }
            agentArgs = saved;
            return "{\"ok\":" + (okAll ? "true" : "false") + ",\"count\":" + res.Count + ",\"results\":[" + string.Join(",", res.ToArray()) + "]}";
        }
        bool ParseDecalId(string id, out int slot, out int index)
        {
            slot = -1; index = -1;
            if (string.IsNullOrEmpty(id)) return false;
            Match m = Regex.Match(id, @"s(\d+)#(\d+)");
            if (m.Success) { slot = int.Parse(m.Groups[1].Value); index = int.Parse(m.Groups[2].Value); return true; }
            return false;
        }
        void EnsureDecalTool() { if (ctx != IntPtr.Zero && Wt.wt_get_tool(ctx) != 5) SelectTool(6, true); }
        string AgentDecalSelect()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            string id = AS("id", "");
            int slot = -1, idx = -1;
            if (ParseDecalId(id, out slot, out idx)) { }
            else if (AH("slot") && AH("index")) { slot = (int)AN("slot", 0); idx = (int)AN("index", 0); }
            else if (AH("index")) { slot = Wt.wt_slot_active(ctx); idx = (int)AN("index", 0); }
            else return Err("E_PARAM", "需要 id（如 s0#1）或 slot+index");
            if (slot < 0 || slot >= Wt.wt_slot_count(ctx)) return Err("E_PARAM", "槽位不存在");
            Wt.wt_slot_select(ctx, slot);
            if (idx < 0 || idx >= Wt.wt_decal_place_count(ctx)) return Err("E_PARAM", "落点不存在");
            Wt.wt_decal_place_select(ctx, idx);
            SelectSlot(slot);
            Wt.wt_render(ctx);
            return "{\"ok\":true,\"selected\":" + JStr2("s" + slot + "#" + idx) + ",\"slot\":" + slot + ",\"index\":" + idx + "}";
        }
        string AgentDecalUpdate()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); EnsureDecalTool();
            string id = AS("id", "");
            int slot = -1, idx = -1;
            if (ParseDecalId(id, out slot, out idx)) { Wt.wt_slot_select(ctx, slot); }
            else { slot = AH("slot") ? (int)AN("slot", Wt.wt_slot_active(ctx)) : Wt.wt_slot_active(ctx); Wt.wt_slot_select(ctx, slot); idx = (int)AN("index", 0); }
            int cnt = Wt.wt_decal_place_count(ctx); if (idx < 0 || idx >= cnt) return Err("E_PARAM", "落点不存在");
            float u, v, wp, rot, op; int flags, sl;
            if (Wt.wt_decal_place_get(ctx, idx, out u, out v, out wp, out rot, out op, out flags, out sl) == 0) return Err("E_DECAL", "读取落点失败");
            int sw = 0, sh = 0; StringBuilder nb = new StringBuilder(160); Wt.wt_slot_info(ctx, slot, nb, 160, out sw, out sh);
            Dictionary<string, object> patch = AO("patch");
            Dictionary<string, object> src = patch != null ? patch : agentArgs;
            bool needSet = false;
            if (src.ContainsKey("u")) { u = (float)ToD(src["u"], u); needSet = true; }
            if (src.ContainsKey("v")) { v = (float)ToD(src["v"], v); needSet = true; }
            if (src.ContainsKey("x") && src.ContainsKey("y")) { float uu, vv; int ss; if (Wt.wt_test_pick(ctx, (int)ToD(src["x"], 0), (int)ToD(src["y"], 0), out uu, out vv, out ss) != 0 && ss == slot) { u = uu; v = vv; needSet = true; } }
            if (src.ContainsKey("widthPx")) { wp = (float)ToD(src["widthPx"], wp); needSet = true; }
            else if (src.ContainsKey("widthPct")) { wp = (float)(ToD(src["widthPct"], 0) / 100.0 * sw); needSet = true; }
            if (src.ContainsKey("rotation")) { rot = (float)ToD(src["rotation"], rot); needSet = true; }
            else if (src.ContainsKey("rot")) { rot = (float)ToD(src["rot"], rot); needSet = true; }
            if (src.ContainsKey("opacity")) { double o = ToD(src["opacity"], op * 100); if (o > 1) o /= 100.0; op = (float)Math.Max(0.05, Math.Min(1, o)); needSet = true; }
            if (src.ContainsKey("visible")) { if (ToD(src["visible"], 1) == 0) flags |= 16; else flags &= ~16; needSet = true; }
            if (src.ContainsKey("hidden")) { if (ToD(src["hidden"], 0) != 0) flags |= 16; else flags &= ~16; needSet = true; }
            if (src.ContainsKey("flipH")) { if (ToD(src["flipH"], 0) != 0) flags |= 2; else flags &= ~2; needSet = true; }
            if (src.ContainsKey("flipV")) { if (ToD(src["flipV"], 0) != 0) flags |= 4; else flags &= ~4; needSet = true; }
            if (src.ContainsKey("mirror")) { if (ToD(src["mirror"], 0) != 0) flags |= 1; else flags &= ~1; needSet = true; }
            if (src.ContainsKey("tintOn")) { if (ToD(src["tintOn"], 0) != 0) flags |= 8; else flags &= ~8; }
            if (needSet)
            {
                if (Wt.wt_decal_place_set(ctx, idx, u, v, wp, rot, op, flags) == 0) return Err("E_DECAL", "更新落点失败");
            }
            string tintHex = null;
            if (src.ContainsKey("tintColor")) tintHex = ToD(src["tintColor"], 0) != 0 ? src["tintColor"].ToString() : null;
            if (src.ContainsKey("tint")) { object tv = src["tint"]; Dictionary<string, object> td = tv as Dictionary<string, object>; if (td != null) { int ir = 255, ig = 255, ib = 255, orr = 18, og = 18, ob = 18, on = 1; if (td.ContainsKey("in")) { string h = td["in"].ToString().TrimStart('#'); if (h.Length == 6) { ir = Convert.ToInt32(h.Substring(0, 2), 16); ig = Convert.ToInt32(h.Substring(2, 2), 16); ib = Convert.ToInt32(h.Substring(4, 2), 16); } } if (td.ContainsKey("out")) { string h = td["out"].ToString().TrimStart('#'); if (h.Length == 6) { orr = Convert.ToInt32(h.Substring(0, 2), 16); og = Convert.ToInt32(h.Substring(2, 2), 16); ob = Convert.ToInt32(h.Substring(4, 2), 16); } } if (td.ContainsKey("on")) on = ToD(td["on"], 1) != 0 ? 1 : 0; Wt.wt_decal_place_set_tint(ctx, idx, on, ir, ig, ib, orr, og, ob); flags = (flags & ~8) | (on != 0 ? 8 : 0); Wt.wt_decal_place_set(ctx, idx, u, v, wp, rot, op, flags); } else tintHex = tv == null ? null : tv.ToString(); }
            if (tintHex != null)
            {
                string h = tintHex.TrimStart('#');
                if (h.Length == 6) { try { int r = Convert.ToInt32(h.Substring(0, 2), 16), g = Convert.ToInt32(h.Substring(2, 2), 16), b = Convert.ToInt32(h.Substring(4, 2), 16); Wt.wt_decal_place_set_tint(ctx, idx, 1, r, g, b, 18, 18, 18); flags |= 8; Wt.wt_decal_place_set(ctx, idx, u, v, wp, rot, op, flags); } catch { } }
            }
            Wt.wt_render(ctx); RefreshPlaces(); RefreshLayers(true); if (board.Visible) board.Reload();
            float nu, nv, nwp, nrot, nop; int nfl, nsl;
            Wt.wt_decal_place_get(ctx, idx, out nu, out nv, out nwp, out nrot, out nop, out nfl, out nsl);
            return "{\"ok\":true,\"id\":" + JStr2("s" + slot + "#" + idx) + ",\"u\":" + nu.ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + nv.ToString("0.######", CultureInfo.InvariantCulture) + ",\"widthPx\":" + nwp.ToString("0.##", CultureInfo.InvariantCulture) + ",\"rotation\":" + nrot.ToString("0.##", CultureInfo.InvariantCulture) + ",\"opacity\":" + (nop * 100).ToString("0.##", CultureInfo.InvariantCulture) + ",\"flags\":" + nfl + "}";
        }
        string AgentDecalMove()
        {
            // 与 update 相同，但支持 dx/dy 像素偏移（UV 比例按槽位尺寸折算）
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); EnsureDecalTool();
            string id = AS("id", ""); int slot = -1, idx = -1;
            if (ParseDecalId(id, out slot, out idx)) Wt.wt_slot_select(ctx, slot);
            else { slot = Wt.wt_slot_active(ctx); idx = (int)AN("index", 0); }
            int cnt = Wt.wt_decal_place_count(ctx); if (idx < 0 || idx >= cnt) return Err("E_PARAM", "落点不存在");
            float u, v, wp, rot, op; int flags, sl;
            Wt.wt_decal_place_get(ctx, idx, out u, out v, out wp, out rot, out op, out flags, out sl);
            int sw = 0, sh = 0; StringBuilder nb = new StringBuilder(160); Wt.wt_slot_info(ctx, slot, nb, 160, out sw, out sh);
            if (AH("dx")) u += (float)(AN("dx", 0) / Math.Max(1, sw));
            if (AH("dy")) v += (float)(AN("dy", 0) / Math.Max(1, sh));
            if (AH("u")) u = (float)AN("u", u);
            if (AH("v")) v = (float)AN("v", v);
            if (AH("x") && AH("y")) { float uu, vv; int ss; if (Wt.wt_test_pick(ctx, (int)AN("x", 0), (int)AN("y", 0), out uu, out vv, out ss) != 0 && ss == slot) { u = uu; v = vv; } }
            Wt.wt_decal_place_set(ctx, idx, u, v, wp, rot, op, flags);
            Wt.wt_render(ctx); RefreshPlaces(); RefreshLayers(true); if (board.Visible) board.Reload();
            return "{\"ok\":true,\"id\":" + JStr2("s" + slot + "#" + idx) + ",\"u\":" + u.ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + v.ToString("0.######", CultureInfo.InvariantCulture) + "}";
        }
        string AgentDecalFit()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); EnsureDecalTool();
            string id = AS("id", ""); int slot = -1, idx = -1;
            if (ParseDecalId(id, out slot, out idx)) Wt.wt_slot_select(ctx, slot); else { slot = Wt.wt_slot_active(ctx); idx = (int)AN("index", 0); }
            int cnt = Wt.wt_decal_place_count(ctx); if (idx < 0 || idx >= cnt) return Err("E_PARAM", "落点不存在");
            float u, v, wp, rot, op; int flags, sl; Wt.wt_decal_place_get(ctx, idx, out u, out v, out wp, out rot, out op, out flags, out sl);
            int sw = 0, sh = 0; StringBuilder nb = new StringBuilder(160); Wt.wt_slot_info(ctx, slot, nb, 160, out sw, out sh);
            // 桌面内核不暴露岛边界，按槽位宽度 30% 作为保守尺寸
            float nwp = Math.Min(wp, Math.Min(sw, sh) * 0.3f);
            if (AH("widthPct")) nwp = (float)(AN("widthPct", 0) / 100.0 * sw);
            Wt.wt_decal_place_set(ctx, idx, u, v, nwp, rot, op, flags);
            Wt.wt_render(ctx); RefreshPlaces(); RefreshLayers(true);
            return "{\"ok\":true,\"id\":" + JStr2("s" + slot + "#" + idx) + ",\"widthPx\":" + nwp.ToString("0.##", CultureInfo.InvariantCulture) + ",\"approximate\":true,\"note\":\"桌面内核未暴露 UV 岛边界，按保守尺寸适配\"}";
        }
        string AgentDecalAlign()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); EnsureDecalTool();
            string id = AS("id", ""); int slot = -1, idx = -1;
            if (ParseDecalId(id, out slot, out idx)) Wt.wt_slot_select(ctx, slot); else { slot = Wt.wt_slot_active(ctx); idx = (int)AN("index", 0); }
            int cnt = Wt.wt_decal_place_count(ctx); if (idx < 0 || idx >= cnt) return Err("E_PARAM", "落点不存在");
            float u, v, wp, rot, op; int flags, sl; Wt.wt_decal_place_get(ctx, idx, out u, out v, out wp, out rot, out op, out flags, out sl);
            string al = AS("align", AS("mode", "center")).ToLowerInvariant();
            if (al == "center" || al == "hcenter" || al == "horizontal") u = 0.5f;
            if (al == "center" || al == "vcenter" || al == "vertical") v = 0.5f;
            if (AH("u")) u = (float)AN("u", u);
            if (AH("v")) v = (float)AN("v", v);
            Wt.wt_decal_place_set(ctx, idx, u, v, wp, rot, op, flags);
            Wt.wt_render(ctx); RefreshPlaces(); RefreshLayers(true);
            return "{\"ok\":true,\"id\":" + JStr2("s" + slot + "#" + idx) + ",\"u\":" + u.ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + v.ToString("0.######", CultureInfo.InvariantCulture) + "}";
        }
        string AgentDecalDelete()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); EnsureDecalTool();
            string id = AS("id", "");
            int slot = -1, idx = -1;
            if (id == "all" || id == "*" || AB("all", false))
            {
                Wt.wt_decal_place_clear(ctx); Wt.wt_render(ctx); RefreshPlaces(); RefreshLayers(true);
                return "{\"ok\":true,\"cleared\":true}";
            }
            if (ParseDecalId(id, out slot, out idx)) Wt.wt_slot_select(ctx, slot); else { slot = Wt.wt_slot_active(ctx); idx = (int)AN("index", 0); }
            if (idx < 0 || idx >= Wt.wt_decal_place_count(ctx)) return Err("E_PARAM", "落点不存在");
            Wt.wt_decal_place_remove(ctx, idx);
            Wt.wt_render(ctx); RefreshPlaces(); RefreshLayers(true); if (board.Visible) board.Reload();
            return "{\"ok\":true,\"deleted\":" + idx + ",\"slot\":" + slot + "}";
        }
        string AgentDecalDuplicate()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); EnsureDecalTool();
            string id = AS("id", ""); int slot = -1, idx = -1;
            if (ParseDecalId(id, out slot, out idx)) Wt.wt_slot_select(ctx, slot); else { slot = Wt.wt_slot_active(ctx); idx = (int)AN("index", 0); }
            if (idx < 0 || idx >= Wt.wt_decal_place_count(ctx)) return Err("E_PARAM", "落点不存在");
            int ni = Wt.wt_decal_place_dup(ctx, idx);
            Wt.wt_render(ctx); RefreshPlaces(); RefreshLayers(true);
            return "{\"ok\":true,\"id\":" + JStr2("s" + slot + "#" + ni) + ",\"index\":" + ni + "}";
        }
        string AgentDecalFlip()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型"); EnsureDecalTool();
            string id = AS("id", ""); int slot = -1, idx = -1;
            if (ParseDecalId(id, out slot, out idx)) Wt.wt_slot_select(ctx, slot); else { slot = Wt.wt_slot_active(ctx); idx = (int)AN("index", 0); }
            if (idx < 0 || idx >= Wt.wt_decal_place_count(ctx)) return Err("E_PARAM", "落点不存在");
            float u, v, wp, rot, op; int flags, sl; Wt.wt_decal_place_get(ctx, idx, out u, out v, out wp, out rot, out op, out flags, out sl);
            string axis = AS("axis", AS("dir", "h")).ToLowerInvariant();
            bool doH = axis == "h" || axis == "horizontal" || AB("horizontal", false) || AB("h", false);
            bool doV = axis == "v" || axis == "vertical" || AB("vertical", false) || AB("v", false);
            if (!doH && !doV) doH = true;
            if (doH && doV) { flags ^= 2; flags ^= 4; }
            else if (doH) flags ^= 2; else flags ^= 4;
            Wt.wt_decal_place_set(ctx, idx, u, v, wp, rot, op, flags);
            Wt.wt_render(ctx); RefreshPlaces(); RefreshLayers(true);
            return "{\"ok\":true,\"id\":" + JStr2("s" + slot + "#" + idx) + ",\"flags\":" + flags + "}";
        }

        // ---------------- etch / weather / material ----------------
        string AgentEtchSet()
        {
            if (AH("depth")) etchDepthVal = Math.Max(0.3f, Math.Min(3f, (float)AN("depth", etchDepthVal)));
            if (AH("angle")) etchAngle = (int)Math.Round(AN("angle", etchAngle));
            if (AH("size") && rowEtchSize != null) rowEtchSize.SetValue(Math.Max(8, Math.Min(512, (int)AN("size", etchSize))), false);
            if (AH("text") && txtEtchText != null) txtEtchText.Text = AS("text", "");
            if (AH("colorOn")) etchColorOn = AB("colorOn", etchColorOn);
            if (AH("convex")) etchConvex = AB("convex", etchConvex);
            if (AH("mode")) { string m = AS("mode", "").ToLowerInvariant(); SetEtchMode(m == "concave" || m == "凹" ? 1 : m == "out" || m == "凸起" ? 2 : 0); }
            if (ctx != IntPtr.Zero) PushDynamics();
            return "{\"ok\":true,\"depth\":" + etchDepthVal.ToString("0.##", CultureInfo.InvariantCulture) + ",\"angle\":" + etchAngle.ToString("0.##", CultureInfo.InvariantCulture) + ",\"size\":" + etchSize.ToString("0.##", CultureInfo.InvariantCulture) + ",\"text\":" + JStr2(txtEtchText != null ? txtEtchText.Text : "") + "}";
        }
        byte[] MakeTextMask(string text, int fontPx, out int mw, out int mh)
        {
            int fi = Math.Max(0, Math.Min(EtchFontFamilies.Length - 1, etchFont));
            FontStyle fs = (fi == 0 || fi == 1) ? FontStyle.Bold : FontStyle.Regular;
            using (Bitmap tmp = new Bitmap(1, 1))
            using (Graphics tg = Graphics.FromImage(tmp))
            using (Font f = new Font(EtchFontFamilies[fi], Math.Max(12, fontPx), fs, GraphicsUnit.Pixel))
            {
                SizeF sz = tg.MeasureString(text, f);
                mw = Math.Max(32, Math.Min(1024, (int)Math.Ceiling(sz.Width) + 12));
                mh = Math.Max(32, Math.Min(512, (int)Math.Ceiling(sz.Height) + 12));
                using (Bitmap bmp = new Bitmap(mw, mh, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Black);
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(text, f, Brushes.White, new RectangleF(0, 0, mw, mh), sf);
                    }
                    return MaskFromBmp(bmp, out mw, out mh);
                }
            }
        }
        string AgentEtchStamp()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = AH("slot") ? ResolveSlotIndex(AN("slot", -1)) : -1;
            float u = 0, v = 0;
            if (AH("x") && AH("y"))
            {
                if (Wt.wt_test_pick(ctx, (int)Math.Round(AN("x", 0)), (int)Math.Round(AN("y", 0)), out u, out v, out slot) == 0) return Err("E_PICK", "屏幕点击未命中模型");
            }
            else if (AH("u") && AH("v")) { u = (float)AN("u", 0); v = (float)AN("v", 0); if (slot < 0) slot = Wt.wt_slot_active(ctx); }
            else return Err("E_PARAM", "需要 x,y 或 u,v");
            if (slot < 0) slot = Wt.wt_slot_active(ctx);
            Wt.wt_slot_select(ctx, slot);
            int mw = 0, mh = 0; byte[] mask;
            string text = AS("text", AS("value", ""));
            if (text != "")
            {
                int size = (int)AN("size", AN("width", etchSize));
                mask = MakeTextMask(text, Math.Max(16, Math.Min(256, size > 40 ? 64 : size)), out mw, out mh);
            }
            else
            {
                string err; Bitmap bmp = BitmapFromDataOrPath("path", "base64", "dataUrl", out err);
                if (bmp == null) return Err("E_PARAM", "需要 text 或图片数据：" + err);
                mask = MaskFromBmp(bmp, out mw, out mh); bmp.Dispose();
            }
            float widthPx = (float)AN("widthPx", AN("width", AN("size", etchSize)));
            float rot = (float)AN("rotation", AN("rot", AN("angle", etchAngle + etchRot)));
            float depth = (float)AN("depth", 1.2f * (etchConvex ? -1f : 1f));
            int ok = Wt.wt_etch_mask(ctx, mw, mh, mask, u, v, widthPx, rot, depth);
            if (ok == 0) return Err("E_ETCH", "刻蚀失败");
            Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
            return "{\"ok\":true,\"slot\":" + slot + ",\"u\":" + u.ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + v.ToString("0.6##", CultureInfo.InvariantCulture) + ",\"widthPx\":" + widthPx.ToString("0.##", CultureInfo.InvariantCulture) + "}";
        }
        string AgentEtchLine()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            // 用两点之间的虚线采样刻蚀（以小圆点掩码依次落点），近似刻线
            List<object> pts = AA("points");
            if (pts == null)
            {
                if (AH("x1") && AH("y1") && AH("x2") && AH("y2")) { pts = new List<object>(); pts.Add(new object[] { AN("x1", 0), AN("y1", 0) }); pts.Add(new object[] { AN("x2", 0), AN("y2", 0) }); }
                else return Err("E_PARAM", "需要 points 或 x1,y1,x2,y2");
            }
            float u0 = 0, v0 = 0, u1 = 0, v1 = 0; int sl0 = -1, sl1 = -1;
            for (int i = 0; i < 2 && i < pts.Count; ++i)
            {
                float uu, vv; int ss;
                List<object> la = pts[i] as List<object>;
                if (la != null) { if (Wt.wt_test_pick(ctx, (int)Math.Round(ToD(la[0], 0)), (int)Math.Round(ToD(la[1], 0)), out uu, out vv, out ss) == 0) return Err("E_PICK", "刻线端点未命中模型"); }
                else { Dictionary<string, object> d = pts[i] as Dictionary<string, object>; if (d == null) return Err("E_PARAM", "points 格式错误"); if (Wt.wt_test_pick(ctx, (int)Math.Round(ToD(d["x"], 0)), (int)Math.Round(ToD(d["y"], 0)), out uu, out vv, out ss) == 0) return Err("E_PICK", "刻线端点未命中模型"); }
                if (i == 0) { u0 = uu; v0 = vv; sl0 = ss; } else { u1 = uu; v1 = vv; sl1 = ss; }
            }
            if (sl0 != sl1) return Err("E_PARAM", "两端点不在同一槽位");
            Wt.wt_slot_select(ctx, sl0);
            float widthPx = (float)AN("widthPx", AN("width", Math.Max(4, AN("size", etchSize) * 0.2)));
            float depth = (float)AN("depth", 1.2f * (etchConvex ? -1f : 1f));
            float rot = (float)AN("rotation", etchAngle + etchRot);
            int sw = 0, sh = 0; StringBuilder nb = new StringBuilder(160); Wt.wt_slot_info(ctx, sl0, nb, 160, out sw, out sh);
            int steps = Math.Max(2, (int)Math.Ceiling(Math.Sqrt((u1 - u0) * (u1 - u0) * sw * sw + (v1 - v0) * (v1 - v0) * sh * sh) / Math.Max(2.0, widthPx * 0.5)));
            byte[] mask = new byte[8 * 8]; for (int i = 0; i < mask.Length; ++i) mask[i] = 255;
            int okc = 0; float lastU = -1, lastV = -1;
            for (int i = 0; i <= steps; ++i)
            {
                float t = (float)i / steps, uu = u0 + (u1 - u0) * t, vv = v0 + (v1 - v0) * t;
                if (lastU >= 0 && Math.Abs(uu - lastU) < 0.5f / sw && Math.Abs(vv - lastV) < 0.5f / sh) continue;
                if (Wt.wt_etch_mask(ctx, 8, 8, mask, uu, vv, widthPx, rot, depth) != 0) okc++;
                lastU = uu; lastV = vv;
            }
            Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
            return "{\"ok\":" + (okc > 0 ? "true" : "false") + ",\"steps\":" + okc + ",\"slot\":" + sl0 + "}";
        }
        string AgentWeatherApply()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            string mode = AS("mode", AS("type", "grime")).ToLowerInvariant();
            float strength = (float)AN("strength", 40); if (strength > 1) strength /= 100f;
            strength = Math.Max(0.05f, Math.Min(1f, strength));
            int kind = 0;
            if (mode.Contains("rust") || mode.Contains("锈")) kind = 1;
            else if (mode.Contains("scratch") || mode.Contains("划")) kind = 2;
            else if (mode.Contains("streak") || mode.Contains("流")) kind = 3;
            else if (mode.Contains("soot") || mode.Contains("烟")) kind = 1;
            else if (mode.Contains("chip") || mode.Contains("掉")) kind = 2;
            else kind = 0;
            if (AH("strength")) strength = Math.Max(0.05f, Math.Min(1f, (float)AN("strength", 40) > 1 ? (float)AN("strength", 40) / 100f : (float)AN("strength", 40)));
            int ok = Wt.wt_effect(ctx, kind, strength);
            Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (board.Visible) board.Reload();
            return "{\"ok\":" + (ok != 0 ? "true" : "false") + ",\"kind\":" + kind + ",\"mode\":" + JStr2(mode) + ",\"strength\":" + (strength * 100).ToString("0.##", CultureInfo.InvariantCulture) + "}";
        }
        string AgentMaterialSet()
        {
            if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
            double rough = AN("roughness", AN("rough", 0.55)), metal = AN("metalness", AN("metal", 0.0));
            if (rough > 1) rough /= 100.0; if (metal > 1) metal /= 100.0;
            if (rowRough != null) rowRough.SetValue((float)Math.Max(0, Math.Min(100, rough * 100)), true);
            if (rowMetal != null) rowMetal.SetValue((float)Math.Max(0, Math.Min(100, metal * 100)), true);
            Wt.wt_set_pbr(ctx, (float)rough, (float)metal);
            Wt.wt_render(ctx);
            return "{\"ok\":true,\"roughness\":" + rough.ToString("0.###", CultureInfo.InvariantCulture) + ",\"metalness\":" + metal.ToString("0.###", CultureInfo.InvariantCulture) + "}";
        }

        // ---------------- export ----------------
        // v25：导出报告（对齐 perf141 的 export-report.json）
        void WriteExportReport(string dir, string folder)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("{\"tool\":\"涂装工坊桌面原生版 v26\",\"folder\":").Append(JStr2(folder)).Append(",\"exportedAt\":").Append(JStr2(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))).Append(",\"model\":").Append(JStr2(modelName ?? ""));
                if (!string.IsNullOrEmpty(modelPath)) sb.Append(",\"modelPath\":").Append(JStr2(Path.GetFileName(modelPath)));
                sb.Append(",\"slots\":[");
                int n = Wt.wt_slot_count(ctx);
                for (int i = 0; i < n; ++i)
                {
                    if (i > 0) sb.Append(',');
                    int sw = 0, sh = 0; StringBuilder nb = new StringBuilder(200); Wt.wt_slot_info(ctx, i, nb, 200, out sw, out sh);
                    sb.Append("{\"index\":").Append(i).Append(",\"name\":").Append(JStr2(nb.ToString())).Append(",\"width\":").Append(sw).Append(",\"height\":").Append(sh).Append('}');
                }
                sb.Append("],\"files\":[");
                int fi = 0; long total = 0;
                if (Directory.Exists(dir))
                {
                    string[] fs = Directory.GetFiles(dir);
                    Array.Sort(fs, StringComparer.OrdinalIgnoreCase);
                    foreach (string f in fs)
                    {
                        string fn = Path.GetFileName(f);
                        if (fn.Equals("export-report.json", StringComparison.OrdinalIgnoreCase)) continue;
                        long len = 0; try { len = new FileInfo(f).Length; } catch { }
                        if (fi > 0) sb.Append(',');
                        sb.Append("{\"name\":").Append(JStr2(fn)).Append(",\"bytes\":").Append(len).Append('}');
                        total += len; fi++;
                    }
                }
                sb.Append("],\"totalBytes\":").Append(total).Append('}');
                File.WriteAllText(Path.Combine(dir, "export-report.json"), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
        string AgentExportFolder()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            string folder = AS("folder", AS("folderName", AS("name", CurFolderName())));
            string root = AS("root", AS("outDir", AS("dir", DefaultExportRoot())));
            try { Directory.CreateDirectory(root); } catch { }
            StringBuilder ob = new StringBuilder(1024); int files = 0;
            int ok = Wt.wt_export_folder(ctx, folder, root, ob, ob.Capacity, out files);
            if (ok == 0) return Err("E_EXPORT", "导出文件夹失败：" + Wt.LastError());
            string dir = ob.ToString();
            WriteExportReport(dir, folder);
            try { files = Directory.GetFiles(dir).Length; } catch { }
            string blk = "", dds = "";
            try { string[] bs = Directory.GetFiles(dir, "*.blk"); if (bs.Length > 0) blk = bs[0]; string[] ds = Directory.GetFiles(dir, "*.dds"); if (ds.Length > 0) dds = ds[0]; } catch { }
            string report = "";
            try { report = Path.Combine(dir, "export-report.json"); } catch { }
            return "{\"ok\":true,\"dir\":" + JStr2(dir) + ",\"folder\":" + JStr2(folder) + ",\"files\":" + files + ",\"blk\":" + JStr2(blk) + ",\"dds\":" + JStr2(dds) + ",\"report\":" + JStr2(report) + "}";
        }
        string AgentExportZip()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            string folder = AS("folder", AS("folderName", AS("name", CurFolderName())));
            string root = AS("root", AS("outDir", AS("dir", DefaultExportRoot())));
            try { Directory.CreateDirectory(root); } catch { }
            StringBuilder ob = new StringBuilder(1024); int files = 0;
            int ok = Wt.wt_export_folder(ctx, folder, root, ob, ob.Capacity, out files);
            if (ok == 0) return Err("E_EXPORT", "导出失败：" + Wt.LastError());
            string dir = ob.ToString();
            WriteExportReport(dir, folder);
            try { files = Directory.GetFiles(dir).Length; } catch { }
            string zipPath = AS("path", Path.Combine(root, folder + ".zip"));
            if (zipPath == "" || Directory.Exists(zipPath) || zipPath.EndsWith("\\") || zipPath.EndsWith("/")) zipPath = Path.Combine(root, folder + ".zip");
            try { if (File.Exists(zipPath)) File.Delete(zipPath); string zp = Path.GetDirectoryName(zipPath); if (!string.IsNullOrEmpty(zp)) Directory.CreateDirectory(zp); ZipFile.CreateFromDirectory(dir, zipPath, CompressionLevel.Optimal, false); }
            catch (Exception ex) { return Err("E_ZIP", ex.Message); }
            long bytes = 0; try { bytes = new FileInfo(zipPath).Length; } catch { }
            return "{\"ok\":true,\"path\":" + JStr2(zipPath) + ",\"zip\":" + JStr2(zipPath) + ",\"dir\":" + JStr2(dir) + ",\"files\":" + files + ",\"bytes\":" + bytes + "}";
        }
        string AgentExportDds()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            int slot = AH("slot") ? ResolveSlotIndex(AN("slot", -1)) : -1;
            string path = AS("path", "");
            if (path == "") { string root = AS("root", DefaultExportRoot()); try { Directory.CreateDirectory(root); } catch { } path = Path.Combine(root, CurFolderName() + "_" + (slot >= 0 ? SlotName(slot) : "active") + ".dds"); }
            int fmtUi = (int)AN("format", ddsFormat); int fmt = fmtUi == 0 ? 3 : fmtUi == 1 ? 2 : fmtUi == 2 ? 1 : fmtUi;
            int origSlot = Wt.wt_slot_active(ctx), useSlot = AH("slot") ? ResolveSlotIndex(AN("slot", -1)) : origSlot;
            if (useSlot >= 0 && useSlot != origSlot) Wt.wt_slot_select(ctx, useSlot);
            int ok = Wt.wt_export_dds(ctx, path, fmt);
            if (useSlot >= 0 && useSlot != origSlot) { Wt.wt_slot_select(ctx, origSlot); Wt.wt_render(ctx); }
            if (ok == 0) return Err("E_EXPORT", "导出 DDS 失败：" + Wt.LastError());
            long bytes = 0; try { bytes = new FileInfo(path).Length; } catch { }
            return "{\"ok\":true,\"path\":" + JStr2(path) + ",\"dds\":" + JStr2(path) + ",\"bytes\":" + bytes + "}";
        }
        string AgentExportDdsBlk()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            if (!string.IsNullOrEmpty(templateName) || !string.IsNullOrEmpty(templatePath)) { /* folder export 会自动套模板 */ }
            return AgentExportFolder();
        }
        string AgentExportBlk()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            string folder = AS("folder", CurFolderName());
            string root = AS("root", DefaultExportRoot()); try { Directory.CreateDirectory(root); } catch { }
            StringBuilder ob = new StringBuilder(1024); int files = 0;
            int ok = Wt.wt_export_folder(ctx, folder, root, ob, ob.Capacity, out files);
            if (ok == 0) return Err("E_EXPORT", "导出 BLK 失败：" + Wt.LastError());
            string dir = ob.ToString(); string blk = "";
            try { string[] bs = Directory.GetFiles(dir, "*.blk"); if (bs.Length > 0) blk = bs[0]; } catch { }
            if (blk == "") return Err("E_NOTEMPLATE", "未生成 BLK（可能还没有匹配 BLK 模板）");
            return "{\"ok\":true,\"path\":" + JStr2(blk) + ",\"blk\":" + JStr2(blk) + ",\"dir\":" + JStr2(dir) + "}";
        }
        string AgentExportPng()
        {
            if (ctx == IntPtr.Zero) return Err("E_NOTREADY", "内核未就绪");
            string path = AS("path", ""); if (path == "") { string root = AS("root", DefaultExportRoot()); try { Directory.CreateDirectory(root); } catch { } path = Path.Combine(root, CurFolderName() + ".png"); }
            int ok;
            if (AH("slot") || AS("mode", "") == "texture" || AB("texture", false))
            {
                int slot = AH("slot") ? ResolveSlotIndex(AN("slot", -1)) : Wt.wt_slot_active(ctx);
                ok = Wt.wt_save_slot_png(ctx, slot, path);
            }
            else ok = Wt.wt_save_png(ctx, path);
            if (ok == 0) return Err("E_EXPORT", "导出 PNG 失败：" + Wt.LastError());
            return "{\"ok\":true,\"path\":" + JStr2(path) + ",\"png\":" + JStr2(path) + "}";
        }
        string AgentExportProject()
        {
            if (!HasModel()) return Err("E_NOMODEL", "未加载模型");
            string root = AS("root", DefaultExportRoot()); try { Directory.CreateDirectory(root); } catch { }
            string path = AS("path", Path.Combine(root, CurFolderName() + ".wtproj"));
            bool ok = SaveProjectTo(path, true);
            return "{\"ok\":" + (ok ? "true" : "false") + ",\"path\":" + JStr2(path) + ",\"project\":" + JStr2(path) + "}";
        }

        // ---------------- board (贴画) ----------------
        StickerStudio MakeSticker() { if (sticker == null) { /* built in BuildUi */ } return sticker; }

        string AgentBoardState()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc;
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"width\":").Append(d.W).Append(",\"height\":").Append(d.H);
            sb.Append(",\"tool\":").Append(JStr2(sticker.ToolPublic()));
            sb.Append(",\"color\":").Append(JStr2(sticker.ColorHexPublic()));
            sb.Append(",\"brushPx\":").Append(sticker.BrushPxPublic().ToString("0.##", CultureInfo.InvariantCulture));
            sb.Append(",\"opacity\":").Append(sticker.OpacityPublic()).Append(",\"fontSize\":").Append(sticker.FontSizePublic()).Append(",\"text\":").Append(JStr2(sticker.TextPublic()));
            sb.Append(",\"activeLayer\":").Append(d.active).Append(",\"layers\":[");
            for (int i = 0; i < d.layers.Count; ++i)
            {
                if (i > 0) sb.Append(',');
                string nm = i < d.names.Count ? d.names[i] : (i == 0 ? "底图" : "涂装 " + i);
                sb.Append("{\"index\":").Append(i).Append(",\"name\":").Append(JStr2(nm)).Append(",\"visible\":").Append((i < d.visible.Count ? d.visible[i] : true) ? "true" : "false").Append(",\"active\":").Append(i == d.active ? "true" : "false").Append('}');
            }
            sb.Append("],\"decalCount\":").Append(d.decals.Count).Append(",\"selectedDecal\":").Append(d.selectedDecal).Append(",\"stickers\":").Append(sticker.StickerLibCount).Append('}');
            return sb.ToString();
        }
        void BoardSync() { if (sticker != null) { sticker.SyncLayersPublic(); sticker.RefreshCanvas(); } }
        string AgentBoardReset()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            int n = 1024;
            if (AH("width") || AH("size")) n = (int)Math.Max(64, Math.Min(4096, AN("size", AN("width", 1024))));
            sticker.ResetDocPublic(n, n);
            return AgentBoardState();
        }
        string AgentBoardTool()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            string t = AS("tool", "brush").ToLowerInvariant();
            string[] keys = { "brush", "pen", "air", "airbrush", "eraser", "line", "pick", "eyedropper", "blur", "fill", "decal", "text", "rect", "ellipse" };
            string[] map = { "brush", "brush", "air", "air", "eraser", "line", "pick", "pick", "blur", "fill", "decal", "text", "rect", "ellipse" };
            string real = null; for (int i = 0; i < keys.Length; ++i) if (keys[i] == t) { real = map[i]; break; }
            if (real == null) return Err("E_PARAM", "未知贴画工具：" + t);
            sticker.SelectTool(real);
            return "{\"ok\":true,\"tool\":" + JStr2(real) + "}";
        }
        string AgentBoardColor()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            string hex = AS("hex", AS("color", "")); if (hex.StartsWith("#")) hex = hex.Substring(1);
            int r = (int)AN("r", -1), g = (int)AN("g", -1), b = (int)AN("b", -1);
            if (r < 0 && hex.Length == 6) { try { r = Convert.ToInt32(hex.Substring(0, 2), 16); g = Convert.ToInt32(hex.Substring(2, 2), 16); b = Convert.ToInt32(hex.Substring(4, 2), 16); } catch { } }
            if (r < 0) return Err("E_PARAM", "需要 hex 或 r,g,b");
            sticker.SetColorPublic(Color.FromArgb(Math.Min(255, r), Math.Min(255, g), Math.Min(255, b)));
            return "{\"ok\":true,\"color\":" + JStr2(sticker.ColorHexPublic()) + "}";
        }
        string AgentBoardBrush()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            if (AH("size")) { sticker.SetBrushPxPublic(Math.Max(1, Math.Min(4000, (float)AN("size", sticker.BrushPxPublic())))); }
            if (AH("opacity")) sticker.SetOpacityPublic((int)Math.Round(AN("opacity", sticker.OpacityPublic())));
            if (AH("fontSize")) sticker.SetFontSizePublic((int)Math.Round(AN("fontSize", sticker.FontSizePublic())));
            if (AH("text")) { sticker.SetTextPublic(AS("text", "")); }
            if (AH("smooth")) sticker.smooth = (float)Math.Max(0, Math.Min(100, AN("smooth", sticker.smooth)));
            return "{\"ok\":true,\"size\":" + sticker.BrushPxPublic().ToString("0.##", CultureInfo.InvariantCulture) + ",\"opacity\":" + sticker.OpacityPublic() + ",\"fontSize\":" + sticker.FontSizePublic() + ",\"text\":" + JStr2(sticker.TextPublic()) + "}";
        }
        string AgentBoardStroke()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            List<object> pts = AA("points");
            if (pts == null) return Err("E_PARAM", "缺少 points [[x,y],...]");
            List<PointF> list = new List<PointF>();
            foreach (object o in pts)
            {
                List<object> la = o as List<object>;
                if (la != null && la.Count >= 2) list.Add(new PointF((float)ToD(la[0], 0), (float)ToD(la[1], 0)));
                else { Dictionary<string, object> d = o as Dictionary<string, object>; if (d != null && d.ContainsKey("x")) list.Add(new PointF((float)ToD(d["x"], 0), (float)ToD(d["y"], 0))); }
            }
            if (list.Count == 0) return Err("E_PARAM", "points 为空");
            bool screen = AB("screen", false);
            StickerDoc doc = sticker.doc;
            int li = doc.active; if (li <= 0 || li >= doc.layers.Count) return Err("E_PARAM", "没有选中可绘制的贴画层");
            sticker.PushUndoPublic(doc.layers[li]);
            List<PointF> docPts = new List<PointF>();
            if (screen)
            {
                foreach (PointF p in list) { float dx, dy; sticker.ScreenToDocPublic(p.X, p.Y, out dx, out dy); docPts.Add(new PointF(dx, dy)); }
            }
            else docPts = list;
            using (Graphics g = Graphics.FromImage(doc.layers[li]))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color c = Color.FromArgb((int)Math.Max(1, Math.Min(255, sticker.OpacityPublic() * 2.55)), sticker.ColorPublic());
                float bw = Math.Max(1, sticker.BrushPxPublic());
                if (sticker.tool == "eraser") { g.CompositingMode = CompositingMode.SourceCopy; c = Color.Transparent; }
                using (Pen pen = new Pen(c, bw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    if (docPts.Count >= 2) g.DrawLines(pen, docPts.ToArray());
                    else g.DrawEllipse(pen, docPts[0].X - bw / 2, docPts[0].Y - bw / 2, bw, bw);
                }
            }
            doc.dirty = true; sticker.RefreshCanvas(); sticker.SyncLayersPublic();
            return "{\"ok\":true,\"points\":" + docPts.Count + "}";
        }
        string AgentBoardClear()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            sticker.doc.ClearActive(); sticker.RefreshCanvas();
            return AgentBoardState();
        }
        string AgentBoardDecalList()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc;
            StringBuilder sb = new StringBuilder(); sb.Append("{\"ok\":true,\"decals\":[");
            for (int i = 0; i < d.decals.Count; ++i)
            {
                if (i > 0) sb.Append(',');
                StickerDecal dc = d.decals[i];
                sb.Append("{\"index\":").Append(i).Append(",\"id\":").Append(i).Append(",\"name\":").Append(JStr2(dc.name ?? "")).Append(",\"cx\":").Append(dc.cx.ToString("0.##", CultureInfo.InvariantCulture)).Append(",\"cy\":").Append(dc.cy.ToString("0.##", CultureInfo.InvariantCulture)).Append(",\"w\":").Append(dc.w.ToString("0.##", CultureInfo.InvariantCulture)).Append(",\"rotation\":").Append(dc.rotDeg.ToString("0.##", CultureInfo.InvariantCulture)).Append(",\"opacity\":").Append(dc.alpha.ToString("0.##", CultureInfo.InvariantCulture)).Append(",\"flipH\":").Append(dc.flipH ? "true" : "false").Append(",\"flipV\":").Append(dc.flipV ? "true" : "false").Append(",\"selected\":").Append(i == d.selectedDecal ? "true" : "false").Append('}');
            }
            sb.Append("],\"count\":").Append(d.decals.Count).Append('}'); return sb.ToString();
        }
        string AgentBoardDecalPlace()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc;
            string err; Bitmap bmp = BitmapFromDataOrPath("path", "base64", "dataUrl", out err);
            if (bmp == null)
            {
                string id = AS("presetId", AS("id", AS("name", "")));
                if (id != "")
                {
                    string low = id.ToLowerInvariant(); string pth = "";
                    for (int i = 0; i < PresetLibrary.Defs.Count; ++i) { PresetDef df = PresetLibrary.Defs[i]; if (df.Id.ToLowerInvariant() == low || df.Id.ToLowerInvariant().Contains(low) || df.Name.ToLowerInvariant().Contains(low)) { pth = PresetLibrary.Ensure(i); break; } }
                    if (pth != "" && File.Exists(pth)) bmp = new Bitmap(pth);
                }
            }
            if (bmp == null) return Err("E_PARAM", "缺少贴花图片或预设：" + err);
            StickerDecal dc = new StickerDecal();
            dc.bmp = bmp; dc.name = AS("name", "decal");
            double cx = AN("cx", AN("x", d.W * 0.5)), cy = AN("cy", AN("y", d.H * 0.5));
            double w = AN("w", AN("width", AN("widthPx", d.W * 0.25)));
            dc.cx = (float)cx; dc.cy = (float)cy; dc.w = (float)w;
            dc.rotDeg = (float)AN("rotation", AN("rot", 0));
            dc.alpha = (float)AN("opacity", AN("alpha", 100));
            dc.flipH = AB("flipH", false); dc.flipV = AB("flipV", false); dc.mirror = AB("mirror", false);
            d.decals.Add(dc); d.selectedDecal = d.decals.Count - 1; d.dirty = true;
            sticker.SyncDecalUiPublic(); sticker.RefreshCanvas();
            return "{\"ok\":true,\"index\":" + d.selectedDecal + ",\"id\":" + d.selectedDecal + ",\"count\":" + d.decals.Count + "}";
        }
        string AgentBoardDecalSelect()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            int idx = (int)AN("index", AN("id", -1)); StickerDoc d = sticker.doc;
            if (idx < 0 || idx >= d.decals.Count) return Err("E_PARAM", "贴花不存在");
            d.selectedDecal = idx; sticker.SyncDecalUiPublic(); sticker.RefreshCanvas();
            return "{\"ok\":true,\"selected\":" + idx + "}";
        }
        string AgentBoardDecalUpdate()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc; int idx = (int)AN("index", AN("id", d.selectedDecal));
            if (idx < 0 || idx >= d.decals.Count) return Err("E_PARAM", "贴花不存在");
            StickerDecal dc = d.decals[idx];
            if (AH("cx")) dc.cx = (float)AN("cx", dc.cx); if (AH("x")) dc.cx = (float)AN("x", dc.cx);
            if (AH("cy")) dc.cy = (float)AN("cy", dc.cy); if (AH("y")) dc.cy = (float)AN("y", dc.cy);
            if (AH("w")) dc.w = (float)AN("w", dc.w); if (AH("width")) dc.w = (float)AN("width", dc.w);
            if (AH("dx")) dc.cx += (float)AN("dx", 0); if (AH("dy")) dc.cy += (float)AN("dy", 0);
            if (AH("rotation")) dc.rotDeg = (float)AN("rotation", dc.rotDeg);
            if (AH("opacity")) dc.alpha = (float)AN("opacity", dc.alpha);
            if (AH("flipH")) dc.flipH = AB("flipH", dc.flipH);
            if (AH("flipV")) dc.flipV = AB("flipV", dc.flipV);
            if (AH("mirror")) dc.mirror = AB("mirror", dc.mirror);
            if (AH("name")) dc.name = AS("name", dc.name);
            d.dirty = true; sticker.SyncDecalUiPublic(); sticker.RefreshCanvas();
            return "{\"ok\":true,\"index\":" + idx + ",\"cx\":" + dc.cx.ToString("0.##", CultureInfo.InvariantCulture) + ",\"cy\":" + dc.cy.ToString("0.##", CultureInfo.InvariantCulture) + ",\"w\":" + dc.w.ToString("0.##", CultureInfo.InvariantCulture) + ",\"rotation\":" + dc.rotDeg.ToString("0.##", CultureInfo.InvariantCulture) + ",\"opacity\":" + dc.alpha.ToString("0.##", CultureInfo.InvariantCulture) + "}";
        }
        string AgentBoardDecalDelete()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc; int idx = (int)AN("index", AN("id", d.selectedDecal));
            if (idx < 0 || idx >= d.decals.Count) return Err("E_PARAM", "贴花不存在");
            try { d.decals[idx].bmp.Dispose(); } catch { }
            d.decals.RemoveAt(idx);
            if (d.selectedDecal >= d.decals.Count) d.selectedDecal = d.decals.Count - 1;
            d.dirty = true; sticker.SyncDecalUiPublic(); sticker.RefreshCanvas();
            return "{\"ok\":true,\"deleted\":" + idx + ",\"count\":" + d.decals.Count + "}";
        }
        string AgentBoardText()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc; int li = d.active; if (li <= 0 || li >= d.layers.Count) return Err("E_PARAM", "没有选中可绘制的贴画层");
            string text = AS("text", AS("value", sticker.TextPublic())); if (text == null) text = "";
            float x = (float)AN("cx", AN("x", d.W * 0.5)), y = (float)AN("cy", AN("y", d.H * 0.5));
            sticker.PushUndoPublic(d.layers[li]);
            using (Graphics g = Graphics.FromImage(d.layers[li]))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (Font f = new Font("Microsoft YaHei", Math.Max(8, sticker.FontSizePublic() * 0.75f), FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    Color c = Color.FromArgb((int)Math.Max(1, Math.Min(255, sticker.OpacityPublic() * 2.55)), sticker.ColorPublic());
                    using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(text, f, new SolidBrush(c), new RectangleF(x - d.W, y - d.H, d.W * 2, d.H * 2), sf);
                }
            }
            d.dirty = true; sticker.RefreshCanvas(); sticker.SyncLayersPublic();
            return "{\"ok\":true,\"text\":" + JStr2(text) + ",\"x\":" + x.ToString("0.##", CultureInfo.InvariantCulture) + ",\"y\":" + y.ToString("0.##", CultureInfo.InvariantCulture) + "}";
        }
        string AgentBoardLayerList()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc;
            StringBuilder sb = new StringBuilder(); sb.Append("{\"ok\":true,\"activeLayer\":").Append(d.active).Append(",\"layers\":[");
            for (int i = 0; i < d.layers.Count; ++i)
            {
                if (i > 0) sb.Append(',');
                string nm = i < d.names.Count ? d.names[i] : (i == 0 ? "底图" : "涂装 " + i);
                sb.Append("{\"index\":").Append(i).Append(",\"name\":").Append(JStr2(nm)).Append(",\"visible\":").Append((i < d.visible.Count ? d.visible[i] : true) ? "true" : "false").Append(",\"active\":").Append(i == d.active ? "true" : "false").Append('}');
            }
            sb.Append("]}"); return sb.ToString();
        }
        string AgentBoardLayerAdd()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            sticker.doc.AddLayer(); sticker.SyncLayersPublic(); sticker.RefreshCanvas();
            return AgentBoardLayerList();
        }
        string AgentBoardLayerSel()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc; int idx = (int)AN("index", AN("layer", -1));
            if (idx < 0 || idx >= d.layers.Count) return Err("E_PARAM", "图层不存在");
            d.active = idx; BoardSync();
            return "{\"ok\":true,\"activeLayer\":" + idx + "}";
        }
        string AgentBoardLayerVis()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc; int idx = (int)AN("index", AN("layer", -1));
            if (idx < 0 || idx >= d.layers.Count) return Err("E_PARAM", "图层不存在");
            bool vis = AB("visible", true);
            while (d.visible.Count < d.layers.Count) d.visible.Add(true);
            d.visible[idx] = vis; d.dirty = true; BoardSync();
            return "{\"ok\":true,\"index\":" + idx + ",\"visible\":" + (vis ? "true" : "false") + "}";
        }
        string AgentBoardLayerClear()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            StickerDoc d = sticker.doc; int idx = AH("index") || AH("layer") ? (int)AN("index", AN("layer", d.active)) : d.active;
            if (idx <= 0 || idx >= d.layers.Count) return Err("E_PARAM", "底图不能清空或图层不存在");
            sticker.PushUndoPublic(d.layers[idx]);
            using (Graphics g = Graphics.FromImage(d.layers[idx])) { g.CompositingMode = CompositingMode.SourceCopy; g.Clear(Color.Transparent); }
            d.dirty = true; BoardSync();
            return AgentBoardState();
        }
        string AgentBoardExport(string kind)
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            string root = AS("root", AS("outDir", DefaultExportRoot())); try { Directory.CreateDirectory(root); } catch { }
            string baseName = AS("name", AS("folder", sticker.DefaultFolderNamePublic()));
            string dir = Path.Combine(root, baseName);
            string png = Path.Combine(dir, "board.png");
            try { Directory.CreateDirectory(dir); } catch { }
            { Bitmap comp = sticker.doc.Composite(); comp.Save(png, System.Drawing.Imaging.ImageFormat.Png); }
            if (kind == "dds" || kind == "ddsBlk")
            {
                int side = (int)AN("size", AS("side", "") == "1024" ? 1024 : 2048);
                if (side != 512 && side != 1024 && side != 2048 && side != 4096) side = 2048;
                int ow, oh; Bitmap ex = sticker.RenderExportPublic(side, out ow, out oh);
                string ddsName = AS("toName", sticker.toName ?? "body_c.dds"); if (!ddsName.ToLowerInvariant().EndsWith(".dds")) ddsName += ".dds";
                string ddsPath = Path.Combine(dir, ddsName);
                byte[] bgra = BitmapToBgra(ex, ow, oh);
                int fmt = (int)AN("format", 0);
                int okw = Wt.wt_write_dds_bgra(ddsPath, bgra, ow, oh, fmt);
                try { if (ex != null && ex.Width > 0) ex.Dispose(); } catch { }
                if (okw == 0) return Err("E_EXPORT", "写入 DDS 失败");
                if (kind == "ddsBlk")
                {
                    string blkText = sticker.BuildBlkTextPublic();
                    if (!string.IsNullOrEmpty(blkText)) File.WriteAllText(Path.Combine(dir, AS("blkName", sticker.fromName ?? "body") + ".blk"), blkText, Encoding.UTF8);
                }
            }
            if (kind == "zip")
            {
                string zip = AS("path", Path.Combine(root, baseName + ".zip"));
                try { if (File.Exists(zip)) File.Delete(zip); ZipFile.CreateFromDirectory(dir, zip, CompressionLevel.Optimal, false); }
                catch (Exception ex) { return Err("E_ZIP", ex.Message); }
                return "{\"ok\":true,\"path\":" + JStr2(zip) + ",\"zip\":" + JStr2(zip) + ",\"dir\":" + JStr2(dir) + "}";
            }
            return "{\"ok\":true,\"dir\":" + JStr2(dir) + ",\"png\":" + JStr2(png) + ",\"folder\":" + JStr2(baseName) + "}";
        }
        string AgentBoardDocToScreen()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            float x, y; if (!sticker.DocToScreenPublic((float)AN("x", AN("u", 0) * sticker.doc.W), (float)AN("y", AN("v", 0) * sticker.doc.H), out x, out y)) return Err("E_NOTREADY", "贴画画布未布局");
            return "{\"ok\":true,\"x\":" + x.ToString("0.##", CultureInfo.InvariantCulture) + ",\"y\":" + y.ToString("0.##", CultureInfo.InvariantCulture) + "}";
        }
        string AgentBoardScreenToDoc()
        {
            if (sticker == null) return Err("E_NOTREADY", "贴画未初始化");
            float x, y; sticker.ScreenToDocPublic((float)AN("x", 0), (float)AN("y", 0), out x, out y);
            return "{\"ok\":true,\"x\":" + x.ToString("0.##", CultureInfo.InvariantCulture) + ",\"y\":" + y.ToString("0.##", CultureInfo.InvariantCulture) + ",\"u\":" + (x / Math.Max(1, sticker.doc.W)).ToString("0.######", CultureInfo.InvariantCulture) + ",\"v\":" + (y / Math.Max(1, sticker.doc.H)).ToString("0.######", CultureInfo.InvariantCulture) + "}";
        }

        // ---------------- graphics / geom ----------------
        string AgentGraphicsRender()
        {
            int w = (int)Math.Max(16, Math.Min(4096, AN("width", AN("w", 1024))));
            int h = (int)Math.Max(16, Math.Min(4096, AN("height", AN("h", 1024))));
            List<object> ops = AA("ops"); if (ops == null) ops = AA("shapes");
            if (ops == null) return Err("E_PARAM", "缺少 ops 数组");
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                string bg = AS("background", AS("bg", "")); if (bg != "") { using (SolidBrush b = new SolidBrush(ParseCol(bg, Color.Transparent))) g.Clear(b.Color); } else g.Clear(Color.Transparent);
                foreach (object o in ops)
                {
                    Dictionary<string, object> op = o as Dictionary<string, object>; if (op == null) continue;
                    string t = op.ContainsKey("op") ? op["op"].ToString() : (op.ContainsKey("type") ? op["type"].ToString() : "");
                    t = t.ToLowerInvariant();
                    double x = ToD(op.ContainsKey("x") ? op["x"] : null, 0), y = ToD(op.ContainsKey("y") ? op["y"] : null, 0);
                    double sw = ToD(op.ContainsKey("w") ? op["w"] : (op.ContainsKey("width") ? op["width"] : null), 0), sh = ToD(op.ContainsKey("h") ? op["h"] : (op.ContainsKey("height") ? op["height"] : null), 0);
                    Color fill = ParseCol(op.ContainsKey("fill") ? op["fill"] : (op.ContainsKey("color") ? op["color"] : null), Color.Transparent);
                    Color stroke = ParseCol(op.ContainsKey("stroke") ? op["stroke"] : null, Color.Transparent);
                    float lw = (float)ToD(op.ContainsKey("lineWidth") ? op["lineWidth"] : (op.ContainsKey("strokeWidth") ? op["strokeWidth"] : null), 1);
                    float alpha = (float)ToD(op.ContainsKey("opacity") ? op["opacity"] : (op.ContainsKey("alpha") ? op["alpha"] : null), 1); if (alpha > 1) alpha /= 100f;
                    if (t == "fill" || t == "background") { if (op.ContainsKey("color") || op.ContainsKey("fill")) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * alpha), fill))) g.FillRectangle(b, 0, 0, w, h); continue; }
                    if (t == "rect" || t == "roundrect" || t == "rectangle")
                    {
                        RectangleF rc = new RectangleF((float)x, (float)y, (float)sw, (float)sh);
                        float rad = (float)ToD(op.ContainsKey("radius") ? op["radius"] : (op.ContainsKey("r") ? op["r"] : null), 0);
                        if (fill.A > 0) { using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(fill.A * alpha), fill))) { if (rad > 0) using (GraphicsPath gp = RoundRect(rc, rad)) g.FillPath(b, gp); else g.FillRectangle(b, rc); } }
                        if (stroke.A > 0) { using (Pen p = new Pen(Color.FromArgb((int)(stroke.A * alpha), stroke), lw)) using (GraphicsPath gp = rad > 0 ? RoundRect(rc, rad) : null) { if (gp != null) g.DrawPath(p, gp); else g.DrawRectangle(p, rc.X, rc.Y, rc.Width, rc.Height); } }
                        continue;
                    }
                    if (t == "line")
                    {
                        float x2 = (float)ToD(op.ContainsKey("x2") ? op["x2"] : null, x + sw), y2 = (float)ToD(op.ContainsKey("y2") ? op["y2"] : null, y + sh);
                        Color lc = stroke.A > 0 ? stroke : fill; if (lc.A == 0) lc = Color.White;
                        using (Pen p = new Pen(Color.FromArgb((int)(lc.A * alpha), lc), lw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, (float)x, (float)y, x2, y2);
                        continue;
                    }
                    if (t == "circle" || t == "ellipse" || t == "dot")
                    {
                        float rx = (float)(sw > 0 ? sw : ToD(op.ContainsKey("r") ? op["r"] : (op.ContainsKey("radius") ? op["radius"] : null), 0));
                        RectangleF rc = new RectangleF((float)x - rx, (float)y - rx, rx * 2, rx * 2);
                        if (fill.A > 0) using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(fill.A * alpha), fill))) g.FillEllipse(b, rc);
                        if (stroke.A > 0) using (Pen p = new Pen(Color.FromArgb((int)(stroke.A * alpha), stroke), lw)) g.DrawEllipse(p, rc);
                        continue;
                    }
                    if (t == "text")
                    {
                        string text = op.ContainsKey("text") ? (op["text"] == null ? "" : op["text"].ToString()) : "";
                        float fs = (float)ToD(op.ContainsKey("size") ? op["size"] : (op.ContainsKey("fontSize") ? op["fontSize"] : null), 32);
                        string fam = op.ContainsKey("font") ? op["font"].ToString() : "Microsoft YaHei";
                        bool bold = op.ContainsKey("bold") && ToD(op["bold"], 0) != 0;
                        Color tc = fill.A > 0 ? fill : Color.White;
                        string align = op.ContainsKey("align") ? op["align"].ToString().ToLowerInvariant() : "left";
                        StringAlignment sa = align == "center" ? StringAlignment.Center : align == "right" ? StringAlignment.Far : StringAlignment.Near;
                        float rotation = (float)ToD(op.ContainsKey("rotation") ? op["rotation"] : null, 0);
                        try
                        {
                            using (Font f = new Font(fam, fs, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
                            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(tc.A * alpha), tc)))
                            using (StringFormat sf = new StringFormat { Alignment = sa, LineAlignment = StringAlignment.Center })
                            {
                                if (Math.Abs(rotation) > 0.01)
                                {
                                    GraphicsState gs = g.Save();
                                    g.TranslateTransform((float)x, (float)y); g.RotateTransform(rotation);
                                    g.DrawString(text, f, b, new PointF(0, 0), sf);
                                    g.Restore(gs);
                                }
                                else g.DrawString(text, f, b, new PointF((float)x, (float)y), sf);
                            }
                        }
                        catch { }
                        continue;
                    }
                    if (t == "image" || t == "img")
                    {
                        string b64 = op.ContainsKey("dataUrl") ? (op["dataUrl"] == null ? "" : op["dataUrl"].ToString()) : (op.ContainsKey("base64") ? (op["base64"] == null ? "" : op["base64"].ToString()) : "");
                        if (b64 != "")
                        {
                            try
                            {
                                int comma = b64.IndexOf(','); if (b64.StartsWith("data:") && comma > 0) b64 = b64.Substring(comma + 1);
                                using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(b64)))
                                using (Bitmap ib = new Bitmap(ms))
                                {
                                    float iw = sw > 0 ? (float)sw : ib.Width, ih = sh > 0 ? (float)sh : ib.Height;
                                    g.DrawImage(ib, (float)x, (float)y, iw, ih);
                                }
                            }
                            catch { }
                        }
                        continue;
                    }
                }
                string url = DataUrlFromBitmap(bmp, System.Drawing.Imaging.ImageFormat.Png);
                return "{\"ok\":true,\"width\":" + w + ",\"height\":" + h + ",\"dataUrl\":" + JStr2(url) + "}";
            }
        }
        Color ParseCol(object o, Color def)
        {
            if (o == null) return def;
            string s = o.ToString().Trim();
            if (s == "") return def;
            if (s.StartsWith("#"))
            {
                s = s.Substring(1);
                try
                {
                    if (s.Length == 3) s = "" + s[0] + s[0] + s[1] + s[1] + s[2] + s[2];
                    if (s.Length == 6) return Color.FromArgb(255, Convert.ToInt32(s.Substring(0, 2), 16), Convert.ToInt32(s.Substring(2, 2), 16), Convert.ToInt32(s.Substring(4, 2), 16));
                    if (s.Length == 8) return Color.FromArgb(Convert.ToInt32(s.Substring(6, 2), 16), Convert.ToInt32(s.Substring(0, 2), 16), Convert.ToInt32(s.Substring(2, 2), 16), Convert.ToInt32(s.Substring(4, 2), 16));
                }
                catch { }
                return def;
            }
            Color c = Color.FromName(s); if (c.IsKnownColor) return c;
            double d; if (double.TryParse(s, out d)) { int a = (int)Math.Max(0, Math.Min(255, d)); return Color.FromArgb(255, a, a, a); }
            return def;
        }
        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            GraphicsPath gp = new GraphicsPath();
            if (d <= 0.1f) { gp.AddRectangle(r); return gp; }
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure(); return gp;
        }
        string AgentFitRect()
        {
            List<object> pts = AA("points"); if (pts == null) pts = AA("polygon");
            if (pts == null || pts.Count < 3) return Err("E_PARAM", "需要 points 凸多边形");
            List<double[]> poly = new List<double[]>();
            foreach (object o in pts)
            {
                List<object> la = o as List<object>;
                if (la != null && la.Count >= 2) poly.Add(new double[] { ToD(la[0], 0), ToD(la[1], 0) });
                else { Dictionary<string, object> d = o as Dictionary<string, object>; if (d != null && d.ContainsKey("x")) poly.Add(new double[] { ToD(d["x"], 0), ToD(d["y"], 0) }); }
            }
            if (poly.Count < 3) return Err("E_PARAM", "多边形点不足");
            double aspect = AN("aspect", AN("ratio", 1.0)); if (aspect <= 0) aspect = 1.0;
            // 保证多边形方向一致（叉积符号）
            double area2 = 0; for (int i = 0; i < poly.Count; ++i) { double[] a = poly[i], b = poly[(i + 1) % poly.Count]; area2 += a[0] * b[1] - b[0] * a[1]; }
            double sign = area2 >= 0 ? 1 : -1;
            double cx = 0, cy = 0; foreach (double[] p in poly) { cx += p[0]; cy += p[1]; } cx /= poly.Count; cy /= poly.Count;
            double bestScore = 0, bx = cx, by = cy, bw = 0, bh = 0, bang = 0;
            List<double> angles = new List<double>();
            if (AH("angle")) angles.Add(AN("angle", 0));
            angles.Add(0); angles.Add(90); angles.Add(45); angles.Add(135);
            if (AB("lockAngle", false) && AH("angle")) { angles.Clear(); angles.Add(AN("angle", 0)); }
            foreach (double angDeg in angles)
            {
                double ang = angDeg * Math.PI / 180.0;
                double ux = Math.Cos(ang), uy = Math.Sin(ang), vx = -uy, vy = ux;
                // 多边形在局部坐标下的范围
                double minU = 1e30, maxU = -1e30, minV = 1e30, maxV = -1e30;
                foreach (double[] p in poly) { double pu = (p[0] - cx) * ux + (p[1] - cy) * uy, pv = (p[0] - cx) * vx + (p[1] - cy) * vy; minU = Math.Min(minU, pu); maxU = Math.Max(maxU, pu); minV = Math.Min(minV, pv); maxV = Math.Max(maxV, pv); }
                // 以多边形内一点为中心搜索（用质心；若不在内则用顶点均值附近采样）
                double ccx = cx, ccy = cy; bool inside = PointInPoly(poly, ccx, ccy, sign);
                if (!inside) { ccx = (minU + maxU) / 2 * ux + (minV + maxV) / 2 * vx + cx; ccy = (minU + maxU) / 2 * uy + (minV + maxV) / 2 * vy + cy; }
                // 对中心与尺寸做坐标下降：缩放 w 直到角点贴边
                double loW = 0, hiW = Math.Min(maxU - minU, (maxV - minV) * aspect);
                if (hiW <= 0) continue;
                for (int it = 0; it < 40; ++it)
                {
                    double mid = (loW + hiW) / 2, hh = mid / aspect;
                    bool ok = true;
                    double[,] cs = { { -mid / 2, -hh / 2 }, { mid / 2, -hh / 2 }, { mid / 2, hh / 2 }, { -mid / 2, hh / 2 } };
                    for (int k = 0; k < 4 && ok; ++k)
                    {
                        double px = ccx + cs[k, 0] * ux + cs[k, 1] * vx, py = ccy + cs[k, 0] * uy + cs[k, 1] * vy;
                        if (!PointInPoly(poly, px, py, sign)) ok = false;
                    }
                    if (ok) loW = mid; else hiW = mid;
                }
                // 沿 u/v 微调中心扩大尺寸
                double bw0 = loW, bh0 = bw0 / aspect;
                for (int pass = 0; pass < 2 && bw0 > 1e-9; ++pass)
                {
                    double[,] dirs = { { 1, 0 }, { -1, 0 }, { 0, 1 }, { 0, -1 } };
                    for (int k = 0; k < 4; ++k)
                    {
                        double step = (pass == 0 ? 0.05 : 0.01) * Math.Min(bw0, bh0);
                        double nx = ccx + dirs[k, 0] * step * ux + dirs[k, 1] * step * vx, ny = ccy + dirs[k, 0] * step * uy + dirs[k, 1] * step * vy;
                        double lo = 0, hi = step * 8;
                        for (int it = 0; it < 25; ++it)
                        {
                            double mid = (lo + hi) / 2; double tx = ccx + dirs[k, 0] * mid * ux + dirs[k, 1] * mid * vx, ty = ccy + dirs[k, 0] * mid * uy + dirs[k, 1] * mid * vy;
                            bool ok = true;
                            double[,] cs = { { -bw0 / 2, -bh0 / 2 }, { bw0 / 2, -bh0 / 2 }, { bw0 / 2, bh0 / 2 }, { -bw0 / 2, bh0 / 2 } };
                            for (int q = 0; q < 4 && ok; ++q)
                            {
                                double px = tx + cs[q, 0] * ux + cs[q, 1] * vx, py = ty + cs[q, 0] * uy + cs[q, 1] * vy;
                                if (!PointInPoly(poly, px, py, sign)) ok = false;
                            }
                            if (ok) lo = mid; else hi = mid;
                        }
                        ccx += dirs[k, 0] * lo * ux + dirs[k, 1] * lo * vx; ccy += dirs[k, 0] * lo * uy + dirs[k, 1] * lo * vy;
                    }
                }
                double score = bw0 * bh0;
                if (score > bestScore) { bestScore = score; bx = ccx; by = ccy; bw = bw0; bh = bh0; bang = angDeg; }
            }
            return "{\"ok\":true,\"rect\":{\"cx\":" + bx.ToString("0.##", CultureInfo.InvariantCulture) + ",\"cy\":" + by.ToString("0.##", CultureInfo.InvariantCulture) + ",\"w\":" + bw.ToString("0.##", CultureInfo.InvariantCulture) + ",\"h\":" + bh.ToString("0.##", CultureInfo.InvariantCulture) + ",\"angle\":" + bang.ToString("0.##", CultureInfo.InvariantCulture) + ",\"x\":" + (bx - bw / 2).ToString("0.##", CultureInfo.InvariantCulture) + ",\"y\":" + (by - bh / 2).ToString("0.##", CultureInfo.InvariantCulture) + "},\"cx\":" + bx.ToString("0.##", CultureInfo.InvariantCulture) + ",\"cy\":" + by.ToString("0.##", CultureInfo.InvariantCulture) + ",\"w\":" + bw.ToString("0.##", CultureInfo.InvariantCulture) + ",\"h\":" + bh.ToString("0.##", CultureInfo.InvariantCulture) + ",\"angle\":" + bang.ToString("0.##", CultureInfo.InvariantCulture) + "}";
        }
        static bool PointInPoly(List<double[]> poly, double x, double y, double sign)
        {
            const double eps = 1e-7;
            for (int i = 0; i < poly.Count; ++i)
            {
                double[] a = poly[i], b = poly[(i + 1) % poly.Count];
                double cross = (b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (x - a[0]);
                if (cross * sign < -eps) return false;
            }
            return true;
        }
    }
}

