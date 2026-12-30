// 战雷涂装工坊 · 原生桌面版（全原生界面 + 自研 C++/D3D11 内核 wtcore.dll）
// 界面按「原桌面版（桌面内核版 · 方案A 精简界面）」的风格与布局 1:1 用 WinForms 自绘还原；
// 不使用 WebView2 / 浏览器 / HTML / 本地端口。启动默认无边框全屏，F11 切回普通窗口。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.IO.Compression;
using System.Net;
using Microsoft.Win32;

namespace WtNative2
{
    static partial class Wt
    {
        const string Dll = "wtcore.dll";
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_version();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr wt_last_error();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr wt_create_window(IntPtr parent, int x, int y, int w, int h);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr wt_get_hwnd(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_destroy(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_resize(IntPtr ctx, int w, int h);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_load_glb(IntPtr ctx, string path);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_load_blk_template(IntPtr ctx, string path);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_model_info(IntPtr ctx, out int tris, out int verts, out double sx, out double sy, out double sz);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_slot_count(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_slot_info(IntPtr ctx, int idx, StringBuilder name, int nameChars, out int w, out int h);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_slot_select(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_slot_active(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_tool(IntPtr ctx, int tool);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_tool(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_color(IntPtr ctx, int r, int g, int b);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_get_color(IntPtr ctx, out int r, out int g, out int b);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_brush(IntPtr ctx, float size, float hard, float op);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_get_brush(IntPtr ctx, out float size, out float hard, out float op);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_undo(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_redo(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_can_undo(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_can_redo(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_count(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_add(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_delete(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_active(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_select(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_visible(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_set_visible(IntPtr ctx, int idx, int vis);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern float wt_layer_opacity(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_set_opacity(IntPtr ctx, int idx, float op);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_painted(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_export_dds(IntPtr ctx, string path, int format);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_export_folder(IntPtr ctx, string folderName, string rootDir, StringBuilder outDir, int outChars, out int files);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_save_png(IntPtr ctx, string path);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_fit_view(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_view(IntPtr ctx, int preset);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_wireframe(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_wireframe(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern float wt_get_fps(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_get_status(IntPtr ctx, StringBuilder buf, int chars);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_render(IntPtr ctx);
        // v2 扩展
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_white_mode(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_white_mode(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_grid(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_grid(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_bg_mode(IntPtr ctx, int mode);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_bg_mode(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_symmetry(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_symmetry(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_decal_load(IntPtr ctx, string path);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_has(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_set_rot(IntPtr ctx, float deg);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern float wt_decal_get_rot(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_stroke_begin(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_stroke_uv(IntPtr ctx, float u0, float v0, float u1, float v1);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_stroke_end(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_stroke_active(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_fill_active(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_grab_slot_bgra(IntPtr ctx, int slot, byte[] outBuf, int maxBytes, out int w, out int h);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_auto_render(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_thumb_bgra(IntPtr ctx, int idx, byte[] outBuf, int tw, int th);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_write_dds_bgra(string path, byte[] bgra, int w, int h, int format);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_effect(IntPtr ctx, int kind, float strength);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_duplicate(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_flip(IntPtr ctx, int axis);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_test_paint_stroke(IntPtr ctx, float u0, float v0, float u1, float v1);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_test_pick(IntPtr ctx, int x, int y, out float u, out float v, out int slot);
        // v3 扩展
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_undo_count(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_orbit(IntPtr ctx, float dyaw, float dpitch);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_move(IntPtr ctx, int idx, int dir);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_merge_down(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_clear(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_set_blend(IntPtr ctx, int idx, int mode);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_get_blend(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_set_alpha_lock(IntPtr ctx, int idx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_get_alpha_lock(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_set_solo(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_get_solo(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_blur(IntPtr ctx, float radius);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_import_slot_bgra(IntPtr ctx, int slot, int w, int h, byte[] bgra);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_pbr(IntPtr ctx, float rough, float metal);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_save_slot_png(IntPtr ctx, int slot, string path);
        // v4 扩展
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_brush_shape(IntPtr ctx, int shape);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_brush_shape(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_brush_spacing(IntPtr ctx, float pct);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern float wt_get_brush_spacing(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_continuous(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_continuous(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_set_flip(IntPtr ctx, int fh, int fv);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_get_flip(IntPtr ctx, out int fh, out int fv);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_set_tint(IntPtr ctx, int mode, int r, int g, int b);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_sel_set_rect(IntPtr ctx, float u0, float v0, float u1, float v1);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_sel_clear(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_sel_has(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_mask_from_sel(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_mask_enabled(IntPtr ctx, int idx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_mask_get_enabled(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_mask_invert(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_layer_mask_delete(IntPtr ctx, int idx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_layer_mask_has(IntPtr ctx, int idx);
        // v6 扩展：刻蚀 / 贴花落点
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_etch(IntPtr ctx, float depth, float lx, float ly);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_etch_mask(IntPtr ctx, int mw, int mh, byte[] mask, float u, float v, float widthPx, float rotDeg, float depth);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_place_count(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_place_get(IntPtr ctx, int i, out float u, out float v, out float widthPx, out float rotDeg, out float op, out int flags, out int slot);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_place_set(IntPtr ctx, int i, float u, float v, float widthPx, float rotDeg, float op, int flags);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_place_remove(IntPtr ctx, int i);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_place_clear(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_shared_overlay(IntPtr ctx, int slot, int size, byte[] outBgra);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_shared_stats(IntPtr ctx, out int totalFaces, out int sharedFaces, out int texCovered, out int texExclusive, out double texelSafeRatio, out double areaSafeRatio);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_slot_coverage(IntPtr ctx, int idx, out int covered, out int exclusive);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_shared_view(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_shared_view(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_region_click(IntPtr ctx, int x, int y, int mode);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_region_paint(IntPtr ctx, int x, int y, int mode);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_overlay_geom(IntPtr ctx, float[] out10);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_test_decal_click(IntPtr ctx, int x, int y);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_test_decal_handle_drag(IntPtr ctx, int handle, int dx, int dy);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_flood_fill(IntPtr ctx, int x, int y, float tol);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_airbrush(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_airbrush(IntPtr ctx);
        // v5 扩展：局部模糊/区块选面/对称/共用区/光照/导出过滤/刻蚀着色/落点复制与隐藏
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_symmetry_ex(IntPtr ctx, int mask);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_symmetry_ex(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_shared_paint(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_shared_paint(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_light_mode(IntPtr ctx, int mode);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_light_mode(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_region_count(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_region_slot_stats(IntPtr ctx, out int activeSlot, out int activeFaces, out int otherFaces, [Out] int[] outSlots, [Out] int[] outFaces, int maxN);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_region_fill(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_region_clear(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_export_filter(IntPtr ctx, int[] slots, int n);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_etch_color(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_etch_color(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_place_dup(IntPtr ctx, int i);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_hover_uv(IntPtr ctx, out float u, out float v, out int slot);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_brush_dynamics(IntPtr ctx, float jitterPct, float angleDeg, float smoothPct, int marker);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_get_brush_dynamics(IntPtr ctx, out float jitterPct, out float angleDeg, out float smoothPct, out int marker);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_pick_auto_back(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_pick_auto_back(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_effect_region_only(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_effect_region_only(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_etch_color_rgb(IntPtr ctx, int on, int r, int g, int b);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_get_etch_color_rgb(IntPtr ctx, out int on, out int r, out int g, out int b);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_last_click(IntPtr ctx, out float u, out float v, out int slot, out int seq);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_clear_last_click(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_set_scope(IntPtr ctx, int single);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_get_scope(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_set_tint2(IntPtr ctx, int on, int inR, int inG, int inB, int outR, int outG, int outB);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_get_tint2(IntPtr ctx, out int on, out int inR, out int inG, out int inB, out int outR, out int outG, out int outB);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_palette(IntPtr ctx, out int inR, out int inG, out int inB, out int outR, out int outG, out int outB);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_place_set_tint(IntPtr ctx, int i, int on, int inR, int inG, int inB, int outR, int outG, int outB);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_place_get_tint(IntPtr ctx, int i, out int on, out int inR, out int inG, out int inB, out int outR, out int outG, out int outB);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_decal_place_selected(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_decal_place_select(IntPtr ctx, int i);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_export_options(IntPtr ctx, int ddsFormat, int mipMode, int size, int bleedPx, int seamFill, int normalMap, float normalStrength);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_get_export_options(IntPtr ctx, out int ddsFormat, out int mipMode, out int size, out int bleedPx, out int seamFill, out int normalMap, out float normalStrength);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern void wt_set_export_names(IntPtr ctx, string blkStem, string innerName);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] public static extern int wt_get_export_names(IntPtr ctx, StringBuilder blkStem, int stemChars, StringBuilder innerName, int innerChars);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_redo_count(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_show_brush_ring(IntPtr ctx, int on);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int wt_get_show_brush_ring(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_set_pen_options(IntPtr ctx, int pressureOn, int curve, int minPct, int alphaOn, int eraserTip, int rejectTouch);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void wt_get_pen_options(IntPtr ctx, out int pressureOn, out int curve, out int minPct, out int alphaOn, out int eraserTip, out int rejectTouch);

        public static string LastError()
        {
            try { IntPtr p = wt_last_error(); return p == IntPtr.Zero ? "" : Marshal.PtrToStringUni(p); } catch { return ""; }
        }
    }

    static class Th
    {
        public static float Ui = 1f;
        public static bool Light = false;
        public static int S(int v) { return (int)Math.Round(v * Ui); }
        // 浅色主题：对原深色调色板做 HSL 明度反转（保留色相/饱和度），所有通过 Th.Rgb 生成的颜色自动适配
        public static Color Rgb(int r, int g, int b) { return Map(Color.FromArgb(r, g, b)); }
        public static Color Rgb(int a, int r, int g, int b) { return Map(Color.FromArgb(a, r, g, b)); }
        public static Color Map(Color c)
        {
            if (!Light || c.A == 0) return c;
            double R = c.R / 255.0, G = c.G / 255.0, B = c.B / 255.0;
            double mx = Math.Max(R, Math.Max(G, B)), mn = Math.Min(R, Math.Min(G, B));
            double L = (mx + mn) / 2.0, h = 0, s = 0;
            if (mx != mn)
            {
                double d = mx - mn;
                s = L > 0.5 ? d / (2.0 - mx - mn) : d / (mx + mn);
                if (mx == R) h = (G - B) / d + (G < B ? 6 : 0);
                else if (mx == G) h = (B - R) / d + 2;
                else h = (R - G) / d + 4;
                h /= 6.0;
            }
            double L2 = 1.0 - L;
            // 略微压缩对比，避免纯黑/纯白刺眼
            L2 = 0.06 + L2 * 0.88;
            if (L2 < 0.02) L2 = 0.02; if (L2 > 0.98) L2 = 0.98;
            double q = L2 < 0.5 ? L2 * (1 + s) : L2 + s - L2 * s, p2 = 2 * L2 - q;
            Func<double, double> hue = t =>
            {
                if (t < 0) t += 1; if (t > 1) t -= 1;
                if (t < 1.0 / 6) return p2 + (q - p2) * 6 * t;
                if (t < 0.5) return q;
                if (t < 2.0 / 3) return p2 + (q - p2) * (2.0 / 3 - t) * 6;
                return p2;
            };
            if (s == 0) return Color.FromArgb(c.A, (int)Math.Round(L2 * 255), (int)Math.Round(L2 * 255), (int)Math.Round(L2 * 255));
            return Color.FromArgb(c.A, (int)Math.Round(hue(h + 1.0 / 3) * 255), (int)Math.Round(hue(h) * 255), (int)Math.Round(hue(h - 1.0 / 3) * 255));
        }
        // 取自原桌面版 style.css 的调色板
        public static Color Bg { get { return Map(Color.FromArgb(0x0b, 0x0d, 0x11)); } }
        public static Color Bg2 { get { return Map(Color.FromArgb(0x0f, 0x12, 0x18)); } }
        public static Color Panel { get { return Map(Color.FromArgb(0x15, 0x19, 0x20)); } }
        public static Color Panel2 { get { return Map(Color.FromArgb(0x1b, 0x20, 0x29)); } }
        public static Color Line { get { return Map(Color.FromArgb(0x2a, 0x30, 0x38)); } }
        public static Color Line2 { get { return Map(Color.FromArgb(0x35, 0x3c, 0x47)); } }
        public static Color Text { get { return Map(Color.FromArgb(0xd8, 0xde, 0xe8)); } }
        public static Color Dim { get { return Map(Color.FromArgb(0x8d, 0x97, 0xa6)); } }
        public static Color Faint { get { return Map(Color.FromArgb(0x60, 0x6b, 0x7a)); } }
        public static Color Accent { get { return Map(Color.FromArgb(0xff, 0x7a, 0x1a)); } }
        public static Color Accent2 { get { return Map(Color.FromArgb(0xff, 0xb1, 0x5e)); } }
        public static Color Good { get { return Map(Color.FromArgb(0x64, 0xd3, 0x9a)); } }
        public static Color Danger { get { return Map(Color.FromArgb(0xff, 0x6b, 0x6b)); } }
        public static Color TopBg { get { return Map(Color.FromArgb(12, 15, 20)); } }
        public static Color CanvasBg { get { return Map(Color.FromArgb(12, 15, 20)); } }
        public static Color StageBg { get { return Map(Color.FromArgb(7, 9, 12)); } }
        public static Color DrawerBg { get { return Map(Color.FromArgb(16, 20, 26)); } }
        public static Color Body { get { return Map(Color.FromArgb(0xcd, 0xd5, 0xe0)); } }
        public static Color LabelDim { get { return Map(Color.FromArgb(0xaa, 0xb4, 0xc2)); } }
        public static Color Sec { get { return Map(Color.FromArgb(0x9a, 0xa5, 0xb4)); } }

        public static readonly Font FBase = new Font("Microsoft YaHei UI", 9f);
        public static readonly Font FBold = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
        public static readonly Font FSmall = new Font("Microsoft YaHei UI", 8.25f);
        public static readonly Font FSmallBold = new Font("Microsoft YaHei UI", 8.25f, FontStyle.Bold);
        public static readonly Font FTiny = new Font("Microsoft YaHei UI", 7.5f);
        public static readonly Font FTinyBold = new Font("Microsoft YaHei UI", 7.5f, FontStyle.Bold);
        public static readonly Font FTitle = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
        public static readonly Font FMark = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
        public static readonly Font FBig = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold);
        public static readonly Font FIcon = new Font("Segoe UI Symbol", 11f);
        public static readonly Font FKey = new Font("Consolas", 6.5f);
        public static readonly Font FMono = new Font("Consolas", 7.5f);

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            int d = Math.Max(1, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
            if (d <= 2) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static void FillRound(Graphics g, Rectangle r, int rad, Color c)
        {
            using (GraphicsPath p = Round(r, rad))
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }
        public static void DrawRound(Graphics g, Rectangle r, int rad, Color fill, Color border)
        {
            using (GraphicsPath p = Round(r, rad))
            {
                if (fill.A > 0) using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (border.A > 0) using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, p);
            }
        }
        public static void FillRoundGrad(Graphics g, Rectangle r, int rad, Color top, Color bottom)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = Round(r, rad))
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(r.X, r.Y, r.Width, Math.Max(2, r.Height)), top, bottom, 90f)) g.FillPath(b, p);
        }
    }

    // 圆角卡片容器
    class Card : Panel
    {
        public int Radius = 10;
        public Color Fill = Th.Panel;
        public Color Border = Th.Line;
        public bool Dashed = false;
        public Color GradTop = Color.Empty, GradBottom = Color.Empty;
        public Action<Graphics> PaintExtra;
        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Fill;
        }
        public void SetFill(Color c) { Fill = c; BackColor = c; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Th.Bg);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (GradTop != Color.Empty)
            {
                using (GraphicsPath p = Th.Round(r, Radius))
                using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, Width), Math.Max(2, Height)), GradTop, GradBottom, 70f)) g.FillPath(b, p);
            }
            else Th.FillRound(g, r, Radius, Fill);
            if (Border.A > 0)
            {
                if (Dashed)
                {
                    using (GraphicsPath p = Th.Round(r, Radius))
                    using (Pen pen = new Pen(Border, 2f)) { pen.DashStyle = DashStyle.Dash; pen.DashPattern = new float[] { 4f, 2.5f }; g.DrawPath(pen, p); }
                }
                else
                {
                    using (GraphicsPath p = Th.Round(r, Radius))
                    using (Pen pen = new Pen(Border, 1f)) g.DrawPath(pen, p);
                }
            }
            if (PaintExtra != null) PaintExtra(g);
        }
        // 供子控件把自身矩形区域重绘成卡片底色（渐变/纯色），避免出现色块
        public void PaintChildBg(Graphics g, Rectangle childBounds)
        {
            GraphicsState st = g.Save();
            g.SetClip(childBounds, CombineMode.Replace);
            g.TranslateTransform(-childBounds.X, -childBounds.Y);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (SolidBrush b0 = new SolidBrush(Th.Bg)) g.FillRectangle(b0, 0, 0, Width, Height);
            if (GradTop != Color.Empty)
            {
                using (GraphicsPath p = Th.Round(r, Radius))
                using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, Width), Math.Max(2, Height)), GradTop, GradBottom, 70f)) g.FillPath(b, p);
            }
            else
            {
                using (GraphicsPath p = Th.Round(r, Radius))
                using (SolidBrush b = new SolidBrush(Fill)) g.FillPath(b, p);
            }
            g.Restore(st);
        }
    }

    // 自绘文本
    class Txt : Control
    {
        public Color Fg = Th.Text;
        public TextFormatFlags Fmt = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        public Txt(string text) { Text = text; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); TabStop = false; BackColor = Color.Transparent; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (BackColor.A == 0 && Parent != null)
            {
                Card pc = Parent as Card;
                if (pc != null) pc.PaintChildBg(g, Bounds);
                else g.Clear(Parent.BackColor);
            }
            else g.Clear(BackColor);
            Rectangle r = new Rectangle(0, 0, Width, Height);
            if (Fmt == (TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis)) TextRenderer.DrawText(g, Text, Font, r, Fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            else if (Fmt == (TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak)) TextRenderer.DrawText(g, Text, Font, r, Fg, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            else TextRenderer.DrawText(g, Text, Font, r, Fg, Fmt);
        }
        public void Set(string t) { if (Text != t) { Text = t; Invalidate(); } }
    }

    enum BtnKind { Normal, Primary, Small, SmallPrimary, Vehicle, Ghost, Save, Tab, StudioTab, Mini, MiniDanger, Pill, Rail, Hud, ViewBtn, Choice }

    class Btn : Control
    {
        public BtnKind Kind;
        public bool On;
        public string Icon = "", Key = "", Title = "", Desc = "";
        bool hover, down;
        public Btn(string text, BtnKind kind)
        {
            Text = text; Kind = kind;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; TabStop = false; Font = FontOf(kind); BackColor = Th.Panel;
        }
        public static Font FontOf(BtnKind k)
        {
            switch (k)
            {
                case BtnKind.Small: case BtnKind.SmallPrimary: return Th.FSmallBold;
                case BtnKind.StudioTab: case BtnKind.ViewBtn: return Th.FSmallBold;
                case BtnKind.Mini: case BtnKind.MiniDanger: case BtnKind.Pill: case BtnKind.Hud: return Th.FTiny;
                case BtnKind.Rail: return Th.FTiny;
                case BtnKind.Choice: return Th.FBold;
                default: return Th.FBold;
            }
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color pbg = Parent != null ? Parent.BackColor : Th.Panel;
            Card pcd = Parent as Card;
            if (pcd != null) pcd.PaintChildBg(g, Bounds); else g.Clear(pbg);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            bool en = Enabled;
            Color bg = Color.Transparent, bd = Color.Transparent, fg = Th.Text;
            int rad = 7; float dim = en ? 1f : 0.45f;
            switch (Kind)
            {
                case BtnKind.Normal: case BtnKind.Small:
                    rad = Kind == BtnKind.Normal ? 7 : 6;
                    bg = down ? Th.Panel2 : (hover ? Th.Rgb(0x25, 0x2c, 0x37) : Th.Rgb(0x1d, 0x23, 0x2d));
                    bd = hover ? Th.Rgb(0x4b, 0x56, 0x66) : Th.Rgb(0x35, 0x3d, 0x49);
                    fg = hover ? Color.White : Th.Body; break;
                case BtnKind.Primary: case BtnKind.SmallPrimary:
                    rad = Kind == BtnKind.Primary ? 7 : 6;
                    Th.FillRoundGrad(g, r, rad, hover ? Th.Rgb(255, 150, 63) : Th.Rgb(0xff, 0x8a, 0x2c), hover ? Th.Rgb(0xf5, 0x6c, 0x08) : Th.Rgb(0xe7, 0x61, 0x00));
                    using (GraphicsPath p = Th.Round(r, rad)) using (Pen pen = new Pen(Th.Rgb(0xff, 0x9a, 0x45), 1f)) g.DrawPath(pen, p);
                    fg = Th.Rgb(0x1a, 0x0b, 0x00); break;
                case BtnKind.Vehicle:
                    rad = 8; bg = hover ? Th.Rgb(0x20, 0x28, 0x33) : Th.Rgb(0x16, 0x1c, 0x25);
                    bd = hover ? Th.Rgb(0x6a, 0x77, 0x88) : Th.Rgb(0x3d, 0x46, 0x54); fg = hover ? Color.White : Th.Body; break;
                case BtnKind.Ghost:
                    rad = 8; bg = hover ? Th.Rgb(0x16, 0x1c, 0x25) : Color.Transparent;
                    bd = Th.Rgb(0x3a, 0x45, 0x52); fg = hover ? Color.White : Th.Rgb(0xae, 0xb9, 0xc7); break;
                case BtnKind.Save:
                    rad = 8;
                    Th.FillRoundGrad(g, r, rad, hover ? Th.Rgb(0x4a, 0x36, 0x16) : Th.Rgb(0x3a, 0x2a, 0x12), hover ? Th.Rgb(0x33, 0x26, 0x0f) : Th.Rgb(0x2a, 0x1f, 0x0e));
                    using (GraphicsPath p = Th.Round(r, rad)) using (Pen pen = new Pen(hover ? Th.Rgb(0xc9, 0x8a, 0x1f) : Th.Rgb(0x8a, 0x5a, 0x12), 1f)) g.DrawPath(pen, p);
                    fg = hover ? Th.Rgb(0xff, 0xe0, 0xa3) : Th.Rgb(0xff, 0xcf, 0x7a); break;
                case BtnKind.Tab:
                    rad = 7;
                    bg = On ? Th.Rgb(0x24, 0x2a, 0x34) : (hover ? Th.Rgb(0x17, 0x1c, 0x24) : Color.Transparent);
                    bd = On ? Th.Rgb(0x3a, 0x42, 0x50) : Color.Transparent;
                    fg = On || hover ? Color.White : Th.Dim; break;
                case BtnKind.StudioTab:
                    rad = 6;
                    bg = On ? Th.Rgb(0x2a, 0x1b, 0x0f) : (hover ? Th.Rgb(0x1d, 0x24, 0x2f) : Th.Rgb(0x16, 0x1b, 0x23));
                    bd = On ? Th.Rgb(0xff, 0x8a, 0x2f) : (hover ? Th.Rgb(0x44, 0x50, 0x61) : Th.Rgb(0x28, 0x30, 0x3b));
                    fg = On ? Th.Rgb(0xff, 0xd2, 0xa4) : (hover ? Color.White : Th.Rgb(0x8e, 0x99, 0xa8)); break;
                case BtnKind.Mini:
                    rad = 5;
                    bg = On ? Th.Rgb(0x2b, 0x1a, 0x0e) : (hover ? Th.Rgb(0x1c, 0x23, 0x2d) : Th.Rgb(0x15, 0x1a, 0x21));
                    bd = On ? Th.Rgb(0xff, 0x8a, 0x2f) : (hover ? Th.Rgb(0x5c, 0x68, 0x78) : Th.Rgb(0x2d, 0x35, 0x41));
                    fg = On ? Th.Rgb(0xff, 0xd2, 0xa4) : (hover ? Color.White : Th.Rgb(0x9a, 0xa5, 0xb4)); break;
                case BtnKind.MiniDanger:
                    rad = 5; bg = hover ? Th.Rgb(0x35, 0x1d, 0x21) : Th.Rgb(0x28, 0x18, 0x1b);
                    bd = hover ? Th.Rgb(0x7b, 0x3a, 0x40) : Th.Rgb(0x4a, 0x2a, 0x2e); fg = Th.Rgb(0xff, 0x9b, 0x9b); break;
                case BtnKind.Pill:
                    rad = 12;
                    bg = On ? Th.Rgb(0x2b, 0x1a, 0x0e) : (hover ? Th.Rgb(0x1c, 0x22, 0x2c) : Th.Rgb(0x15, 0x1a, 0x22));
                    bd = On ? Th.Rgb(0xff, 0x8a, 0x2f) : (hover ? Th.Rgb(0x5b, 0x67, 0x78) : Th.Rgb(0x35, 0x3d, 0x49));
                    fg = On ? Th.Rgb(0xff, 0xd2, 0xa4) : (hover ? Color.White : Th.Rgb(0x9a, 0xa5, 0xb4)); break;
                case BtnKind.Rail:
                    rad = 7;
                    bg = On ? Th.Rgb(0x2e, 0x20, 0x13) : (hover ? Th.Rgb(0x1f, 0x26, 0x30) : Color.Transparent);
                    bd = On ? Th.Rgb(0xff, 0x8a, 0x2f) : (hover ? Th.Rgb(0x34, 0x3e, 0x4c) : Color.Transparent);
                    fg = On ? Th.Rgb(0xff, 0xd2, 0xa4) : (hover ? Color.White : Th.Rgb(0x8f, 0x9a, 0xa9)); break;
                case BtnKind.Hud:
                    rad = 5; bg = hover ? Th.Rgb(0x25, 0x2e, 0x3a) : Th.Rgb(0x1b, 0x22, 0x2c);
                    bd = Th.Rgb(0x2a, 0x33, 0x40); fg = hover ? Color.White : Th.Rgb(0xaa, 0xb4, 0xc2); break;
                case BtnKind.ViewBtn:
                    rad = 8; bg = hover ? Th.Rgb(0x18, 0x1f, 0x29) : Th.Rgb(0x10, 0x14, 0x1b);
                    bd = hover ? Th.Rgb(0x56, 0x63, 0x74) : Th.Rgb(0x33, 0x3d, 0x4a); fg = hover ? Color.White : Th.Rgb(0xc8, 0xd2, 0xdf); break;
                case BtnKind.Choice:
                    rad = 8;
                    if (On) { bg = hover ? Th.Rgb(0x35, 0x22, 0x12) : Th.Rgb(0x2a, 0x1c, 0x0f); bd = hover ? Th.Rgb(0xff, 0xa6, 0x5f) : Th.Rgb(0xff, 0x8a, 0x2f); }
                    else { bg = hover ? Th.Rgb(0x1b, 0x22, 0x2c) : Th.Rgb(0x14, 0x1a, 0x22); bd = hover ? Th.Rgb(0x5b, 0x67, 0x78) : Th.Rgb(0x35, 0x3d, 0x49); }
                    fg = On ? Th.Rgb(0xff, 0xd2, 0xa4) : Th.Text; break;
            }
            if (en) Th.DrawRound(g, r, rad, bg, bd);
            else { Color eb = bg.A > 0 ? bg : pbg; Th.DrawRound(g, r, rad, eb, bd); }
            Color fgc = en ? fg : Th.Rgb(96, 104, 118);
            if (Kind == BtnKind.Choice)
            {
                TextRenderer.DrawText(g, Title != "" ? Title : Text, Th.FBold, new Rectangle(Th.S(12), Th.S(7), r.Width - Th.S(20), Th.S(18)), fgc, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, Desc, Th.FTiny, new Rectangle(Th.S(12), Th.S(25), r.Width - Th.S(20), Th.S(14)), On ? Th.Rgb(0xe0, 0xa8, 0x75) : Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                return;
            }
            if (Kind == BtnKind.Rail)
            {
                Color ico = fgc;
                if (Icon != "") TextRenderer.DrawText(g, Icon, Th.FIcon, new Rectangle(0, Th.S(2), Width, Th.S(22)), ico, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, Text, Th.FTiny, new Rectangle(0, Th.S(22), Width, Th.S(15)), fgc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (Key != "") TextRenderer.DrawText(g, Key, Th.FKey, new Rectangle(0, Th.S(2), Width - Th.S(4), Th.S(10)), On ? Th.Rgb(0xff, 0xc3, 0x8d) : Th.Rgb(0x5f, 0x6b, 0x7a), TextFormatFlags.Right | TextFormatFlags.Top);
                return;
            }
            string label = Icon != "" ? Icon + " " + Text : Text;
            TextRenderer.DrawText(g, label, Font, r, fgc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    class SectionHead : Control
    {
        public string Title = "", Mini = "";
        public bool Expanded = true;
        public event EventHandler Toggle;
        bool hover;
        public SectionHead(string title)
        {
            Title = title; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; TabStop = false;
        }
        public void SetMini(string s) { if (Mini != s) { Mini = s; Invalidate(); } }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Toggle != null) Toggle(this, EventArgs.Empty); base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Rectangle r = new Rectangle(0, 0, Width, Height);
            TextRenderer.DrawText(g, Title, Th.FSmallBold, r, hover ? Color.White : Th.Sec, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            int symW = Th.S(16);
            string sym = Expanded ? "−" : "+";
            TextRenderer.DrawText(g, sym, Th.FTitle, new Rectangle(Width - symW, 0, symW, Height), Th.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            if (Mini != "")
                TextRenderer.DrawText(g, Mini, Th.FTiny, new Rectangle(Th.S(48), 0, Width - symW - Th.S(54), Height), Th.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    class SliderRow : Control
    {
        public string Label = "", Unit = "";
        public double Min = 0, Max = 100, Value = 50;
        public event EventHandler Changed;
        bool drag;
        public SliderRow()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; TabStop = false;
        }
        int SliderW { get { return Th.S(96); } }
        double T() { return Max <= Min ? 0 : Math.Max(0, Math.Min(1, (Value - Min) / (Max - Min))); }
        string ValText()
        {
            int v = (int)Math.Round(Value);
            if (Unit == "px") return v + " px";
            if (Unit == "%") return v + "%";
            if (Unit == "°") return v + "°";
            return v.ToString();
        }
        public void SetValue(double v, bool fire)
        {
            v = Math.Max(Min, Math.Min(Max, v));
            if (Math.Abs(v - Value) < 0.001) { Invalidate(); return; }
            Value = v; Invalidate();
            if (fire && Changed != null) Changed(this, EventArgs.Empty);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            bool en = Enabled;
            int sx = Width - SliderW;
            TextRenderer.DrawText(g, Label, Th.FSmall, new Rectangle(0, 0, Math.Max(10, sx - Th.S(60)), Height), en ? Th.LabelDim : Th.Faint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, ValText(), Th.FSmallBold, new Rectangle(Math.Max(0, sx - Th.S(66)), 0, Th.S(60), Height), en ? Th.Accent2 : Th.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            int th = Th.S(4), cy = Height / 2;
            Rectangle track = new Rectangle(sx, cy - th / 2, SliderW, th);
            Th.FillRound(g, track, th / 2, en ? Th.Rgb(0x30, 0x38, 0x46) : Th.Rgb(0x20, 0x24, 0x2e));
            int kx = sx + (int)Math.Round(T() * SliderW);
            if (kx > sx + 2) Th.FillRound(g, new Rectangle(sx, cy - th / 2, kx - sx, th), th / 2, en ? Th.Accent : Th.Rgb(0x5c, 0x50, 0x42));
            int kr = Th.S(5);
            using (SolidBrush b = new SolidBrush(en ? Th.Rgb(240, 242, 246) : Th.Rgb(96, 104, 118))) g.FillEllipse(b, new Rectangle(kx - kr, cy - kr, kr * 2, kr * 2));
        }
        void SetFromX(int x)
        {
            int sx = Width - SliderW;
            double t = (double)(x - sx) / SliderW;
            t = Math.Max(0, Math.Min(1, t));
            double v = Math.Round(Min + (Max - Min) * t);
            SetValue(v, true);
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Enabled) { drag = true; SetFromX(e.X); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag && Enabled) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!Enabled) return;
            double step = (Max - Min) > 200 ? 5 : (Max - Min) > 60 ? 2 : 1;
            SetValue(Value + (e.Delta > 0 ? step : -step), true);
            base.OnMouseWheel(e);
        }
    }

    class SwatchRow : Control
    {
        public Color[] Colors = new Color[] { Th.Rgb(0xff, 0x6a, 0x14), Th.Rgb(242, 242, 242), Th.Rgb(0xb0, 0x34, 0x34), Th.Rgb(0x3f, 0x8a, 0x4f), Th.Rgb(0x3f, 0x6f, 0xa8), Th.Rgb(0xb8, 0x95, 0x52), Th.Rgb(0x7d, 0x85, 0x8f), Th.Rgb(0x7a, 0x4a, 0xa8) };
        public Color Current = Th.Rgb(0xff, 0x6a, 0x14);
        public event Action<Color> Pick;
        public SwatchRow()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; TabStop = false;
        }
        int Cell { get { return Th.S(20); } }
        int Gap { get { return Th.S(4); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            for (int i = 0; i < Colors.Length; ++i)
            {
                Rectangle r = new Rectangle(i * (Cell + Gap), (Height - Cell) / 2, Cell, Cell);
                if (r.Right > Width) break;
                Th.FillRound(g, r, Th.S(4), Colors[i]);
                bool act = Colors[i].ToArgb() == Current.ToArgb();
                using (Pen p = new Pen(act ? Th.Accent : Th.Rgb(0x39, 0x42, 0x4e), act ? 2f : 1f)) using (GraphicsPath gp = Th.Round(r, Th.S(4))) g.DrawPath(p, gp);
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int i = e.X / (Cell + Gap);
                if (i >= 0 && i < Colors.Length && i * (Cell + Gap) + Cell <= Width)
                {
                    Current = Colors[i]; Invalidate();
                    if (Pick != null) Pick(Current);
                }
            }
            base.OnMouseDown(e);
        }
    }

    class Badge : Control
    {
        public Badge() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); TabStop = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Th.DrawRound(g, r, Height / 2, Th.Rgb(0x10, 0x23, 0x1a), Th.Rgb(0x2e, 0x5a, 0x44));
            int dx = Th.S(12), dy = (Height - Th.S(6)) / 2;
            using (SolidBrush b = new SolidBrush(Th.Good)) g.FillEllipse(b, dx, dy, Th.S(6), Th.S(6));
            TextRenderer.DrawText(g, Text, Th.FTiny, new Rectangle(dx + Th.S(12), 0, Width - dx - Th.S(16), Height), Th.Rgb(0xa8, 0xe6, 0xc8), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }

    // 顶栏品牌区
    class BrandCtl : Control
    {
        public BrandCtl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            int m = Th.S(32);
            Rectangle mr = new Rectangle(0, (Height - m) / 2, m, m);
            using (GraphicsPath p = Th.Round(mr, Th.S(9)))
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, m, m), Th.Rgb(0xff, 0x8b, 0x2d), Th.Rgb(0xb9, 0x48, 0x00), 145f)) g.FillPath(b, p);
            TextRenderer.DrawText(g, "涂", Th.FMark, mr, Th.Rgb(0x18, 0x0b, 0x02), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            int tx = m + Th.S(10);
            Size s1 = TextRenderer.MeasureText(g, "涂装工坊 ", Th.FTitle, new Size(1000, 40), TextFormatFlags.NoPadding);
            int ty = (Height - Th.S(22)) / 2;
            TextRenderer.DrawText(g, "涂装工坊 ", Th.FTitle, new Point(tx, ty), Th.Rgb(0xea, 0xee, 0xf4), TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "桌面版", Th.FTitle, new Point(tx + s1.Width, ty), Th.Accent2, TextFormatFlags.NoPadding);
        }
    }

    // 下拉选择（自绘，替代系统 ComboBox 的浅色按钮）
    class Picker : Control
    {
        public string[] Items = new string[0];
        public int SelectedIndex = 0;
        public event EventHandler SelectedIndexChanged;
        bool hover;
        public Picker()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; TabStop = false;
        }
        public string SelectedText { get { return (SelectedIndex >= 0 && SelectedIndex < Items.Length) ? Items[SelectedIndex] : ""; } }
        public void SelectIndex(int i, bool fire = true)
        {
            if (i < 0 || i >= Items.Length || i == SelectedIndex) return;
            SelectedIndex = i; Invalidate();
            if (fire && SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Items.Length > 0)
            {
                ContextMenuStrip m = new ContextMenuStrip { BackColor = Th.Rgb(0x12, 0x17, 0x1f), ForeColor = Th.Rgb(0xcb, 0xd5, 0xe1), Renderer = new DarkMenuRenderer(), Font = Th.FSmallBold, ShowImageMargin = false };
                for (int i = 0; i < Items.Length; ++i)
                {
                    int ii = i;
                    ToolStripMenuItem it = new ToolStripMenuItem(Items[i]);
                    it.Checked = (i == SelectedIndex);
                    it.Click += (s2, e2) => { SelectIndex(ii); };
                    m.Items.Add(it);
                }
                m.Show(this, new Point(0, Height + 2));
            }
            base.OnMouseDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Th.DrawRound(g, r, Th.S(6), hover ? Th.Rgb(0x15, 0x1b, 0x24) : Th.Rgb(0x0d, 0x10, 0x15), hover ? Th.Rgb(0x5a, 0x64, 0x74) : Th.Rgb(0x2f, 0x39, 0x46));
            TextRenderer.DrawText(g, SelectedText, Th.FSmall, new Rectangle(Th.S(9), 0, Width - Th.S(26), Height), Th.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, "▾", Th.FSmall, new Rectangle(Width - Th.S(20), 0, Th.S(14), Height), Th.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }

    // 图层面板（PS 逻辑）：最上层显示在最上、底图在最下；每层独立缩略图 + 眼睛；点哪层就画哪层
    class LayerList : Control
    {
        public int SelectedIndex = -1, ActiveIndex = 0; // 均为内核图层序号（0 = 底图）
        public event Action<int> SelectedChanged;
        public event Action<int> EyeClicked;
        public event Action<int> RenameRequested;
        List<string[]> rows = new List<string[]>(); // 内核顺序 [name, visible("1"/"0"), opacity, painted("1"/"0")]
        List<Bitmap> thumbs = new List<Bitmap>();
        int rowH, scroll = 0, hover = -1;
        public LayerList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Th.DrawerBg; Cursor = Cursors.Hand; TabStop = false;
            rowH = Th.S(30);
        }
        public void SetRows(List<string[]> r, int sel, int act, List<Bitmap> th = null)
        {
            rows = r ?? new List<string[]>();
            SelectedIndex = sel; ActiveIndex = act;
            if (thumbs != null) foreach (Bitmap b in thumbs) { try { b.Dispose(); } catch { } }
            thumbs = th ?? new List<Bitmap>();
            int maxScroll = Math.Max(0, rows.Count * rowH - Height);
            scroll = Math.Max(0, Math.Min(scroll, maxScroll));
            Invalidate();
        }
        // 显示行(0=最上面) ↔ 内核图层号（最高层在最上，底图在最下）
        int RowToLayer(int d) { return rows.Count - 1 - d; }
        int LayerToRow(int k) { return rows.Count - 1 - k; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int d = (e.Y + scroll) / rowH;
            int nh = (d >= 0 && d < rows.Count) ? RowToLayer(d) : -1;
            if (nh != hover) { hover = nh; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int maxScroll = Math.Max(0, rows.Count * rowH - Height);
            scroll = Math.Max(0, Math.Min(maxScroll, scroll - (e.Delta > 0 ? -1 : 1) * rowH));
            Invalidate(); base.OnMouseWheel(e);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int d = (e.Y + scroll) / rowH;
                int k = (d >= 0 && d < rows.Count) ? RowToLayer(d) : -1;
                if (k >= 1 && e.X > Th.S(52))
                {
                    if (RenameRequested != null) RenameRequested(k);
                    return;
                }
            }
            base.OnMouseDoubleClick(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int d = (e.Y + scroll) / rowH;
                if (d >= 0 && d < rows.Count)
                {
                    int k = RowToLayer(d);
                    if (e.X <= Th.S(24))
                    {
                        if (EyeClicked != null) EyeClicked(k);
                        return;
                    }
                    SelectedIndex = k;
                    if (SelectedChanged != null) SelectedChanged(k);
                    Invalidate();
                }
            }
            base.OnMouseDown(e);
        }
        void DrawEye(Graphics g, float cx, float cy, bool vis, bool baseRow)
        {
            float w = Th.S(11), h = Th.S(7);
            Color c = vis ? (baseRow ? Th.Dim : Th.Rgb(0xcf, 0xd7, 0xe2)) : Th.Rgb(0x45, 0x4e, 0x5c);
            using (Pen p = new Pen(c, 1.5f))
            {
                // 眼睛轮廓：上下两条弧
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, cx - w / 2, cy - h, w, h * 1.7f, 200, 140);
                g.DrawArc(p, cx - w / 2, cy - h * 0.7f, w, h * 1.7f, 20, 140);
            }
            if (vis)
            {
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, cx - Th.S(2), cy - Th.S(2), Th.S(4), Th.S(4));
            }
            else
            {
                using (Pen p = new Pen(Th.Rgb(0x5a, 0x63, 0x72), 1.5f)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawLine(p, cx - Th.S(6), cy + Th.S(5), cx + Th.S(6), cy - Th.S(5)); }
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            for (int d = 0; d < rows.Count; ++d)
            {
                int k = RowToLayer(d);
                int y = d * rowH - scroll;
                if (y + rowH <= 0 || y >= Height) continue;
                Rectangle rr = new Rectangle(1, y + 2, Width - 3, rowH - 5);
                bool act = (k == ActiveIndex), sel = (k == SelectedIndex), hov = (k == hover);
                Color bg, bd;
                if (act) { bg = Th.Rgb(0x2c, 0x1c, 0x10); bd = Th.Rgb(0xff, 0x8a, 0x2f); }
                else if (sel || hov) { bg = Th.Rgb(0x1a, 0x21, 0x2b); bd = Th.Rgb(0x35, 0x3d, 0x49); }
                else { bg = Th.Rgb(0x11, 0x15, 0x1b); bd = Th.Rgb(0x25, 0x2c, 0x36); }
                Th.DrawRound(g, rr, Th.S(6), bg, bd);
                bool vis = rows[k][1] == "1";
                DrawEye(g, Th.S(13), rr.Y + rr.Height / 2f, vis, k == 0);
                // 缩略图（透明格 + 该层真实内容）
                int ts = Math.Min(rr.Height - Th.S(4), Th.S(24));
                Rectangle th = new Rectangle(Th.S(26), rr.Y + (rr.Height - ts) / 2, ts, ts);
                using (SolidBrush cb1 = new SolidBrush(Th.Rgb(0x30, 0x36, 0x40))) g.FillRectangle(cb1, th);
                int cs = Math.Max(Th.S(4), ts / 4);
                using (SolidBrush cb2 = new SolidBrush(Th.Rgb(0x20, 0x25, 0x2e)))
                    for (int yy = 0; yy * cs < ts; ++yy) for (int xx = 0; xx * cs < ts; ++xx)
                        if (((xx + yy) & 1) == 0) g.FillRectangle(cb2, th.X + xx * cs, th.Y + yy * cs, Math.Min(cs, ts - xx * cs), Math.Min(cs, ts - yy * cs));
                if (k < thumbs.Count && thumbs[k] != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(thumbs[k], th);
                }
                using (Pen p = new Pen(act ? Th.Rgb(0xff, 0x8a, 0x2f) : Th.Rgb(0x40, 0x48, 0x55), 1f)) g.DrawRectangle(p, th.X, th.Y, th.Width - 1, th.Height - 1);
                // 名称
                Rectangle tr = new Rectangle(th.Right + Th.S(7), rr.Y, rr.Width - th.Right - Th.S(50), rr.Height);
                string nm = rows[k][0];
                TextRenderer.DrawText(g, nm, Th.FSmall, tr, act ? Th.Rgb(0xff, 0xd2, 0xa4) : (vis ? Th.Body : Th.Faint), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, rows[k][2] + "%", Th.FTiny, new Rectangle(rr.Right - Th.S(44), rr.Y, Th.S(38), rr.Height), act ? Th.Rgb(0xff, 0xb1, 0x5e) : Th.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
            if (rows.Count * rowH > Height)
            {
                int sw = Th.S(5);
                int visH = Math.Max(Th.S(18), Height * Height / Math.Max(1, rows.Count * rowH));
                int pos = (int)((float)scroll / Math.Max(1, rows.Count * rowH - Height) * Math.Max(1, Height - visH));
                using (SolidBrush b = new SolidBrush(Th.Rgb(0x2b, 0x33, 0x40))) g.FillRectangle(b, Width - sw - 1, pos, sw, visH);
            }
        }
    }

    // 2D 贴图视图（直接在当前槽位贴图上绘制）
    class Board2D : Control
    {
        IntPtr ctx;
        public int slot = -1;
        public int tool = 0;          // 内核工具号
        public Action<Color> OnPicked;
        public Action AfterStroke;
        public bool selMode = false, hasSel = false; public float sU0, sV0, sU1, sV1;
        bool selecting; float selCurU, selCurV; public Action AfterSel;
        byte[] buf;
        Bitmap bmp;
        int texW = 0, texH = 0;
        float zoom = 1f;
        public bool showShared = false;
        const int ovSize = 256;
        Bitmap ovBmp;
        public void LoadSharedOverlay()
        {
            if (ovBmp != null) { ovBmp.Dispose(); ovBmp = null; }
            if (ctx == IntPtr.Zero || slot < 0 || !showShared) return;
            byte[] ob = new byte[ovSize * ovSize * 4];
            if (Wt.wt_shared_overlay(ctx, slot, ovSize, ob) == 0) return;
            Bitmap b = new Bitmap(ovSize, ovSize, PixelFormat.Format32bppArgb);
            BitmapData bd = b.LockBits(new Rectangle(0, 0, ovSize, ovSize), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try { for (int y = 0; y < ovSize; ++y) Marshal.Copy(ob, y * ovSize * 4, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), ovSize * 4); }
            finally { b.UnlockBits(bd); }
            ovBmp = b;
        }
        PointF pan = PointF.Empty;
        bool dragging, panning;
        Point panStartMouse;
        PointF panStartVal;
        float lastU, lastV;
        public Board2D()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Th.StageBg;
        }
        public void ResetView() { zoom = 1f; pan = PointF.Empty; Invalidate(); }
        public void SetCtx(IntPtr c) { ctx = c; }
        public void Reload()
        {
            if (ctx == IntPtr.Zero || slot < 0) { bmp = null; Invalidate(); return; }
            int w = 0, h = 0;
            Wt.wt_grab_slot_bgra(ctx, slot, null, 0, out w, out h);
            if (w <= 0 || h <= 0) { bmp = null; Invalidate(); return; }
            int need = w * h * 4;
            if (buf == null || buf.Length != need) buf = new byte[need];
            if (Wt.wt_grab_slot_bgra(ctx, slot, buf, need, out w, out h) == 0) { bmp = null; Invalidate(); return; }
            if (texW != w || texH != h || bmp == null)
            {
                if (bmp != null) bmp.Dispose();
                bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                texW = w; texH = h;
            }
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (bd.Stride == w * 4) Marshal.Copy(buf, 0, bd.Scan0, need);
                else for (int y = 0; y < h; ++y) Marshal.Copy(buf, y * w * 4, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), w * 4);
            }
            finally { bmp.UnlockBits(bd); }
            if (showShared) LoadSharedOverlay();
            else if (ovBmp != null) { ovBmp.Dispose(); ovBmp = null; }
            Invalidate();
        }
        RectangleF ImageRect()
        {
            if (texW <= 0 || texH <= 0 || Width < 10 || Height < 10) return RectangleF.Empty;
            float pad = Th.S(20);
            float baseScale = Math.Min((Width - pad * 2) / texW, (Height - pad * 2) / texH);
            if (baseScale <= 0) return RectangleF.Empty;
            float sc = baseScale * zoom;
            float dw = texW * sc, dh = texH * sc;
            float cx = Width / 2f + pan.X, cy = Height / 2f + pan.Y;
            return new RectangleF(cx - dw / 2f, cy - dh / 2f, dw, dh);
        }
        bool MapToTex(int sx, int sy, out float px, out float py)
        {
            RectangleF r = ImageRect();
            px = py = 0;
            if (r.Width <= 0) return false;
            float fx = (sx - r.X) / r.Width * texW;
            float fy = (sy - r.Y) / r.Height * texH;
            if (fx < 0 || fy < 0 || fx >= texW || fy >= texH) return false;
            px = fx; py = fy;
            return true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (bmp != null && texW > 0)
            {
                RectangleF r = ImageRect();
                g.InterpolationMode = zoom < 1.5f ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(bmp, r);
                if (showShared && ovBmp != null) g.DrawImage(ovBmp, r);
                using (Pen p = new Pen(Th.Line, 1f)) g.DrawRectangle(p, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);
                string info = selMode ? string.Format("2D 贴图 · 选区模式：按住左键拖出矩形选区（{0}×{1}）", texW, texH) : string.Format("2D 贴图 · {0}×{1} · {2:0}% · 滚轮缩放 · 右键拖动平移 · 左键绘制", texW, texH, zoom * 100);
                TextRenderer.DrawText(g, info, Th.FSmall, new Rectangle(Th.S(16), Th.S(12), Width - Th.S(32), Th.S(20)), Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                if (selMode && selecting)
                {
                    float x0 = Math.Min(sU0, selCurU), x1 = Math.Max(sU0, selCurU), y0 = Math.Min(sV0, selCurV), y1 = Math.Max(sV0, selCurV);
                    RectangleF sr = new RectangleF(r.X + x0 * r.Width, r.Y + y0 * r.Height, (x1 - x0) * r.Width, (y1 - y0) * r.Height);
                    using (SolidBrush b = new SolidBrush(Th.Rgb(60, 0xff, 0x7a, 0x1a))) g.FillRectangle(b, sr);
                    using (Pen p = new Pen(Th.Accent, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, sr.X, sr.Y, sr.Width, sr.Height);
                }
                else if (hasSel)
                {
                    float x0 = Math.Min(sU0, sU1), x1 = Math.Max(sU0, sU1), y0 = Math.Min(sV0, sV1), y1 = Math.Max(sV0, sV1);
                    RectangleF sr = new RectangleF(r.X + x0 * r.Width, r.Y + y0 * r.Height, (x1 - x0) * r.Width, (y1 - y0) * r.Height);
                    using (Pen p = new Pen(Th.Accent, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, sr.X, sr.Y, sr.Width, sr.Height);
                }
            }
            else
            {
                TextRenderer.DrawText(g, "打开模型后，在这里直接对当前槽位贴图落笔", Th.FSmall, ClientRectangle, Th.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (texW <= 0) return;
            RectangleF r0 = ImageRect();
            float relX = (e.X - r0.X) / Math.Max(1f, r0.Width);
            float relY = (e.Y - r0.Y) / Math.Max(1f, r0.Height);
            zoom = Math.Max(0.5f, Math.Min(16f, zoom * (e.Delta > 0 ? 1.18f : 1f / 1.18f)));
            RectangleF r1 = ImageRect();
            pan.X += (e.X - relX * r1.Width) - r1.X;
            pan.Y += (e.Y - relY * r1.Height) - r1.Y;
            Invalidate();
            base.OnMouseWheel(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (bmp == null || ctx == IntPtr.Zero) return;
            if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle)
            {
                panning = true; panStartMouse = e.Location; panStartVal = pan; Capture = true; return;
            }
            if (e.Button != MouseButtons.Left) return;
            float px, py;
            if (!MapToTex(e.X, e.Y, out px, out py)) return;
            Wt.wt_slot_select(ctx, slot);
            if (selMode)
            {
                selecting = true; sU0 = px / texW; sV0 = py / texH; selCurU = sU0; selCurV = sV0;
                Capture = true; Invalidate(); return;
            }
            if (tool == 4)
            {
                Wt.wt_fill_active(ctx);
                Reload();
                if (AfterStroke != null) AfterStroke();
                return;
            }
            if (tool == 2)
            {
                int ix = (int)px, iy = (int)py;
                int o = (iy * texW + ix) * 4;
                if (o >= 0 && o + 3 < buf.Length)
                {
                    Color c = Th.Rgb(buf[o + 2], buf[o + 1], buf[o]);
                    if (OnPicked != null) OnPicked(c);
                }
                return;
            }
            dragging = true;
            lastU = px / texW; lastV = py / texH;
            Wt.wt_stroke_begin(ctx);
            Wt.wt_stroke_uv(ctx, lastU, lastV, lastU, lastV);
            Reload();
            Update();
            Capture = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (panning)
            {
                pan = new PointF(panStartVal.X + (e.X - panStartMouse.X), panStartVal.Y + (e.Y - panStartMouse.Y));
                Invalidate(); return;
            }
            if (selecting)
            {
                RectangleF r = ImageRect();
                if (r.Width <= 0) return;
                selCurU = Math.Max(0f, Math.Min(1f, (e.X - r.X) / r.Width));
                selCurV = Math.Max(0f, Math.Min(1f, (e.Y - r.Y) / r.Height));
                Invalidate(); return;
            }
            if (dragging && bmp != null && ctx != IntPtr.Zero)
            {
                RectangleF r = ImageRect();
                if (r.Width <= 0) return;
                float u = (e.X - r.X) / r.Width;
                float v = (e.Y - r.Y) / r.Height;
                u = Math.Max(0.0001f, Math.Min(0.9999f, u));
                v = Math.Max(0.0001f, Math.Min(0.9999f, v));
                Wt.wt_stroke_uv(ctx, lastU, lastV, u, v);
                lastU = u; lastV = v;
                Reload();
                Update(); // 立刻重绘，别等消息队列空了才刷（快速拖动时看起来像“画完才显示”）
            }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (panning) { panning = false; Capture = false; }
            if (selecting)
            {
                selecting = false; Capture = false;
                sU1 = selCurU; sV1 = selCurV;
                if (ctx != IntPtr.Zero && slot >= 0 && Math.Abs(sU1 - sU0) > 0.002f && Math.Abs(sV1 - sV0) > 0.002f)
                {
                    Wt.wt_slot_select(ctx, slot);
                    Wt.wt_sel_set_rect(ctx, sU0, sV0, sU1, sV1);
                    hasSel = true;
                }
                Invalidate();
                if (AfterSel != null) AfterSel();
            }
            if (dragging)
            {
                dragging = false; Capture = false;
                if (ctx != IntPtr.Zero) Wt.wt_stroke_end(ctx);
                Reload();
                if (AfterStroke != null) AfterStroke();
            }
            base.OnMouseUp(e);
        }
    }

    class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? Color.White : (e.Item.Enabled ? Th.Rgb(0xcb, 0xd5, 0xe1) : Th.Faint);
            base.OnRenderItemText(e);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle r = new Rectangle(Point.Empty, e.Item.Size);
            using (SolidBrush b = new SolidBrush(e.Item.Selected ? Th.Rgb(0x1f, 0x27, 0x32) : Th.Rgb(0x12, 0x17, 0x1f))) e.Graphics.FillRectangle(b, r);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen p = new Pen(Th.Rgb(0x24, 0x2c, 0x37))) e.Graphics.DrawLine(p, 6, e.Item.Height / 2, e.Item.Width - 6, e.Item.Height / 2);
        }
    }
    class DarkColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Th.Rgb(0x1f, 0x27, 0x32); } }
        public override Color ToolStripDropDownBackground { get { return Th.Rgb(0x12, 0x17, 0x1f); } }
        public override Color ImageMarginGradientBegin { get { return Th.Rgb(0x12, 0x17, 0x1f); } }
        public override Color ImageMarginGradientMiddle { get { return Th.Rgb(0x12, 0x17, 0x1f); } }
        public override Color ImageMarginGradientEnd { get { return Th.Rgb(0x12, 0x17, 0x1f); } }
        public override Color MenuBorder { get { return Th.Rgb(0x2c, 0x35, 0x42); } }
        public override Color MenuItemBorder { get { return Th.Rgb(0x2c, 0x35, 0x42); } }
    }

    partial class MainForm : Form, IMessageFilter
    {
        IntPtr ctx = IntPtr.Zero;
        IntPtr vpHwnd = IntPtr.Zero;
        string exeDir, dataDir, settingsPath;
        string modelName = "", templateName = "", templatePath = "", modelPath = "";
        int curTool = 0; // UI：0画笔 1喷枪 2橡皮 3直线 4吸管 5填充 6贴花
        static readonly int[] UiToKernel = { 0, 0, 1, 3, 2, 4, 5, 6, 7, 8, 9 };
        static readonly string[] ToolNames = { "画笔", "喷枪", "橡皮", "直线", "吸管", "填充", "贴花", "刻蚀", "模糊", "区块", "选择" };
        Color color = Th.Rgb(0xff, 0x6a, 0x14);
        int brushSize = 40, brushHard = 70, brushOp = 100;
        int ddsFormat = 0, bgMode = 0, decalRot = 0;
        string decalName = "", decalPath = "";
        bool fullscreen = false, startupDone = false;
        FormWindowState prevState = FormWindowState.Normal;
        Rectangle prevBounds = Rectangle.Empty;
        bool loading = false;
        string layerSig = "";
        string savedFolder = "";
        string drawer = "";
        bool view2D = false;
        bool secModelOpen = true, secBrushOpen = true;
        Timer poll;
        string autoOpen, autoShot, autoLog, autoSelfTest;
        bool syncingHex = false;

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string subApp, string subIdList);

        // 控件
        Panel topBar; BrandCtl brand; Card tabsBox; Btn tabSticker, tabBoard, tabThree, btnVehiclesTop, btnHelpTop; Badge badge; ContextMenuStrip menuHelp;
        StickerStudio sticker; bool stickerMode = false;
        Card railCard; Txt railCapDraw, railCapSel, railCapDecal; Btn[] toolBtns = new Btn[11]; Btn btnUndoRail, btnRedoRail;
        ListBox listPlace; Txt lblPlaceHead, lblPlaceHint; Btn btnPlaceApply, btnPlaceDel, btnPlaceClear, btnPlaceFlip;
        SliderRow rowPlaceW, rowPlaceRot, rowPlaceOp; int lastPlaceCount = -1; int selPlace = -1;
        TextBox txtEtchText; SliderRow rowEtchSize; Btn btnEtchText, btnEtchImg; Txt lblEtchHint; int etchSize = 200, etchRot = 0;
        bool loadingPlace = false;
        Card leftCard; SectionHead secModel, secBrush;
        Btn btnPickModel, btnBase, btnWhite, btnClear3D; Btn colorBtn; TextBox hexBox; SwatchRow swatches;
        Btn[] presetBtns = new Btn[3], sizeBtns = new Btn[4]; Txt lblPreset, lblQSize;
        SliderRow rowSize, rowAlpha, rowHard; Btn btnUndo3D, btnRedo3D;
        Btn btnDecalPick; Txt lblDecalName, lblDecalHint; SliderRow rowDecalRot;
        Card canvasCard; Txt txtCanvasStatus, txtFootL, txtFootR; Panel vpHost; Board2D board; Btn btnViewModel; ContextMenuStrip menuView;
        Card hudCard; Btn[] hudBtns; Txt hudHint;
        Card emptyCard; Txt emptyIcon, emptyTitle, emptyDesc; Btn emptyPick;
        Card studioCard; Btn[] studioTabs = new Btn[4]; Txt lblLayerHead, lblLayerCount; LayerList layerList;
        HttpListener agentServer; System.Threading.Thread agentThread; bool agentOn = false; int agentPort = 17890; Btn btnAgent;
        readonly object agentLock = new object();
        Btn btnLAdd, btnLDup, btnLDel, btnLFlipH, btnLFlipV; SliderRow rowLayerOp; Btn btnFillLayer;
        Card drawerCard; Btn btnDrawerClose; Txt txtDrawerTitle;
        // 旧化
        Txt dWxTitle, dWxBadge, dWxHint; Picker cbWeather; SliderRow rowWeatherStr; Btn btnApplyWeather;
        // 贴花
        Btn btnDecalPick2; Txt lblDecalName2, lblDecalHint2; SliderRow rowDecalRot2;
        // 导出
        Btn chFolder, chDds, chPng; TextBox txtFolder; Picker cbDds; Btn btnUserSkins; Txt lblFolder, lblDdsFmt, lblBlkName, lblInnerName;
        // 设置
        Txt lblSetInfo; Btn btnCycleBg2, btnShortcuts2, btnAbout2;
        // v3 全面移植
        Btn btnSaveTop, btnThemeTop;
        Picker cbSlot, cbBlend, cbBoardSlot; Txt lblSlot, lblBlend; bool syncingSlot = false, syncingBlend = false;
        Btn btnModelDir, btnVehiclesL, btnDemo, btnTexOverview, btnPresetDecal, btnWhiteDetail, btnSharedView;
        Txt lblSharedStats;
        bool sharedView = false;
        Txt lblTip;
        bool whiteDetail = true, syncingPbr = false;
        SectionHead secMat; bool secMatOpen = true; SliderRow rowRough, rowMetal; Btn btnMatReset;
        int pbrRough = 55, pbrMetal = 25; bool pbrCustom = false;
        Btn btnLUp, btnLDown, btnLMerge, btnLAlpha, btnLSolo, btnLClear;
        Btn btnViewShot, btnExportZip, btnExportBlkOnly, btnSaveProj, btnLoadProj;
        bool autoRotate = false; Timer rotTimer;
        // v4 继续移植
        Picker cbTip; SliderRow rowSpacing; Btn btnContinuous; int tipIndex = 0, spacingPct = 11; bool continuousPaint = true;
        Btn btnDecalFlipH, btnDecalFlipV, btnDecalTint, btnDecalTintColor; bool decalFlipH = false, decalFlipV = false, decalTintOn = false; Color decalTintColor = Th.Rgb(0xff, 0x7a, 0x1a);
        Btn btnSelRail; bool selMode = false;
        Btn btnMaskFromSel, btnMaskToggle, btnMaskInvert, btnMaskDel;
        bool dualView = false;
        Btn btnAutoSave, btnRestoreAuto; bool autoSaveOn = true; string autoSavePath; Timer autoTimer; int autoSaveStamp = -1;
        static readonly string[] BlendNames = { "正常", "正片叠底", "滤色", "叠加", "柔光", "强光", "变亮", "变暗", "差值", "颜色减淡", "颜色加深", "相加" };
        // 布局缓存
        int cStripH, cFootH;
        // v5 继续补齐 3D
        Btn[] symBtns = new Btn[3]; int symMask = 0;
        Btn btnSharedPaint; bool sharedPaintOn = true;
        Btn[] matPresetBtns = new Btn[5];
        static readonly string[] MatPresetNames = { "哑光漆", "半光漆", "金属", "橡胶", "旧金属" };
        static readonly int[][] MatPresetVals = { new[] { 82, 5 }, new[] { 55, 25 }, new[] { 28, 95 }, new[] { 92, 0 }, new[] { 62, 80 } };
        Btn[] etchModeBtns = new Btn[3]; int etchMode = 0;
        static readonly float[][] EtchLightDirs = { new[] { -0.6f, -0.6f }, new[] { 0.6f, -0.6f }, new[] { -0.6f, 0.6f }, new[] { 0.6f, 0.6f } };
        Btn[] etchDirBtns = new Btn[4]; int etchDir = 0;
        Btn btnEtchSign, btnEtchColor; bool etchConvex = false, etchColorOn = false;
        bool focusCanvas = false, lockRightMenu = true; bool gridShow = true;
        bool[] exportSlotOn = new bool[128]; int exportSlotCount = 0;
        Btn btnSlotPick, btnSlotAll, btnSlotMain; Txt lblSlotExport;
        Btn btnPlaceDup, btnPlaceHide, btnPlaceTint, btnPlaceResetTint, btnPlaceLib;
        Btn btnPickTplFolder, btnPickTplZip, btnPickTplBlk;
        Btn btnLight2, btnAutoDiscard, btnRightLock;
        int savedLightMode = 0;
        Btn btnFocusView;
        Btn btnRegionFill, btnRegionCancel;
        Card regionBar; Txt regionBarCount, regionBarHint; Btn regionBarFill, regionBarCancel;
        Card modeBar; Btn mbSharedPaint, mbSharedView, mbWire, mbBg; Txt mbStat, mbHint;
        Picker cbDecalScope3; Txt lblScope3; bool syncingScope = false;
        string lastRegionSig = "";
        int lastRegionCount = -1;
        // v6 原版逐项补齐
        SliderRow rowJitter, rowAngle, rowSmooth; int jitterPct = 0, angleDeg = 0, smoothPct = 0; bool markerPreset = false;
        Picker cbEtchFont; int etchFont = 0; SliderRow rowEtchAngle; int etchAngle = 0; SliderRow rowEtchDepth; float etchDepthVal = 1.2f;
        static readonly string[] EtchFontNames = { "黑体", "宋体", "等宽", "模板体" };
        static readonly string[] EtchFontFamilies = { "Microsoft YaHei", "SimSun", "Consolas", "Bahnschrift" };
        Btn btnEtchColorPick; Color etchColorPick = Th.Rgb(0x9c, 0x9c, 0x9c);
        byte[] pendingEtchMask; int pendingMw = 0, pendingMh = 0; float pendingEtchW = 0, pendingEtchRot = 0, pendingEtchDepth = 1.2f; string pendingEtchLabel = "";
        int lastClickSeq = -1;
        Btn btnDecalScope, btnDecalTintOut, btnPlaceFlipV; bool decalScopeSingle = false; Color decalTintOutColor = Th.Rgb(0x1a, 0x1a, 0x1a);
        Btn btnWxRegion; bool wxRegionOnly = false;
        TextBox txtBlkName, txtInnerName; Picker cbExpMip, cbExpSize, cbExpBleed; Btn btnExpSeam, btnExpNormal; SliderRow rowExpNormalStr;
        int expMip = 0, expSize = 2048, expBleed = 4, expNormal = 0; bool expSeam = true;
        Btn btnPickAuto, btnRing, btnGridSet, btnPenPressure, btnPenAlpha, btnPenEraser, btnPenReject; Picker cbPenCurve;
        SliderRow rowPenMin, rowAutoRot; int autoRotSpeed = 30;
        bool pickAutoBack = true, showBrushRing = true, penPressureOn = true, penAlphaOn = true, penEraser = true, penRejectTouch = true; int penCurve = 1, penMinPct = 15;
        ListBox listHistory; bool loadingHistory = false;
        Dictionary<string, string> layerNames = new Dictionary<string, string>();

        public MainForm()
        {
            exeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            dataDir = Path.Combine(exeDir, "data");
            settingsPath = Path.Combine(exeDir, "settings.ini");
            Text = "涂装工坊 桌面版";
            BackColor = Th.Bg;
            ForeColor = Th.Text;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1360, 820);
            MinimumSize = new Size(960, 600);
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = Th.FBase;
            AllowDrop = true;
            try { string ico = Path.Combine(exeDir, "app.ico"); if (File.Exists(ico)) Icon = new Icon(ico); } catch { }
            FormBorderStyle = FormBorderStyle.None;

            BuildUi();
            LoadSettingsCore();
            if (savedFolder != "") txtFolder.Text = savedFolder;

            Load += (s, e) =>
            {
                try { using (Graphics g = CreateGraphics()) Th.Ui = g.DpiX / 96f; } catch { Th.Ui = 1f; }
                if (Th.Ui < 0.5f || Th.Ui > 4f) Th.Ui = 1f;
                MinimumSize = new Size(Th.S(960), Th.S(600));
                if (prevBounds.Width >= 400 && prevBounds.Height >= 300) { StartPosition = FormStartPosition.Manual; Bounds = ClampToScreen(prevBounds); }
                ApplyFonts();
                LayoutUi();
            };
            Resize += (s, e) => LayoutUi();
            Shown += OnShownForm;
            try
            {
                string wtLocal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WTcoating");
                Directory.CreateDirectory(wtLocal);
                autoSavePath = Path.Combine(wtLocal, "autosave.wtproj");
            }
            catch { autoSavePath = Path.Combine(Path.GetTempPath(), "wt_autosave.wtproj"); }
            autoTimer = new Timer { Interval = 30000 };
            autoTimer.Tick += (s, e) => AutoSaveTick();
            autoTimer.Start();
            FormClosing += (s, e) =>
            {
                try { StopAgent(); } catch { }
                if (autoSaveOn) { try { if (ctx != IntPtr.Zero && HasModel() && !string.IsNullOrEmpty(modelPath) && File.Exists(modelPath)) SaveProjectTo(autoSavePath, true); } catch { } }
                SaveSettings();
                Application.RemoveMessageFilter(this);
                if (ctx != IntPtr.Zero) { Wt.wt_destroy(ctx); ctx = IntPtr.Zero; }
            };
            DragEnter += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += (s, e) =>
            {
                string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs == null) return;
                foreach (string f in fs) { if (f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase)) { LoadModel(f); break; } }
            };

            autoOpen = Environment.GetEnvironmentVariable("WT_AUTO_OPEN");
            autoShot = Environment.GetEnvironmentVariable("WT_AUTO_SHOT");
            autoLog = Environment.GetEnvironmentVariable("WT_AUTO_LOG");
            autoSelfTest = Environment.GetEnvironmentVariable("WT_SELFTEST");
        }

        void ApplyFonts()
        {
            hexBox.Font = new Font("Consolas", 8.25f);
            txtFolder.Font = Th.FSmall;
        }

        T Add<T>(Control parent, T c) where T : Control
        {
            if (!(c is Txt)) c.BackColor = parent.BackColor;
            parent.Controls.Add(c);
            return c;
        }
        Btn MakeBtn(Control parent, string text, BtnKind kind, Action click)
        {
            Btn b = Add(parent, new Btn(text, kind));
            if (click != null) b.Click += (s, e) => click();
            return b;
        }
        Txt MakeTxt(Control parent, string text, Font f, Color fg, TextFormatFlags fmt)
        {
            Txt t = Add(parent, new Txt(text));
            t.Font = f; t.Fg = fg; t.Fmt = fmt;
            return t;
        }
        SliderRow MakeSlider(Control parent, string label, string unit, double min, double max, double val)
        {
            SliderRow s = Add(parent, new SliderRow());
            s.Label = label; s.Unit = unit; s.Min = min; s.Max = max; s.Value = val;
            return s;
        }

        void BuildUi()
        {
            // ---------- 顶栏 ----------
            topBar = new Panel { BackColor = Th.TopBg };
            Controls.Add(topBar);
            topBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(Th.Line, 1f)) e.Graphics.DrawLine(p, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            };
            topBar.MouseDown += TopDrag;
            brand = Add(topBar, new BrandCtl());
            brand.MouseDown += TopDrag;

            tabsBox = Add(topBar, new Card { Radius = 10, Fill = Th.TopBg, Border = Th.Line });
            tabSticker = MakeBtn(tabsBox, "贴画", BtnKind.Tab, EnterStickerMode);
            tabBoard = MakeBtn(tabsBox, "贴图", BtnKind.Tab, () => SwitchView(true));
            tabThree = MakeBtn(tabsBox, "3D 预览", BtnKind.Tab, () => SwitchView(false));
            tabThree.On = true;

            btnVehiclesTop = MakeBtn(topBar, "载具库", BtnKind.Vehicle, OpenVehicleLibDialog);
            btnVehiclesTop.Icon = "▤";
            btnSaveTop = MakeBtn(topBar, "保存", BtnKind.Save, () => SaveProjectDialog());
            btnSaveTop.Icon = "▣";
            btnHelpTop = MakeBtn(topBar, "帮助 ▾", BtnKind.Ghost, null);
            btnHelpTop.Click += (s, e) => menuHelp.Show(btnHelpTop, new Point(0, btnHelpTop.Height + 4));
            btnThemeTop = MakeBtn(topBar, "☀ 浅色", BtnKind.Ghost, ToggleTheme);

            menuHelp = new ContextMenuStrip { BackColor = Th.Rgb(0x12, 0x17, 0x1f), ForeColor = Th.Rgb(0xcb, 0xd5, 0xe1), Renderer = new DarkMenuRenderer(), Font = Th.FBold, ShowImageMargin = false };
            menuHelp.Items.Add("快捷键与鼠标操作…", null, (s, e) => ShowShortcuts());
            menuHelp.Items.Add("使用说明 / 用前须知…", null, (s, e) => ShowHelpDoc());
            menuHelp.Items.Add("关于 涂装工坊 桌面版…", null, (s, e) => ShowAbout());
            badge = Add(topBar, new Badge());
            badge.Text = "非官方 · 本地处理 · 不自动读盘";

            // ---------- 左：工具栏 ----------
            railCard = Add(this, new Card { Radius = 10, Fill = Th.Panel, Border = Th.Line });
            railCapDraw = MakeTxt(railCard, "绘制", Th.FTiny, Th.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            string[] icons = { "✎", "✺", "▭", "╱", "◉", "▣" };
            string[] keys = { "B", "A", "E", "L", "I", "K" };
            for (int i = 0; i < 6; ++i)
            {
                int ti = i;
                toolBtns[i] = MakeBtn(railCard, ToolNames[i], BtnKind.Rail, () => SelectTool(ti));
                toolBtns[i].Icon = icons[i]; toolBtns[i].Key = keys[i];
            }
            toolBtns[8] = MakeBtn(railCard, "模糊", BtnKind.Rail, () => SelectTool(8));
            toolBtns[8].Icon = "◌"; toolBtns[8].Key = "R";
            railCapSel = MakeTxt(railCard, "选区", Th.FTiny, Th.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            toolBtns[9] = MakeBtn(railCard, "区块", BtnKind.Rail, () => SelectTool(9));
            toolBtns[9].Icon = "⬡"; toolBtns[9].Key = "M";
            toolBtns[10] = MakeBtn(railCard, "选择", BtnKind.Rail, () => SelectTool(10));
            toolBtns[10].Icon = "⊹"; toolBtns[10].Key = "S";
            btnSelRail = MakeBtn(railCard, "选区", BtnKind.Rail, ToggleSelMode);
            btnSelRail.Icon = "▢"; btnSelRail.Key = "S";
            btnSelRail.Visible = false;
            railCapDecal = MakeTxt(railCard, "贴花", Th.FTiny, Th.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            toolBtns[6] = MakeBtn(railCard, "贴花", BtnKind.Rail, () => SelectTool(6));
            toolBtns[6].Icon = "★"; toolBtns[6].Key = "T";
            toolBtns[7] = MakeBtn(railCard, "刻蚀", BtnKind.Rail, () => SelectTool(7));
            toolBtns[7].Icon = "⚒"; toolBtns[7].Key = "G";
            btnUndoRail = MakeBtn(railCard, "撤销", BtnKind.Rail, DoUndo); btnUndoRail.Icon = "↶";
            btnRedoRail = MakeBtn(railCard, "重做", BtnKind.Rail, DoRedo); btnRedoRail.Icon = "↷";

            // ---------- 左：工具面板 ----------
            leftCard = Add(this, new Card { Radius = 10, Fill = Th.Panel, Border = Th.Line, AutoScroll = true });
            try { leftCard.HandleCreated += (s, e) => { try { SetWindowTheme(leftCard.Handle, "DarkMode_Explorer", null); } catch { } }; } catch { }
            secModel = Add(leftCard, new SectionHead("模型"));
            secModel.Mini = "未加载模型";
            secModel.Toggle += (s, e) => { secModelOpen = !secModelOpen; secModel.Expanded = secModelOpen; secModel.Invalidate(); LayoutUi(); };
            btnPickModel = MakeBtn(leftCard, "选择模型文件", BtnKind.Primary, OpenModelDialog);
            btnBase = MakeBtn(leftCard, "底模 · 原贴图", BtnKind.Mini, () => SetWhite(false));
            btnWhite = MakeBtn(leftCard, "白模 · 纯白", BtnKind.Mini, () => SetWhite(true));
            btnClear3D = MakeBtn(leftCard, "清空 3D 涂装", BtnKind.Small, ClearPaint);
            btnModelDir = MakeBtn(leftCard, "选择模型文件夹（GLB/glTF+贴图）", BtnKind.Small, OpenModelFolderDialog);
            btnVehiclesL = MakeBtn(leftCard, "载具列表", BtnKind.Small, OpenVehicleLibDialog);
            btnDemo = MakeBtn(leftCard, "练习机", BtnKind.Small, LoadDemoModel);
            btnWhiteDetail = MakeBtn(leftCard, "白模细节：开", BtnKind.Small, ToggleWhiteDetail);
            btnTexOverview = MakeBtn(leftCard, "模型贴图总览", BtnKind.Small, OpenTexOverview);
            btnSharedView = MakeBtn(leftCard, "显示共用区（3D红面+2D叠加）：关", BtnKind.Small, ToggleSharedView);
            btnSharedPaint = MakeBtn(leftCard, "共用区可画：开", BtnKind.Small, ToggleSharedPaint);
            btnSharedPaint.On = true;
            lblSharedStats = MakeTxt(leftCard, "", Th.FTiny, Th.Faint, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            btnPickTplFolder = MakeBtn(leftCard, "导入模板文件夹…", BtnKind.Small, ImportTemplateFolderDialog);
            btnPickTplZip = MakeBtn(leftCard, "导入模板 ZIP…", BtnKind.Small, ImportTemplateZipDialog);
            btnPickTplBlk = MakeBtn(leftCard, "只读 .blk 模板…", BtnKind.Small, PickBlkOnlyDialog);
            lblSlot = MakeTxt(leftCard, "槽位", Th.FTiny, Th.Rgb(0x7f, 0x8a, 0x99), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            cbSlot = Add(leftCard, new Picker());
            cbSlot.SelectedIndexChanged += (s, e) => { if (!syncingSlot && ctx != IntPtr.Zero && cbSlot.SelectedIndex >= 0) SelectSlot(cbSlot.SelectedIndex); };

            secBrush = Add(leftCard, new SectionHead("画笔"));
            secBrush.Mini = "画笔";
            secBrush.Toggle += (s, e) => { secBrushOpen = !secBrushOpen; secBrush.Expanded = secBrushOpen; secBrush.Invalidate(); LayoutUi(); };

            colorBtn = MakeBtn(leftCard, "", BtnKind.Mini, PickColor);
            colorBtn.Paint += (s, e) =>
            {
                Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(colorBtn.Parent.BackColor);
                Rectangle r = new Rectangle(0, 0, colorBtn.Width - 1, colorBtn.Height - 1);
                Th.DrawRound(g, r, Th.S(6), color, Th.Line2);
            };
            hexBox = Add(leftCard, new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Th.Rgb(0x0c, 0x10, 0x15), ForeColor = Th.Rgb(0xc8, 0xd2, 0xdf), Text = "#ff6a14", MaxLength = 7 });
            hexBox.TextChanged += (s, e) =>
            {
                if (syncingHex) return;
                Color c;
                if (TryHex(hexBox.Text, out c)) { SetColor(c, false); }
            };
            hexBox.Leave += (s, e) => { syncingHex = true; hexBox.Text = "#" + color.R.ToString("x2") + color.G.ToString("x2") + color.B.ToString("x2"); syncingHex = false; };
            swatches = Add(leftCard, new SwatchRow());
            swatches.Current = color;
            swatches.Pick += (c) => SetColor(c, true);

            lblPreset = MakeTxt(leftCard, "预设", Th.FTiny, Th.Rgb(0x7f, 0x8a, 0x99), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            string[] pnames = { "柔边", "硬边", "马克" };
            for (int i = 0; i < 3; ++i) { int pi = i; presetBtns[i] = MakeBtn(leftCard, pnames[i], BtnKind.Mini, () => ApplyPreset(pi)); }
            lblQSize = MakeTxt(leftCard, "笔径", Th.FTiny, Th.Rgb(0x7f, 0x8a, 0x99), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            int[] qs = { 8, 24, 64, 140 };
            for (int i = 0; i < 4; ++i) { int q = qs[i]; sizeBtns[i] = MakeBtn(leftCard, q + "px", BtnKind.Mini, () => { rowSize.SetValue(q, true); }); }

            rowSize = MakeSlider(leftCard, "笔刷", "px", 2, 600, brushSize);
            rowAlpha = MakeSlider(leftCard, "不透明度", "%", 5, 100, brushOp);
            rowHard = MakeSlider(leftCard, "硬度", "%", 0, 100, brushHard);
            rowSize.Changed += (s, e) => PushBrush();
            rowAlpha.Changed += (s, e) => PushBrush();
            rowHard.Changed += (s, e) => PushBrush();
            lblTip = MakeTxt(leftCard, "笔尖", Th.FTiny, Th.LabelDim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            cbTip = Add(leftCard, new Picker());
            cbTip.Items = new string[] { "圆头", "方头", "噪点", "条纹", "贴花" };
            cbTip.SelectedIndex = 0;
            cbTip.SelectedIndexChanged += (s, e) => { tipIndex = cbTip.SelectedIndex; PushDynamics(); if (tipIndex == 4 && Wt.wt_decal_has(ctx) == 0) Info("贴花笔尖要用当前贴花图：先在「贴花」工具里选一张贴花图片（或从贴花库选），再用这个笔尖。"); };
            rowSpacing = MakeSlider(leftCard, "间距", "%", 2, 100, 11);
            rowSpacing.Changed += (s, e) => { spacingPct = (int)Math.Round(rowSpacing.Value); PushDynamics(); };
            rowJitter = MakeSlider(leftCard, "抖动", "%", 0, 60, 0);
            rowJitter.Changed += (s, e) => { jitterPct = (int)Math.Round(rowJitter.Value); PushDynamics(); };
            rowAngle = MakeSlider(leftCard, "角度", "°", 0, 180, 0);
            rowAngle.Changed += (s, e) => { angleDeg = (int)Math.Round(rowAngle.Value); PushDynamics(); };
            rowSmooth = MakeSlider(leftCard, "平滑", "%", 0, 80, 0);
            rowSmooth.Changed += (s, e) => { smoothPct = (int)Math.Round(rowSmooth.Value); PushDynamics(); };
            btnContinuous = MakeBtn(leftCard, "屏幕平面笔刷：连续", BtnKind.Small, ToggleContinuous);
            btnContinuous.On = true;
            string[] symNames = { "对称·3D左右", "对称·UV X", "对称·UV Y" };
            for (int i = 0; i < 3; ++i) { int bi = i; symBtns[i] = MakeBtn(leftCard, symNames[i], BtnKind.Small, () => ToggleSymBit(bi)); }
            btnRegionFill = MakeBtn(leftCard, "填充选区（Enter）", BtnKind.Small, FillRegionSelection);
            btnRegionCancel = MakeBtn(leftCard, "取消区块选区（Esc）", BtnKind.Small, CancelRegionSelection);
            txtEtchText = Add(leftCard, new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Th.Rgb(0x0d, 0x10, 0x15), ForeColor = Th.Text, MaxLength = 16, Text = "101" });
            cbEtchFont = Add(leftCard, new Picker());
            cbEtchFont.Items = EtchFontNames;
            cbEtchFont.SelectedIndex = 0;
            cbEtchFont.SelectedIndexChanged += (s, e) => { etchFont = Math.Max(0, Math.Min(3, cbEtchFont.SelectedIndex)); };
            rowEtchSize = MakeSlider(leftCard, "刻字宽度", "px", 32, 480, etchSize);
            rowEtchSize.Changed += (s, e) => { etchSize = (int)Math.Round(rowEtchSize.Value); };
            rowEtchAngle = MakeSlider(leftCard, "刻字角度", "°", -180, 180, 0);
            rowEtchAngle.Changed += (s, e) => { etchAngle = (int)Math.Round(rowEtchAngle.Value); };
            rowEtchDepth = MakeSlider(leftCard, "刻蚀深度", "‰", 40, 300, 120);
            rowEtchDepth.Changed += (s, e) => { etchDepthVal = (float)(rowEtchDepth.Value / 100.0); PushDynamics(); };
            btnEtchText = MakeBtn(leftCard, "落字：点模型选择位置", BtnKind.Small, DoEtchText);
            btnEtchImg = MakeBtn(leftCard, "选择刻图图片，再点模型落图…", BtnKind.Small, DoEtchImage);
            string[] emNames = { "刻线（笔刷）", "刻字", "刻图" };
            for (int i = 0; i < 3; ++i) { int bi = i; etchModeBtns[i] = MakeBtn(leftCard, emNames[i], BtnKind.Small, () => SetEtchMode(bi)); }
            string[] edNames = { "↖", "↗", "↙", "↘" };
            for (int i = 0; i < 4; ++i) { int bi = i; etchDirBtns[i] = MakeBtn(leftCard, edNames[i], BtnKind.Small, () => SetEtchDir(bi)); }
            btnEtchSign = MakeBtn(leftCard, "刻入", BtnKind.Small, ToggleEtchSign);
            btnEtchColor = MakeBtn(leftCard, "着色：关", BtnKind.Small, ToggleEtchColor);
            btnEtchColorPick = MakeBtn(leftCard, "刻蚀颜色…", BtnKind.Small, PickEtchColor);
            btnEtchColorPick.Paint += (s, e) =>
            {
                using (SolidBrush b = new SolidBrush(etchColorPick)) e.Graphics.FillRectangle(b, 4, 4, Th.S(12), e.ClipRectangle.Height - 8);
            };
            lblEtchHint = MakeTxt(leftCard, "刻蚀 G：刻线按住拖；刻字/刻图点下面的按钮后，在模型上点一下决定落点（可 Ctrl+Z 撤销）。", Th.FTiny, Th.Faint, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            btnDecalFlipH = MakeBtn(leftCard, "水平翻转", BtnKind.Small, () => ToggleDecalFlip(true));
            btnDecalFlipV = MakeBtn(leftCard, "垂直翻转", BtnKind.Small, () => ToggleDecalFlip(false));
            btnDecalTint = MakeBtn(leftCard, "染色：关", BtnKind.Small, ToggleDecalTint);
            btnDecalTintColor = MakeBtn(leftCard, "内色…", BtnKind.Small, PickDecalTintColor);
            btnDecalTintOut = MakeBtn(leftCard, "外色…", BtnKind.Small, PickDecalTintOutColor);
            btnDecalTintColor.Paint += (s, e) => { using (SolidBrush b = new SolidBrush(decalTintColor)) e.Graphics.FillRectangle(b, 2, 2, Th.S(6), e.ClipRectangle.Height - 4); };
            btnDecalTintOut.Paint += (s, e) => { using (SolidBrush b = new SolidBrush(decalTintOutColor)) e.Graphics.FillRectangle(b, 2, 2, Th.S(6), e.ClipRectangle.Height - 4); };
            btnDecalScope = MakeBtn(leftCard, "落点方式：共享 UV", BtnKind.Small, ToggleDecalScope);
            btnPresetDecal = MakeBtn(leftCard, "预设贴画 / 贴花库…", BtnKind.Small, OpenPresetDecalDialog);
            btnUndo3D = MakeBtn(leftCard, "撤销 3D", BtnKind.Small, DoUndo);
            btnRedo3D = MakeBtn(leftCard, "重做 3D", BtnKind.Small, DoRedo);

            // 材质 PBR
            secMat = Add(leftCard, new SectionHead("材质"));
            secMat.Mini = "原模型 PBR";
            secMat.Toggle += (s, e) => { secMatOpen = !secMatOpen; secMat.Expanded = secMatOpen; secMat.Invalidate(); LayoutUi(); };
            rowRough = MakeSlider(leftCard, "粗糙度", "%", 0, 100, pbrRough);
            rowMetal = MakeSlider(leftCard, "金属度", "%", 0, 100, pbrMetal);
            rowRough.Changed += (s, e) => { if (!syncingPbr) ApplyPbr(); };
            rowMetal.Changed += (s, e) => { if (!syncingPbr) ApplyPbr(); };
            for (int i = 0; i < 5; ++i) { int pi = i; matPresetBtns[i] = MakeBtn(leftCard, MatPresetNames[i], BtnKind.Mini, () => ApplyMatPreset(pi)); }
            btnMatReset = MakeBtn(leftCard, "恢复原材质", BtnKind.Small, ResetPbr);

            btnDecalPick = MakeBtn(leftCard, "选择贴花图片…", BtnKind.Small, () => { PickDecalFile(); });
            lblDecalName = MakeTxt(leftCard, "未选择贴花", Th.FTiny, Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            rowDecalRot = MakeSlider(leftCard, "旋转", "°", -180, 180, decalRot);
            rowDecalRot.Changed += (s, e) => { decalRot = (int)rowDecalRot.Value; if (ctx != IntPtr.Zero) Wt.wt_decal_set_rot(ctx, decalRot); SyncDecalLabels(); };
            lblDecalHint = MakeTxt(leftCard, "选好图片后，在模型上点击即落图；大小 = 笔刷，可 Ctrl+Z 撤销。", Th.FTiny, Th.Faint, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);

            // ---------- 画布 ----------
            canvasCard = Add(this, new Card { Radius = 10, Fill = Th.CanvasBg, Border = Th.Line });
            canvasCard.PaintExtra = (g) =>
            {
                using (Pen p = new Pen(Th.Rgb(0x20, 0x26, 0x2f), 1f))
                {
                    g.DrawLine(p, 1, cStripH - 1, canvasCard.Width - 2, cStripH - 1);
                    g.DrawLine(p, 1, canvasCard.Height - cFootH, canvasCard.Width - 2, canvasCard.Height - cFootH);
                }
                // 状态条上的橙色小圆点
                using (SolidBrush b = new SolidBrush(Th.Accent)) g.FillEllipse(b, Th.S(14), (cStripH - Th.S(6)) / 2, Th.S(6), Th.S(6));
            };
            txtCanvasStatus = MakeTxt(canvasCard, "3D 模块已就绪 · 把载具模型拖进来", Th.FSmallBold, Th.Body, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            vpHost = new Panel { BackColor = Th.StageBg };
            canvasCard.Controls.Add(vpHost);
            vpHost.AllowDrop = true;
            vpHost.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            vpHost.DragDrop += (s, e) =>
            {
                string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs == null) return;
                foreach (string f in fs) { if (f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase)) { LoadModel(f); break; } }
            };
            vpHost.Resize += (s, e) => { if (ctx != IntPtr.Zero && vpHost.Width > 0 && vpHost.Height > 0) Wt.wt_resize(ctx, vpHost.Width, vpHost.Height); };
            board = new Board2D { Visible = false };
            canvasCard.Controls.Add(board);
            board.OnPicked = (c) => SetColor(c, true);
            board.AfterStroke = () => { RefreshLayers(true); SyncLayerProps(); };
            // 2D 贴图模式：贴图（槽位）选择器
            cbBoardSlot = Add(canvasCard, new Picker());
            cbBoardSlot.Visible = false;
            cbBoardSlot.SelectedIndexChanged += (s, e) => { if (!syncingSlot && ctx != IntPtr.Zero && cbBoardSlot.SelectedIndex >= 0) SelectSlot(cbBoardSlot.SelectedIndex); };

            txtFootL = MakeTxt(canvasCard, "拖入 GLB / glTF 后显示模型信息", Th.FTiny, Th.Rgb(0x66, 0x71, 0x7f), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            txtFootR = MakeTxt(canvasCard, "原生内核 2.0 · 本地处理", Th.FMono, Th.Rgb(0x59, 0x65, 0x74), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

            btnViewModel = MakeBtn(canvasCard, "视图 ⋯", BtnKind.ViewBtn, null);
            btnViewModel.Click += (s, e) => menuView.Show(btnViewModel, new Point(btnViewModel.Width - menuView.Width, btnViewModel.Height + 6));
            BuildViewMenu();

            hudCard = Add(canvasCard, new Card { Radius = 9, Fill = Th.Rgb(10, 13, 18), Border = Th.Rgb(0x2b, 0x33, 0x3e) });
            string[] huds = { "前", "后", "侧", "顶", "底", "透视", "聚焦 F", "座舱", "旋转", "重置", "全屏" };
            hudBtns = new Btn[huds.Length];
            for (int i = 0; i < huds.Length; ++i)
            {
                int hi = i;
                Btn b = MakeBtn(hudCard, huds[i], BtnKind.Hud, () => OnHud(hi));
                hudBtns[i] = b;
            }
            hudHint = MakeTxt(hudCard, "中键旋转 · 右键平移 · 滚轮缩放 · F 聚焦", Th.FTiny, Th.Rgb(0x7f, 0x8a, 0x99), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            // 区块工具浮动操作条（对齐原版 regionActionBar3：绿底条，色点 + 面数 + 提示 + 填充/取消）
            regionBar = Add(canvasCard, new Card { Radius = 8, Fill = Th.Rgb(0x0d, 0x1d, 0x17), Border = Th.Rgb(0x2f, 0x7a, 0x58), GradTop = Th.Rgb(0x12, 0x2a, 0x21), GradBottom = Th.Rgb(0x0a, 0x18, 0x13), Visible = false });
            regionBar.PaintExtra = (g) =>
            {
                int dx = Th.S(11), dy = (regionBar.Height - Th.S(9)) / 2, ds = Th.S(9);
                using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, dx, dy, ds, ds);
                using (Pen p = new Pen(Color.FromArgb(55, 255, 255, 255), 1f)) g.DrawEllipse(p, dx - Th.S(1), dy - Th.S(1), ds + Th.S(2), ds + Th.S(2));
            };
            regionBarCount = MakeTxt(regionBar, "0 面", Th.FSmallBold, Th.Rgb(0x8b, 0xff, 0xd6), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            regionBarHint = MakeTxt(regionBar, "按住左键在模型上拖划选面", Th.FTiny, Th.Rgb(0xa7, 0xb8, 0xb0), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            regionBarFill = MakeBtn(regionBar, "填充选区 Enter", BtnKind.SmallPrimary, FillRegionSelection);
            regionBarCancel = MakeBtn(regionBar, "取消 Esc", BtnKind.Small, CancelRegionSelection);

            // 3D 视口左上模式条（原版 threeModeBar：共用区可画 / 显示共用区 / 线框 / 背景 / 统计 + 说明）
            modeBar = Add(canvasCard, new Card { Radius = 9, Fill = Th.Rgb(0x13, 0x16, 0x1b), Border = Th.Rgb(0x2b, 0x2f, 0x36), GradTop = Th.Rgb(0x17, 0x1a, 0x20), GradBottom = Th.Rgb(0x10, 0x13, 0x18), Visible = false });
            mbSharedPaint = MakeBtn(modeBar, "共用区可画", BtnKind.Small, ModeToggleSharedPaint);
            mbSharedView = MakeBtn(modeBar, "显示共用区", BtnKind.Small, () => ToggleSharedView());
            mbWire = MakeBtn(modeBar, "线框", BtnKind.Small, () => { ToggleWire(); if (ctx != IntPtr.Zero) Wt.wt_render(ctx); ModeBarSync(); });
            mbBg = MakeBtn(modeBar, "背景: 深黑", BtnKind.Small, () => { CycleBg(); ModeBarSync(); });
            mbStat = MakeTxt(modeBar, "未加载模型", Th.FTiny, Th.Rgb(0x9a, 0xa0, 0xa8), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            mbHint = MakeTxt(modeBar, "加载带 UV 的模型后，会标出原 UV 共用面。", Th.FTiny, Th.Rgb(0x8a, 0x8f, 0x98), TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);

            emptyCard = Add(canvasCard, new Card { Radius = 14, Fill = Th.Rgb(0x15, 0x1c, 0x26), Border = Th.Rgb(0x6b, 0x4e, 0x2e), Dashed = true, GradTop = Th.Rgb(0x1b, 0x24, 0x30), GradBottom = Th.Rgb(0x10, 0x15, 0x1d) });
            emptyIcon = MakeTxt(emptyCard, "⇩", new Font("Segoe UI Symbol", 18f), Th.Rgb(0xff, 0xad, 0x62), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            emptyTitle = MakeTxt(emptyCard, "把载具模型拖进来", Th.FTitle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            emptyDesc = MakeTxt(emptyCard, "GLB 或 glTF 模型；把文件拖进窗口，或点下面的按钮选择。本工具不会自动读取电脑或游戏目录。", Th.FSmall, Th.Rgb(0x93, 0xa0, 0xb0), TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            emptyPick = MakeBtn(emptyCard, "选择模型文件", BtnKind.Primary, OpenModelDialog);

            // ---------- 右：工作室面板 ----------
            studioCard = Add(this, new Card { Radius = 10, Fill = Th.Panel, Border = Th.Line });
            string[] stabs = { "旧化", "贴花", "导出/存档", "设置" };
            for (int i = 0; i < 4; ++i) { int ti = i; studioTabs[i] = MakeBtn(studioCard, stabs[i], BtnKind.StudioTab, () => ToggleDrawer(ti)); }
            lblLayerHead = MakeTxt(studioCard, "图层", Th.FSmallBold, Th.Sec, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            lblLayerCount = MakeTxt(studioCard, "1 层", Th.FTiny, Th.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            layerList = Add(studioCard, new LayerList());
            layerList.BackColor = Th.Panel;
            layerList.SelectedChanged += (idx) =>
            {
                if (loading || ctx == IntPtr.Zero || idx < 0) return;
                int nL = Wt.wt_layer_count(ctx);
                if (nL < 2) return;
                if (idx < 1) idx = 1; // 底图只读，点它仍落在涂装层上，避免“选中底图却画到别层”
                if (idx >= nL) idx = nL - 1;
                Wt.wt_layer_select(ctx, idx);
                layerList.SelectedIndex = idx; layerList.ActiveIndex = idx; layerList.Invalidate();
                SyncLayerProps();
            };
            layerList.EyeClicked += (idx) =>
            {
                if (ctx == IntPtr.Zero) return;
                int vis = Wt.wt_layer_visible(ctx, idx) != 0 ? 0 : 1;
                Wt.wt_layer_set_visible(ctx, idx, vis);
                Wt.wt_render(ctx);
                RefreshLayers(true);
                if (view2D) board.Reload();
            };
            layerList.RenameRequested += (idx) => RenameLayer(idx);
            btnLAdd = MakeBtn(studioCard, "+ 新建", BtnKind.Mini, LayerAdd);
            btnLDup = MakeBtn(studioCard, "复制", BtnKind.Mini, LayerDup);
            btnLDel = MakeBtn(studioCard, "删除", BtnKind.MiniDanger, LayerDel);
            btnLFlipH = MakeBtn(studioCard, "水平翻转", BtnKind.Mini, () => DoFlip(0));
            btnLFlipV = MakeBtn(studioCard, "垂直翻转", BtnKind.Mini, () => DoFlip(1));
            btnLUp = MakeBtn(studioCard, "↑ 上移", BtnKind.Mini, LayerMoveUp);
            btnLDown = MakeBtn(studioCard, "↓ 下移", BtnKind.Mini, LayerMoveDown);
            btnLMerge = MakeBtn(studioCard, "合并", BtnKind.Mini, LayerMerge);
            btnLAlpha = MakeBtn(studioCard, "锁透明", BtnKind.Mini, LayerToggleAlpha);
            btnLSolo = MakeBtn(studioCard, "独奏", BtnKind.Mini, LayerToggleSolo);
            btnLClear = MakeBtn(studioCard, "清空", BtnKind.Mini, LayerClear);
            lblBlend = MakeTxt(studioCard, "混合", Th.FTiny, Th.LabelDim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            cbBlend = Add(studioCard, new Picker());
            cbBlend.Items = new string[] { "正常", "正片叠底", "滤色", "叠加", "柔光", "强光", "变亮", "变暗", "差值", "颜色减淡", "颜色加深", "相加" };
            cbBlend.SelectedIndexChanged += (s, e) => { if (!syncingBlend && ctx != IntPtr.Zero && layerList.SelectedIndex >= 1) { Wt.wt_layer_set_blend(ctx, layerList.SelectedIndex, cbBlend.SelectedIndex); Wt.wt_render(ctx); RefreshLayers(true); if (view2D) board.Reload(); } };
            rowLayerOp = MakeSlider(studioCard, "透明度", "%", 0, 100, 100);
            rowLayerOp.Changed += (s, e) =>
            {
                if (loading || ctx == IntPtr.Zero || layerList.SelectedIndex < 1) return;
                Wt.wt_layer_set_opacity(ctx, layerList.SelectedIndex, (float)(rowLayerOp.Value / 100.0));
                Wt.wt_render(ctx);
                RefreshLayers(true);
                if (view2D) board.Reload();
            };
            btnFillLayer = MakeBtn(studioCard, "填充当前层", BtnKind.Small, () => { if (ctx != IntPtr.Zero && Wt.wt_slot_count(ctx) > 0) { Wt.wt_fill_active(ctx); RefreshLayers(true); if (view2D) board.Reload(); } });
            btnMaskFromSel = MakeBtn(studioCard, "选区→蒙版", BtnKind.Mini, MaskFromSelection);
            btnMaskToggle = MakeBtn(studioCard, "蒙版开/关", BtnKind.Mini, MaskToggle);
            btnMaskInvert = MakeBtn(studioCard, "蒙版反相", BtnKind.Mini, MaskInvert);
            btnMaskDel = MakeBtn(studioCard, "删蒙版", BtnKind.Mini, MaskDelete);

            // 抽屉
            drawerCard = Add(studioCard, new Card { Radius = 8, Fill = Th.DrawerBg, Border = Th.Rgb(0x2c, 0x35, 0x42), Visible = false, AutoScroll = true });
            try { drawerCard.HandleCreated += (s, e) => { try { SetWindowTheme(drawerCard.Handle, "DarkMode_Explorer", null); } catch { } }; } catch { }
            btnDrawerClose = MakeBtn(drawerCard, "✕ 收起", BtnKind.Mini, () => ToggleDrawer(-1));
            txtDrawerTitle = MakeTxt(drawerCard, "旧化", Th.FSmallBold, Th.Sec, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            // 旧化块
            dWxTitle = MakeTxt(drawerCard, "旧化 / 战损", Th.FSmallBold, Th.Sec, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            dWxBadge = MakeTxt(drawerCard, "本地算法", Th.FTiny, Th.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            Txt lEff = MakeTxt(drawerCard, "效果", Th.FSmall, Th.LabelDim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); lEff.Name = "dw";
            cbWeather = Add(drawerCard, new Picker());
            cbWeather.Items = new string[] { "风沙尘土斑驳", "金属划痕掉漆", "烟熏积碳", "锈蚀流挂", "雨痕水渍", "漆面剥落" };
            cbWeather.SelectedIndex = 0; cbWeather.Name = "dw";
            rowWeatherStr = MakeSlider(drawerCard, "强度", "%", 10, 100, 45); rowWeatherStr.Name = "dw";
            btnWxRegion = MakeBtn(drawerCard, "只作用于区块选区：关", BtnKind.Small, ToggleWxRegion); btnWxRegion.Name = "dw";
            btnApplyWeather = MakeBtn(drawerCard, "应用旧化效果", BtnKind.Small, ApplyWeather); btnApplyWeather.Name = "dw";
            dWxHint = MakeTxt(drawerCard, "纯本地算法；叠加到当前图层，可 Ctrl+Z 撤销。每次应用随机生成，想换花样再点一次。", Th.FTiny, Th.Faint, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak); dWxHint.Name = "dw";

            // 贴花块
            btnDecalPick2 = MakeBtn(drawerCard, "选择贴花图片…", BtnKind.Small, () => { PickDecalFile(); }); btnDecalPick2.Name = "wd";
            lblDecalName2 = MakeTxt(drawerCard, "未选择贴花（PNG / JPG，透明底最佳）", Th.FTiny, Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); lblDecalName2.Name = "wd";
            rowDecalRot2 = MakeSlider(drawerCard, "旋转", "°", -180, 180, decalRot); rowDecalRot2.Name = "wd";
            rowDecalRot2.Changed += (s, e) => { decalRot = (int)rowDecalRot2.Value; if (ctx != IntPtr.Zero) Wt.wt_decal_set_rot(ctx, decalRot); SyncDecalLabels(); };
            lblDecalHint2 = MakeTxt(drawerCard, "选好后用左侧「贴花」工具在模型上点击落图；大小由笔刷尺寸决定。", Th.FTiny, Th.Faint, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak); lblDecalHint2.Name = "wd";
            lblScope3 = MakeTxt(drawerCard, "贴合方式", Th.FTiny, Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); lblScope3.Name = "wd";
            cbDecalScope3 = Add(drawerCard, new Picker()); cbDecalScope3.Name = "wd";
            cbDecalScope3.Items = new string[] { "共享 UV（原版）", "单面绘制（截掉共用面）" };
            cbDecalScope3.SelectedIndex = decalScopeSingle ? 1 : 0;
            cbDecalScope3.SelectedIndexChanged += (s, e) => { if (syncingScope) return; bool ns = cbDecalScope3.SelectedIndex == 1; if (ns == decalScopeSingle) return; decalScopeSingle = ns; if (ctx != IntPtr.Zero) Wt.wt_decal_set_scope(ctx, decalScopeSingle ? 1 : 0); SyncScopeControls(); PushDynamics(); };
            lblPlaceHead = MakeTxt(drawerCard, "落点列表（点选可单独修改）", Th.FTiny, Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); lblPlaceHead.Name = "wd";
            listPlace = new ListBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Th.Rgb(0x0d, 0x10, 0x15), ForeColor = Th.Text, IntegralHeight = false, Font = Th.FSmall, Name = "wd" };
            listPlace.SelectedIndexChanged += (s, e) => LoadPlaceToSliders();
            drawerCard.Controls.Add(listPlace);
            rowPlaceW = MakeSlider(drawerCard, "宽度", "px", 8, 512, 64); rowPlaceW.Name = "wd";
            rowPlaceRot = MakeSlider(drawerCard, "旋转", "°", -180, 180, 0); rowPlaceRot.Name = "wd";
            rowPlaceOp = MakeSlider(drawerCard, "不透明", "%", 10, 100, 100); rowPlaceOp.Name = "wd";
            btnPlaceApply = MakeBtn(drawerCard, "应用修改到选中落点", BtnKind.Small, ApplyPlaceEdit); btnPlaceApply.Name = "wd";
            btnPlaceFlip = MakeBtn(drawerCard, "水平翻转选中", BtnKind.Small, TogglePlaceFlip); btnPlaceFlip.Name = "wd";
            btnPlaceFlipV = MakeBtn(drawerCard, "垂直翻转选中", BtnKind.Small, TogglePlaceFlipV); btnPlaceFlipV.Name = "wd";
            btnPlaceDel = MakeBtn(drawerCard, "删除选中落点", BtnKind.Small, DeletePlace); btnPlaceDel.Name = "wd";
            btnPlaceClear = MakeBtn(drawerCard, "清空全部落点", BtnKind.Small, ClearPlaces); btnPlaceClear.Name = "wd";
            btnPlaceDup = MakeBtn(drawerCard, "复制一份", BtnKind.Small, DuplicatePlace); btnPlaceDup.Name = "wd";
            btnPlaceHide = MakeBtn(drawerCard, "隐藏选中", BtnKind.Small, TogglePlaceHidden); btnPlaceHide.Name = "wd";
            btnPlaceTint = MakeBtn(drawerCard, "应用配色（左栏内/外色）", BtnKind.Small, ApplyPlaceTint); btnPlaceTint.Name = "wd";
            btnPlaceResetTint = MakeBtn(drawerCard, "恢复原色", BtnKind.Small, ResetPlaceTint); btnPlaceResetTint.Name = "wd";
            btnPlaceLib = MakeBtn(drawerCard, "从贴花库选…", BtnKind.Small, OpenPresetDecalDialog); btnPlaceLib.Name = "wd";
            lblPlaceHint = MakeTxt(drawerCard, "落点列表可逐条改宽度/旋转/透明度、翻转、删除、清空；用画笔等其它工具落笔后落点会合并固化。", Th.FTiny, Th.Faint, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak); lblPlaceHint.Name = "wd";

            // 导出块
            chFolder = MakeBtn(drawerCard, "", BtnKind.Choice, ExportFolderDialog); chFolder.Title = "导出皮肤文件夹"; chFolder.Desc = ".blk + .dds 整个文件夹，放进 UserSkins"; chFolder.On = true; chFolder.Name = "ex";
            chDds = MakeBtn(drawerCard, "", BtnKind.Choice, ExportDdsDialog); chDds.Title = "导出当前槽位 DDS"; chDds.Desc = "只导出当前槽位的贴图文件"; chDds.Name = "ex";
            chPng = MakeBtn(drawerCard, "", BtnKind.Choice, ExportPngDialog); chPng.Title = "另存当前槽位 PNG"; chPng.Desc = "查看 / 分享用，不进游戏"; chPng.Name = "ex";
            lblFolder = MakeTxt(drawerCard, "文件夹名", Th.FTiny, Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); lblFolder.Name = "ex";
            txtFolder = Add(drawerCard, new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Th.Rgb(0x0d, 0x10, 0x15), ForeColor = Th.Text, MaxLength = 80 }); txtFolder.Name = "ex";
            txtFolder.TextChanged += (s, e) => savedFolder = txtFolder.Text;
            lblDdsFmt = MakeTxt(drawerCard, "DDS 格式", Th.FTiny, Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); lblDdsFmt.Name = "ex";
            cbDds = Add(drawerCard, new Picker()); cbDds.Name = "ex";
            cbDds.Items = new string[] { "A8R8G8B8 · 原样未压缩", "DXT5 · 带透明", "DXT1 · 无透明" };
            cbDds.SelectedIndex = 0;
            cbDds.SelectedIndexChanged += (s, e) => { ddsFormat = Math.Max(0, cbDds.SelectedIndex); };
            lblBlkName = MakeTxt(drawerCard, "载具内部名（BLK 文件名）", Th.FTiny, Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); lblBlkName.Name = "ex";
            txtBlkName = Add(drawerCard, new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Th.Rgb(0x0d, 0x10, 0x15), ForeColor = Th.Text, MaxLength = 80 }); txtBlkName.Name = "ex";
            lblInnerName = MakeTxt(drawerCard, "BLK 内名称 name:t（留空自动）", Th.FTiny, Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); lblInnerName.Name = "ex";
            txtInnerName = Add(drawerCard, new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Th.Rgb(0x0d, 0x10, 0x15), ForeColor = Th.Text, MaxLength = 80 }); txtInnerName.Name = "ex";
            Picker pExpMip = Add(drawerCard, new Picker()); pExpMip.Name = "ex2";
            cbExpMip = pExpMip;
            pExpMip.Items = new string[] { "Mip：完整 Mip 链", "Mip：只写一层" }; pExpMip.SelectedIndex = 0;
            pExpMip.SelectedIndexChanged += (s, e) => { expMip = Math.Max(0, pExpMip.SelectedIndex); };
            Picker pExpSize = Add(drawerCard, new Picker()); pExpSize.Name = "ex2";
            cbExpSize = pExpSize;
            pExpSize.Items = new string[] { "尺寸：2048（默认）", "尺寸：按贴图原尺寸", "尺寸：256", "尺寸：512", "尺寸：1024", "尺寸：4096" }; pExpSize.SelectedIndex = 0;
            pExpSize.SelectedIndexChanged += (s, e) => { int[] vs = { 2048, 0, 256, 512, 1024, 4096 }; expSize = vs[Math.Max(0, Math.Min(5, pExpSize.SelectedIndex))]; };
            Picker pExpBleed = Add(drawerCard, new Picker()); pExpBleed.Name = "ex2";
            cbExpBleed = pExpBleed;
            pExpBleed.Items = new string[] { "边缘扩散：0", "边缘扩散：2", "边缘扩散：4（默认）", "边缘扩散：8", "边缘扩散：16" }; pExpBleed.SelectedIndex = 2;
            pExpBleed.SelectedIndexChanged += (s, e) => { int[] vs = { 0, 2, 4, 8, 16 }; expBleed = vs[Math.Max(0, Math.Min(4, pExpBleed.SelectedIndex))]; };
            btnExpSeam = MakeBtn(drawerCard, "UV 岛外填充：开", BtnKind.Small, ToggleExpSeam); btnExpSeam.Name = "ex2";
            btnExpNormal = MakeBtn(drawerCard, "生成 _n 法线贴图：关", BtnKind.Small, ToggleExpNormal); btnExpNormal.Name = "ex2";
            rowExpNormalStr = MakeSlider(drawerCard, "法线强度", "", 1, 6, 2); rowExpNormalStr.Name = "ex2";
            rowExpNormalStr.Changed += (s, e) => { if (ctx != IntPtr.Zero) PushExportOptions(); };
            btnUserSkins = MakeBtn(drawerCard, "一键导出到 UserSkins", BtnKind.SmallPrimary, ExportToUserSkins); btnUserSkins.Name = "ex";
            btnExportZip = MakeBtn(drawerCard, "导出 ZIP（备用）", BtnKind.Small, ExportZipDialog); btnExportZip.Name = "ex";
            btnExportBlkOnly = MakeBtn(drawerCard, "只导出 BLK", BtnKind.Small, ExportBlkOnlyDialog); btnExportBlkOnly.Name = "ex";
            lblSlotExport = MakeTxt(drawerCard, "导出槽位：全部已绘制", Th.FTiny, Th.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); lblSlotExport.Name = "ex";
            btnSlotPick = MakeBtn(drawerCard, "选择导出槽位…", BtnKind.Small, OpenSlotFilterDialog); btnSlotPick.Name = "ex";
            btnSlotAll = MakeBtn(drawerCard, "全选槽位", BtnKind.Small, ClearSlotFilter); btnSlotAll.Name = "ex";
            btnSlotMain = MakeBtn(drawerCard, "只选主槽", BtnKind.Small, SelectMainSlotOnly); btnSlotMain.Name = "ex";
            btnViewShot = MakeBtn(drawerCard, "视口截图 PNG", BtnKind.Small, ExportViewShotDialog); btnViewShot.Name = "ex";
            btnSaveProj = MakeBtn(drawerCard, "导出工程文件（.wtproj）…", BtnKind.Small, () => SaveProjectDialog()); btnSaveProj.Name = "ex";
            btnLoadProj = MakeBtn(drawerCard, "打开工程文件（.wtproj）…", BtnKind.Small, LoadProjectDialog); btnLoadProj.Name = "ex";

            // 设置块
            lblSetInfo = MakeTxt(drawerCard, "涂装工坊 桌面版 · 原生内核 2.0（D3D11 / DDS / BLK）\n纯本地处理：不联网、不上传、不自动读取电脑或游戏目录。", Th.FSmall, Th.Dim, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak); lblSetInfo.Name = "st";
            btnCycleBg2 = MakeBtn(drawerCard, "视口背景：深黑", BtnKind.Small, CycleBg); btnCycleBg2.Name = "st";
            btnShortcuts2 = MakeBtn(drawerCard, "快捷键与鼠标操作…", BtnKind.Small, ShowShortcuts); btnShortcuts2.Name = "st";
            btnAbout2 = MakeBtn(drawerCard, "关于 涂装工坊 桌面版…", BtnKind.Small, ShowAbout); btnAbout2.Name = "st";
            btnAutoSave = MakeBtn(drawerCard, "自动保存：开", BtnKind.Small, ToggleAutoSave); btnAutoSave.Name = "st";
            btnRestoreAuto = MakeBtn(drawerCard, "恢复上次自动保存", BtnKind.Small, RestoreAutoSave); btnRestoreAuto.Name = "st";
            btnAgent = MakeBtn(drawerCard, "Agent 接口：关", BtnKind.Small, ToggleAgent); btnAgent.Name = "st";
            btnLight2 = MakeBtn(drawerCard, "光照模式：默认", BtnKind.Small, CycleLightMode); btnLight2.Name = "st";
            btnRightLock = MakeBtn(drawerCard, "右键菜单锁：关", BtnKind.Small, ToggleRightLock); btnRightLock.Name = "st";
            btnAutoDiscard = MakeBtn(drawerCard, "丢弃上次自动保存", BtnKind.Small, DiscardAutoSave); btnAutoDiscard.Name = "st";
            btnPickAuto = MakeBtn(drawerCard, "吸管取色后自动切回画笔：开", BtnKind.Small, TogglePickAuto); btnPickAuto.Name = "st";
            btnRing = MakeBtn(drawerCard, "显示 3D 画笔光标圆环：开", BtnKind.Small, ToggleBrushRing); btnRing.Name = "st";
            btnGridSet = MakeBtn(drawerCard, "显示地面参考网格：关", BtnKind.Small, ToggleGridSet); btnGridSet.Name = "st";
            rowAutoRot = MakeSlider(drawerCard, "自动旋转速度", "", 0, 100, autoRotSpeed); rowAutoRot.Name = "st";
            rowAutoRot.Changed += (s, e) => { autoRotSpeed = (int)Math.Round(rowAutoRot.Value); };
            btnPenPressure = MakeBtn(drawerCard, "数位板笔压：开", BtnKind.Small, TogglePenPressure); btnPenPressure.Name = "st";
            cbPenCurve = Add(drawerCard, new Picker()); cbPenCurve.Name = "st";
            cbPenCurve.Items = new string[] { "笔压曲线：线性", "笔压曲线：柔和", "笔压曲线：硬朗" }; cbPenCurve.SelectedIndex = 1;
            cbPenCurve.SelectedIndexChanged += (s, e) => { penCurve = Math.Max(0, cbPenCurve.SelectedIndex); PushPenOptions(); };
            rowPenMin = MakeSlider(drawerCard, "最小笔径", "%", 0, 100, penMinPct); rowPenMin.Name = "st";
            rowPenMin.Changed += (s, e) => { penMinPct = (int)Math.Round(rowPenMin.Value); PushPenOptions(); };
            btnPenAlpha = MakeBtn(drawerCard, "笔压影响不透明度：开", BtnKind.Small, TogglePenAlpha); btnPenAlpha.Name = "st";
            btnPenEraser = MakeBtn(drawerCard, "笔尾橡皮：开", BtnKind.Small, TogglePenEraser); btnPenEraser.Name = "st";
            btnPenReject = MakeBtn(drawerCard, "忽略手指（仅笔）：开", BtnKind.Small, TogglePenReject); btnPenReject.Name = "st";
            listHistory = new ListBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Th.Rgb(0x0d, 0x10, 0x15), ForeColor = Th.Text, IntegralHeight = false, Font = Th.FSmall, Name = "st" };
            listHistory.SelectedIndexChanged += (s, e) => { if (!loadingHistory && listHistory.SelectedIndex >= 0) JumpHistory(listHistory.SelectedIndex); };
            drawerCard.Controls.Add(listHistory);
            lblSetInfo.Name = "st";

            Application.AddMessageFilter(this);
            poll = new Timer { Interval = 220 };
            poll.Tick += (s, e) => PollTick();
            poll.Start();
            rotTimer = new Timer { Interval = 40 };
            rotTimer.Tick += (s, e) => { if (autoRotate && autoRotSpeed > 0 && ctx != IntPtr.Zero && HasModel()) Wt.wt_orbit(ctx, 0.014f * (autoRotSpeed / 30f), 0f); };
            rotTimer.Start();
        }

        void BuildViewMenu()
        {
            menuView = new ContextMenuStrip { BackColor = Th.Rgb(0x12, 0x17, 0x1f), ForeColor = Th.Rgb(0xcb, 0xd5, 0xe1), Renderer = new DarkMenuRenderer(), Font = Th.FSmall, ShowImageMargin = false };
            // 只保留 HUD / 左栏 / 模式条 / 设置里没有的布局项；视角、对称、区块、线框/背景/光照/网格/白模等均已在这些位置提供，不再重复
            menuView.Items.Add("─ 布局 ─");
            menuView.Items.Add("专注画布（隐藏两侧面板）", null, (s, e) => ToggleFocusCanvas());
            menuView.Items.Add("双视图（3D + 2D 并列）", null, (s, e) => ToggleDualView());
        }

        bool HasModel() { return ctx != IntPtr.Zero && Wt.wt_slot_count(ctx) > 0; }
        public IntPtr CtxHandle { get { return ctx; } }
        public string ModelStem() { return modelName ?? ""; }
        public void OpenModelFromPath(string path) { LoadModel(path); }

        // ---------------- 布局 ----------------
        void LayoutUi()
        {
            try { LayoutUiCore(); }
            catch (Exception ex) { try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "wt_layout_err.txt"), ex.ToString()); } catch { } }
        }
        void LayoutUiCore()
        {
            if (topBar == null || ClientSize.Width < 50) return;
            int W = ClientSize.Width, H = ClientSize.Height;
            int topH = Th.S(56), pad = Th.S(10), gap = Th.S(8);
            topBar.SetBounds(0, 0, W, topH);
            if (sticker != null && !stickerMode) sticker.Visible = false;
            // 顶栏
            brand.SetBounds(Th.S(16), 0, Th.S(176), topH);
            int tx = Th.S(16) + Th.S(176) + Th.S(14);
            int tabW = Th.S(76), tabH = Th.S(32);
            tabsBox.SetBounds(tx, (topH - Th.S(40)) / 2, tabW * 3 + Th.S(20), Th.S(40));
            tabSticker.SetBounds(Th.S(4), Th.S(4), tabW, tabH);
            tabBoard.SetBounds(Th.S(4) + tabW + Th.S(6), Th.S(4), tabW, tabH);
            tabThree.SetBounds(Th.S(4) + (tabW + Th.S(6)) * 2, Th.S(4), tabW, tabH);
            int bx = tx + tabsBox.Width + Th.S(14);
            int vBy = (topH - Th.S(34)) / 2, vH = Th.S(34);
            btnVehiclesTop.SetBounds(bx, vBy, Th.S(96), vH); bx += Th.S(96) + gap;
            btnSaveTop.SetBounds(bx, vBy, Th.S(80), vH); bx += Th.S(80) + gap;
            btnHelpTop.SetBounds(bx, vBy, Th.S(76), vH); bx += Th.S(76) + gap;
            btnThemeTop.Text = Th.Light ? "☾ 深色" : "☀ 浅色";
            btnThemeTop.SetBounds(bx, vBy, Th.S(84), vH);
            int bw = Th.S(216);
            badge.SetBounds(W - Th.S(16) - bw, (topH - Th.S(30)) / 2, bw, Th.S(30));
            badge.Visible = bx + Th.S(84) + Th.S(12) <= W - Th.S(16) - bw;
            if (stickerMode && sticker != null)
            {
                railCard.Visible = false; leftCard.Visible = false; canvasCard.Visible = false; studioCard.Visible = false;
                sticker.Visible = true; sticker.SetBounds(0, topH, W, Math.Max(10, H - topH)); sticker.LayoutNow();
                return;
            }
            if (railCard != null) railCard.Visible = true;
            if (leftCard != null) leftCard.Visible = true;
            if (canvasCard != null) canvasCard.Visible = true;
            if (studioCard != null) studioCard.Visible = !focusCanvas && HasModel();

            bool has = HasModel();
            int bodyY = topH + gap, bodyH = Math.Max(10, H - bodyY - pad);
            int railW = Th.S(54), leftW = Th.S(250), rightW = Th.S(268);
            if (focusCanvas)
            {
                railCard.Visible = false; leftCard.Visible = false;
                canvasCard.SetBounds(pad, bodyY, Math.Max(Th.S(200), W - pad * 2), bodyH);
                LayoutCanvas(canvasCard.Width, bodyH, has);
                return;
            }
            railCard.SetBounds(pad, bodyY, railW, bodyH);
            leftCard.SetBounds(pad + railW + gap, bodyY, leftW, bodyH);
            int canvasX = pad + railW + gap + leftW + gap;
            int canvasRight = has ? (W - pad - rightW - gap) : (W - pad);
            int canvasW = Math.Max(Th.S(200), canvasRight - canvasX);
            canvasCard.SetBounds(canvasX, bodyY, canvasW, bodyH);
            studioCard.Visible = has;
            if (has) studioCard.SetBounds(W - pad - rightW, bodyY, rightW, bodyH);

            LayoutRail(bodyH);
            LayoutLeftPanel(bodyH, has);
            LayoutCanvas(canvasW, bodyH, has);
            if (has) LayoutStudio(rightW, bodyH);
        }

        void LayoutRail(int railH)
        {
            bool has = HasModel();
            int iw = railCard.Width - Th.S(8), ix = Th.S(4);
            int y = Th.S(6);
            int rh = railH < Th.S(680) ? Th.S(34) : Th.S(42), rs = rh + Th.S(2);
            // 顺序对齐原版 perf141：绘制（画笔 喷枪 橡皮 直线 吸管 模糊 填充）→ 选区（区块 选择）→ 贴花（贴花 刻蚀）
            int[] drawOrder = { 0, 1, 2, 3, 4, 8, 5 };
            railCapDraw.SetBounds(ix, y, iw, Th.S(14)); y += Th.S(16);
            foreach (int ti in drawOrder) { toolBtns[ti].SetBounds(ix, y, iw, rh); y += rs; }
            toolBtns[4].Visible = has && !view2D;
            btnSelRail.SetBounds(ix, y, iw, rh); y += rs;
            btnSelRail.Enabled = has; btnSelRail.Visible = false;
            y += Th.S(2);
            railCapSel.SetBounds(ix, y, iw, Th.S(14)); y += Th.S(16);
            toolBtns[9].SetBounds(ix, y, iw, rh); y += rs;
            toolBtns[9].Visible = has && !view2D;
            toolBtns[10].SetBounds(ix, y, iw, rh); y += rs;
            toolBtns[10].Visible = has && !view2D;
            y += Th.S(2);
            railCapDecal.SetBounds(ix, y, iw, Th.S(14)); y += Th.S(16);
            toolBtns[6].SetBounds(ix, y, iw, rh); y += rs;
            toolBtns[7].SetBounds(ix, y, iw, rh); y += rs;
            for (int i = 0; i < 11; ++i) toolBtns[i].Enabled = has;
            // 底部 撤销 / 重做
            int by = railH - Th.S(8) - rh * 2 - Th.S(4);
            btnUndoRail.SetBounds(ix, by, iw, rh);
            btnRedoRail.SetBounds(ix, by + rs, iw, rh);
            railCapDraw.Visible = has; railCapSel.Visible = has; railCapDecal.Visible = has;
            btnUndoRail.Enabled = has && ctx != IntPtr.Zero && Wt.wt_can_undo(ctx) != 0;
            btnRedoRail.Enabled = has && ctx != IntPtr.Zero && Wt.wt_can_redo(ctx) != 0;
        }

        void LayoutLeftPanel(int h, bool has)
        {
            leftCard.AutoScrollPosition = new Point(0, 0);
            int ix = Th.S(10), iw = leftCard.Width - Th.S(20);
            bool sbVisible = leftCard.VerticalScroll.Visible;
            if (sbVisible) iw -= SystemInformation.VerticalScrollBarWidth;
            int y = Th.S(8);
            secModel.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(24) + Th.S(6);
            bool mo = secModelOpen;
            SetVis(btnPickModel, mo); SetVis(btnModelDir, mo);
            SetVis(btnVehiclesL, mo); SetVis(btnDemo, mo);
            SetVis(btnBase, mo); SetVis(btnWhite, mo);
            SetVis(btnWhiteDetail, mo); SetVis(btnTexOverview, mo);
            SetVis(btnSharedView, false); SetVis(btnSharedPaint, false); SetVis(lblSharedStats, false); SetVis(btnPickTplFolder, mo); SetVis(btnPickTplZip, mo); SetVis(btnPickTplBlk, mo);
            SetVis(btnClear3D, mo); SetVis(lblSlot, mo); SetVis(cbSlot, mo);
            btnBase.Enabled = has; btnWhite.Enabled = has; btnClear3D.Enabled = has;
            btnWhiteDetail.Enabled = has; btnTexOverview.Enabled = has; btnSharedView.Enabled = has; cbSlot.Enabled = has;
            btnSharedPaint.Enabled = has; btnSharedPaint.Text = sharedPaintOn ? "共用区可画" : "只画独占区"; btnSharedPaint.On = sharedPaintOn; btnSharedPaint.Invalidate();
            btnPickTplFolder.Enabled = has; btnPickTplZip.Enabled = has; btnPickTplBlk.Enabled = has;
            btnSharedView.Text = sharedView ? "隐藏共用区" : "显示共用区"; btnSharedView.On = sharedView; btnSharedView.Invalidate();
            UpdateSharedStats();
            btnBase.Invalidate(); btnWhite.Invalidate(); btnClear3D.Invalidate(); btnWhiteDetail.Invalidate(); btnTexOverview.Invalidate();
            if (mo)
            {
                btnPickModel.SetBounds(ix, y, iw, Th.S(30)); y += Th.S(36);
                btnModelDir.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnPickTplFolder.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                int hwT = (iw - Th.S(6)) / 2;
                btnPickTplZip.SetBounds(ix, y, hwT, Th.S(26));
                btnPickTplBlk.SetBounds(ix + hwT + Th.S(6), y, hwT, Th.S(26)); y += Th.S(30);
                int hw0 = (iw - Th.S(6)) / 2;
                btnVehiclesL.SetBounds(ix, y, hw0, Th.S(26));
                btnDemo.SetBounds(ix + hw0 + Th.S(6), y, hw0, Th.S(26)); y += Th.S(30);
                btnClear3D.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                int hw = (iw - Th.S(6)) / 2;
                btnBase.SetBounds(ix, y, hw, Th.S(26));
                btnWhite.SetBounds(ix + hw + Th.S(6), y, hw, Th.S(26)); y += Th.S(30);
                btnWhiteDetail.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnTexOverview.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                lblSlot.SetBounds(ix, y, Th.S(34), Th.S(26));
                cbSlot.SetBounds(ix + Th.S(38), y, iw - Th.S(38), Th.S(26)); y += Th.S(32);
                y += Th.S(4);
            }
            secBrush.Visible = has;
            secMat.Visible = has;
            if (!has) { HideBrushBlocks(); return; }
            secBrush.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(24) + Th.S(4);
            secBrush.Mini = ToolNames[curTool];
            if (secBrushOpen)
            {
                int t = curTool;
                bool showColor = (t == 0 || t == 1 || t == 3 || t == 5 || t == 9);
                bool showPreset = (t == 0 || t == 1);
                bool showSize = (t == 0 || t == 1 || t == 2 || t == 3 || t == 7 || t == 8);
                bool showAlpha = (t == 0 || t == 1 || t == 2 || t == 3 || t == 7 || t == 8 || t == 9);
                bool showHard = (t == 0 || t == 1 || t == 2 || t == 3);
                bool showTip = (t == 0);
                bool showSym = (t == 0 || t == 1 || t == 3 || t == 7 || t == 8);
                SetVis(colorBtn, showColor); SetVis(hexBox, showColor); SetVis(swatches, showColor);
                SetVis(lblPreset, showPreset); for (int i = 0; i < 3; ++i) SetVis(presetBtns[i], showPreset);
                SetVis(lblQSize, showPreset); for (int i = 0; i < 4; ++i) SetVis(sizeBtns[i], showPreset);
                SetVis(rowSize, showSize); SetVis(rowAlpha, showAlpha); SetVis(rowHard, showHard);
                SetVis(btnDecalPick, t == 6); SetVis(btnPresetDecal, t == 6);
                SetVis(lblDecalName, t == 6); SetVis(rowDecalRot, t == 6); SetVis(lblDecalHint, t == 6);
                SetVis(btnDecalFlipH, t == 6); SetVis(btnDecalFlipV, t == 6); SetVis(btnDecalTint, t == 6); SetVis(btnDecalTintColor, t == 6); SetVis(btnDecalTintOut, t == 6); SetVis(btnDecalScope, t == 6);
                SetVis(lblTip, showTip); SetVis(cbTip, showTip); SetVis(rowSpacing, showTip); SetVis(btnContinuous, showTip); SetVis(rowJitter, showTip); SetVis(rowAngle, showTip); SetVis(rowSmooth, showTip);
                if (btnDecalScope != null) { btnDecalScope.Text = decalScopeSingle ? "落点方式：单面绘制（截断片外）" : "落点方式：共享 UV"; btnDecalScope.On = decalScopeSingle; btnDecalScope.Invalidate(); }
                SyncScopeControls();
                for (int i = 0; i < 3; ++i) { SetVis(symBtns[i], showSym); symBtns[i].On = (symMask & (1 << i)) != 0; symBtns[i].Invalidate(); }
                SetVis(btnRegionFill, false); SetVis(btnRegionCancel, false); // 区块填充/取消已移到视口浮动条
                SetVis(txtEtchText, t == 7 && etchMode == 1); SetVis(rowEtchSize, t == 7 && etchMode == 1); SetVis(btnEtchText, t == 7 && etchMode == 1);
                SetVis(cbEtchFont, t == 7 && etchMode == 1); SetVis(rowEtchAngle, t == 7 && (etchMode == 1 || etchMode == 2));
                SetVis(btnEtchColorPick, t == 7);
                SetVis(btnEtchImg, t == 7 && etchMode == 2);
                SetVis(rowEtchDepth, t == 7);
                for (int i = 0; i < 3; ++i) { SetVis(etchModeBtns[i], t == 7); etchModeBtns[i].On = etchMode == i; etchModeBtns[i].Invalidate(); }
                for (int i = 0; i < 4; ++i) { SetVis(etchDirBtns[i], t == 7); etchDirBtns[i].On = etchDir == i; etchDirBtns[i].Invalidate(); }
                SetVis(btnEtchSign, t == 7); SetVis(btnEtchColor, t == 7);
                btnEtchSign.Text = etchConvex ? "凸起" : "刻入"; btnEtchSign.On = etchConvex; btnEtchSign.Invalidate();
                btnEtchColor.Text = etchColorOn ? "着色：开" : "着色：关"; btnEtchColor.On = etchColorOn; btnEtchColor.Invalidate();
                SetVis(lblEtchHint, t == 7);

                if (showColor)
                {
                    colorBtn.SetBounds(ix, y, Th.S(34), Th.S(26));
                    hexBox.SetBounds(ix + Th.S(40), y + Th.S(2), iw - Th.S(40), Th.S(24));
                    y += Th.S(32);
                    swatches.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                }
                if (showPreset)
                {
                    lblPreset.SetBounds(ix, y, Th.S(30), Th.S(24));
                    int px = ix + Th.S(32);
                    for (int i = 0; i < 3; ++i) { presetBtns[i].SetBounds(px, y, Th.S(46), Th.S(24)); px += Th.S(46) + Th.S(4); }
                    y += Th.S(28);
                    lblQSize.SetBounds(ix, y, Th.S(30), Th.S(24));
                    px = ix + Th.S(32);
                    for (int i = 0; i < 4; ++i) { sizeBtns[i].SetBounds(px, y, Th.S(42), Th.S(24)); px += Th.S(42) + Th.S(4); }
                    y += Th.S(30);
                }
                if (showSize) { rowSize.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28); }
                if (showAlpha) { rowAlpha.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28); }
                if (showHard)
                {
                    rowHard.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                }
                if (showTip)
                {
                    lblTip.SetBounds(ix, y, Th.S(34), Th.S(24));
                    cbTip.SetBounds(ix + Th.S(38), y, iw - Th.S(38), Th.S(24)); y += Th.S(28);
                    rowSpacing.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                    btnContinuous.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                    rowJitter.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                    rowAngle.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                    rowSmooth.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                }
                if (showSym)
                {
                    int sw3 = (iw - Th.S(8)) / 3;
                    for (int i = 0; i < 3; ++i) symBtns[i].SetBounds(ix + i * (sw3 + Th.S(4)), y, sw3, Th.S(24));
                    y += Th.S(28);
                }
                if (t == 7)
                {
                    int sw3 = (iw - Th.S(8)) / 3;
                    for (int i = 0; i < 3; ++i) etchModeBtns[i].SetBounds(ix + i * (sw3 + Th.S(4)), y, sw3, Th.S(24));
                    y += Th.S(28);
                    if (etchMode == 1)
                    {
                        txtEtchText.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                        cbEtchFont.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                        rowEtchSize.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                        rowEtchAngle.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                        btnEtchText.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                    }
                    else if (etchMode == 2)
                    {
                        rowEtchAngle.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                        btnEtchImg.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                    }
                    int sw4 = (iw - Th.S(12)) / 4;
                    for (int i = 0; i < 4; ++i) etchDirBtns[i].SetBounds(ix + i * (sw4 + Th.S(4)), y, sw4, Th.S(24));
                    y += Th.S(28);
                    rowEtchDepth.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                    int hwE = (iw - Th.S(6)) / 2;
                    btnEtchSign.SetBounds(ix, y, hwE, Th.S(24));
                    btnEtchColor.SetBounds(ix + hwE + Th.S(6), y, hwE, Th.S(24)); y += Th.S(28);
                    btnEtchColorPick.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                    lblEtchHint.SetBounds(ix, y, iw, Th.S(32)); y += Th.S(36);
                }
                if (t == 6)
                {
                    btnDecalPick.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                    btnPresetDecal.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                    int hwD = (iw - Th.S(6)) / 2;
                    btnDecalFlipH.SetBounds(ix, y, hwD, Th.S(24));
                    btnDecalFlipV.SetBounds(ix + hwD + Th.S(6), y, hwD, Th.S(24)); y += Th.S(28);
                    btnDecalTint.SetBounds(ix, y, hwD, Th.S(24));
                    btnDecalTintColor.SetBounds(ix + hwD + Th.S(6), y, hwD, Th.S(24)); y += Th.S(28);
                    btnDecalTintOut.SetBounds(ix, y, hwD, Th.S(24));
                    btnDecalTintColor.Text = "内色…"; btnDecalTintOut.Text = "外色…";
                    btnDecalTintOut.SetBounds(ix + hwD + Th.S(6), y, hwD, Th.S(24)); y += Th.S(28);
                    btnDecalScope.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                    lblDecalName.SetBounds(ix, y, iw, Th.S(18)); y += Th.S(20);
                    rowDecalRot.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                    lblDecalHint.SetBounds(ix, y, iw, Th.S(36)); y += Th.S(40);
                }
                if (t != 4)
                {
                    int bw = (iw - Th.S(7)) / 2;
                    btnUndo3D.SetBounds(ix, y, bw, Th.S(28));
                    btnRedo3D.SetBounds(ix + bw + Th.S(7), y, bw, Th.S(28));
                    btnUndo3D.Enabled = ctx != IntPtr.Zero && Wt.wt_can_undo(ctx) != 0;
                    btnRedo3D.Enabled = ctx != IntPtr.Zero && Wt.wt_can_redo(ctx) != 0;
                }
                SetVis(btnUndo3D, t != 4); SetVis(btnRedo3D, t != 4);
                y += Th.S(36);
            }
            else { HideBrushBlocks(); y += Th.S(4); }

            // 材质（PBR）
            secMat.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(24) + Th.S(4);
            secMat.Mini = pbrCustom ? "自定义 PBR" : "原模型 PBR";
            SetVis(rowRough, secMatOpen); SetVis(rowMetal, secMatOpen); SetVis(btnMatReset, secMatOpen);
            for (int i = 0; i < 5; ++i) SetVis(matPresetBtns[i], secMatOpen);
            if (secMatOpen)
            {
                rowRough.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                rowMetal.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(28);
                int mw3 = (iw - Th.S(8)) / 3;
                for (int i = 0; i < 3; ++i) matPresetBtns[i].SetBounds(ix + i * (mw3 + Th.S(4)), y, mw3, Th.S(24));
                y += Th.S(28);
                int mw2 = (iw - Th.S(4)) / 2;
                matPresetBtns[3].SetBounds(ix, y, mw2, Th.S(24));
                matPresetBtns[4].SetBounds(ix + mw2 + Th.S(4), y, mw2, Th.S(24)); y += Th.S(28);
                btnMatReset.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
            }
            leftCard.AutoScrollMinSize = new Size(0, y + Th.S(8));
        }
        static void SetVis(Control c, bool v) { if (c != null && c.Visible != v) c.Visible = v; }
        void HideBrushBlocks()
        {
            Control[] all = { colorBtn, hexBox, swatches, lblPreset, presetBtns[0], presetBtns[1], presetBtns[2], lblQSize, sizeBtns[0], sizeBtns[1], sizeBtns[2], sizeBtns[3], rowSize, rowAlpha, rowHard, lblTip, cbTip, rowSpacing, btnContinuous, symBtns[0], symBtns[1], symBtns[2], btnRegionFill, btnRegionCancel, etchModeBtns[0], etchModeBtns[1], etchModeBtns[2], etchDirBtns[0], etchDirBtns[1], etchDirBtns[2], etchDirBtns[3], btnEtchSign, btnEtchColor, txtEtchText, rowEtchSize, btnEtchText, btnEtchImg, lblEtchHint, btnDecalPick, btnPresetDecal, btnDecalFlipH, btnDecalFlipV, btnDecalTint, btnDecalTintColor, btnDecalTintOut, btnDecalScope, rowJitter, rowAngle, rowSmooth, cbEtchFont, rowEtchAngle, rowEtchDepth, btnEtchColorPick, lblDecalName, rowDecalRot, lblDecalHint, btnUndo3D, btnRedo3D, secMat, rowRough, rowMetal, btnMatReset, matPresetBtns[0], matPresetBtns[1], matPresetBtns[2], matPresetBtns[3], matPresetBtns[4], lblSharedStats };
            foreach (Control c in all) SetVis(c, false);
        }

        void LayoutCanvas(int cw, int ch, bool has)
        {
            cStripH = Th.S(34); cFootH = Th.S(28);
            txtCanvasStatus.SetBounds(Th.S(28), 0, cw - Th.S(40), cStripH);
            int stageY = cStripH, stageH = Math.Max(10, ch - cStripH - cFootH);
            if (dualView && has)
            {
                int gap = Th.S(6);
                int vw = Math.Max(60, (int)((cw - gap) * 0.62));
                vpHost.SetBounds(1, stageY, vw, stageH);
                board.SetBounds(vw + gap, stageY, cw - vw - gap - 1, stageH);
                board.Visible = true; vpHost.Visible = true;
            }
            else
            {
                vpHost.SetBounds(1, stageY, cw - 2, stageH);
                board.SetBounds(1, stageY, cw - 2, stageH);
                board.Visible = view2D;
                vpHost.Visible = !view2D;
            }
            txtFootL.SetBounds(Th.S(12), ch - cFootH, cw - Th.S(170), cFootH);
            txtFootR.SetBounds(cw - Th.S(168), ch - cFootH, Th.S(156), cFootH);

            // 视图 ⋯
            int vbW = Th.S(76), vbH = Th.S(26);
            btnViewModel.SetBounds(cw - Th.S(12) - vbW, stageY + Th.S(8), vbW, vbH);
            btnViewModel.Visible = has && !view2D;
            // 2D 贴图：右上角选择要看/要画哪个贴图（槽位）
            int bsW = Math.Min(Th.S(300), Math.Max(Th.S(150), cw / 2));
            cbBoardSlot.SetBounds(cw - Th.S(12) - bsW, stageY + Th.S(8), bsW, Th.S(28));
            cbBoardSlot.Visible = has && view2D && !dualView;
            if (cbBoardSlot.Visible) cbBoardSlot.BringToFront();
            // HUD
            int hudW = Th.S(494), hudH = Th.S(58);
            hudCard.SetBounds(Th.S(10), stageY + stageH - Th.S(10) - hudH, Math.Min(hudW, cw - Th.S(20)), hudH);
            int hx = Th.S(6), hy = Th.S(6), hh = Th.S(24);
            int[] hwid = { 32, 32, 32, 32, 32, 44, 58, 44, 44, 44, 44 };
            for (int i = 0; i < hudBtns.Length; ++i) { hudBtns[i].SetBounds(hx, hy, Th.S(hwid[i]), hh); hx += Th.S(hwid[i]) + Th.S(4); }
            hudHint.SetBounds(Th.S(8), Th.S(6) + hh + Th.S(2), hudW - Th.S(16), Th.S(16));
            hudCard.Visible = has && !view2D && !dualView;
            hudCard.BringToFront();
            // 区块浮动操作条：贴在 HUD 上方，左对齐
            bool showRegionBar = curTool == 9 && has && !view2D && !dualView;
            regionBar.Visible = showRegionBar;
            if (showRegionBar)
            {
                int rbW = Math.Min(Th.S(640), cw - Th.S(24)), rbH = Th.S(38);
                regionBar.SetBounds(Th.S(10), hudCard.Top - Th.S(6) - rbH, rbW, rbH);
                int by = (rbH - Th.S(26)) / 2;
                int cwCancel = Th.S(68), cwFill = Th.S(96);
                int bx = rbW - Th.S(8) - cwCancel;
                regionBarCancel.SetBounds(bx, by, cwCancel, Th.S(26));
                bx -= Th.S(6) + cwFill;
                regionBarFill.SetBounds(bx, by, cwFill, Th.S(26));
                regionBarCount.SetBounds(Th.S(26), 0, Th.S(46), rbH);
                int hx0 = Th.S(74), hx1 = bx - Th.S(6);
                regionBarHint.SetBounds(hx0, 0, Math.Max(0, hx1 - hx0), rbH);
                regionBar.BringToFront();
            }
            // 原版 threeModeBar：3D 视口左上，共用区/线框/背景/统计+说明
            bool showModeBar = !view2D && !dualView;
            modeBar.Visible = showModeBar;
            if (showModeBar)
            {
                int mw = Math.Min(Th.S(760), cw - Th.S(100));
                if (mw < Th.S(420)) mw = Math.Max(Th.S(300), cw - Th.S(20));
                int mh = Th.S(84);
                modeBar.SetBounds(Th.S(10), stageY + Th.S(8), mw, mh);
                int by = Th.S(8), bh = Th.S(24), bx = Th.S(8);
                mbSharedPaint.SetBounds(bx, by, Th.S(126), bh); bx += Th.S(126) + Th.S(6);
                mbSharedView.SetBounds(bx, by, Th.S(94), bh); bx += Th.S(94) + Th.S(6);
                mbWire.SetBounds(bx, by, Th.S(48), bh); bx += Th.S(48) + Th.S(6);
                mbBg.SetBounds(bx, by, Th.S(92), bh); bx += Th.S(92) + Th.S(8);
                mbStat.SetBounds(bx, by, Math.Max(Th.S(40), mw - bx - Th.S(8)), bh);
                mbHint.SetBounds(Th.S(8), Th.S(37), mw - Th.S(16), mh - Th.S(39));
                modeBar.BringToFront();
                ModeBarSync();
            }

            // 空态卡片
            emptyCard.Visible = !has;
            if (!has)
            {
                int ew = Math.Min(Th.S(520), cw - Th.S(40)), eh = Th.S(216);
                int ex = (cw - ew) / 2, ey = stageY + (stageH - eh) / 2;
                emptyCard.SetBounds(ex, ey, ew, eh);
                emptyIcon.SetBounds(0, Th.S(14), ew, Th.S(34));
                emptyTitle.SetBounds(0, Th.S(50), ew, Th.S(28));
                emptyDesc.SetBounds(Th.S(36), Th.S(80), ew - Th.S(72), Th.S(40));
                int pw = Th.S(150), ph = Th.S(34);
                emptyPick.SetBounds((ew - pw) / 2, Th.S(150), pw, ph);
                emptyCard.BringToFront();
            }
            if (has) { btnViewModel.BringToFront(); }
            board.BringToFront();
            if (cbBoardSlot != null && cbBoardSlot.Visible) cbBoardSlot.BringToFront();
        }

        void LayoutStudio(int sw, int sh)
        {
            int ix = Th.S(10), iw = sw - Th.S(20);
            int tabsY = Th.S(8), tabH = Th.S(28);
            int tabW = (sw - Th.S(16) - Th.S(12)) / 4;
            for (int i = 0; i < 4; ++i) studioTabs[i].SetBounds(Th.S(8) + i * (tabW + Th.S(4)), tabsY, tabW, tabH);
            int blockH = Th.S(22) + Th.S(156) + Th.S(28) * 3 + Th.S(30) * 3 + Th.S(32) + Th.S(26);
            int layerTop = Math.Max(tabsY + tabH + Th.S(8), sh - Th.S(12) - blockH);
            int y = layerTop;
            lblLayerHead.SetBounds(ix, y, Th.S(60), Th.S(20));
            lblLayerCount.SetBounds(sw - ix - Th.S(132), y, Th.S(132), Th.S(20));
            y += Th.S(22);
            layerList.SetBounds(ix, y, iw, Th.S(150)); y += Th.S(156);
            int bw3 = (iw - Th.S(8)) / 3;
            btnLAdd.SetBounds(ix, y, bw3, Th.S(24));
            btnLDup.SetBounds(ix + bw3 + Th.S(4), y, bw3, Th.S(24));
            btnLDel.SetBounds(ix + (bw3 + Th.S(4)) * 2, y, bw3, Th.S(24)); y += Th.S(28);
            btnLUp.SetBounds(ix, y, bw3, Th.S(24));
            btnLDown.SetBounds(ix + bw3 + Th.S(4), y, bw3, Th.S(24));
            btnLMerge.SetBounds(ix + (bw3 + Th.S(4)) * 2, y, bw3, Th.S(24)); y += Th.S(28);
            btnLAlpha.SetBounds(ix, y, bw3, Th.S(24));
            btnLSolo.SetBounds(ix + bw3 + Th.S(4), y, bw3, Th.S(24));
            btnLClear.SetBounds(ix + (bw3 + Th.S(4)) * 2, y, bw3, Th.S(24)); y += Th.S(28);
            lblBlend.SetBounds(ix, y, Th.S(32), Th.S(24));
            cbBlend.SetBounds(ix + Th.S(36), y, iw - Th.S(36), Th.S(24)); y += Th.S(30);
            int bw2 = (iw - Th.S(6)) / 2;
            btnLFlipH.SetBounds(ix, y, bw2, Th.S(24));
            btnLFlipV.SetBounds(ix + bw2 + Th.S(6), y, bw2, Th.S(24)); y += Th.S(30);
            rowLayerOp.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
            btnFillLayer.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
            int bw4 = (iw - Th.S(9)) / 4;
            btnMaskFromSel.SetBounds(ix, y, bw4, Th.S(24));
            btnMaskToggle.SetBounds(ix + (bw4 + Th.S(3)), y, bw4, Th.S(24));
            btnMaskInvert.SetBounds(ix + (bw4 + Th.S(3)) * 2, y, bw4, Th.S(24));
            btnMaskDel.SetBounds(ix + (bw4 + Th.S(3)) * 3, y, bw4, Th.S(24));
            LayoutDrawer(sw, sh, layerTop);
        }

        void LayoutDrawer(int sw, int sh, int layerTop)
        {
            for (int i = 0; i < 4; ++i) { bool on = (drawer != "" && drawer == DrawerKey(i)); if (studioTabs[i].On != on) { studioTabs[i].On = on; studioTabs[i].Invalidate(); } }
            if (drawer == "") { drawerCard.Visible = false; return; }
            drawerCard.AutoScrollPosition = new Point(0, 0);
            int dw = sw - Th.S(12);
            // 右侧栏上下两块分区：抽屉只能是图层区上方那一段，绝不压到图层/按钮
            int maxH = Math.Max(Th.S(120), layerTop - Th.S(4) - Th.S(42));
            int ix = Th.S(10), iw = dw - Th.S(20) - SystemInformation.VerticalScrollBarWidth; // 始终预留竖滚动条宽度，杜绝横向滚动条
            int y = Th.S(10);
            btnDrawerClose.SetBounds(ix + iw - Th.S(60), y, Th.S(60), Th.S(22));
            txtDrawerTitle.SetBounds(ix, y, Math.Max(0, iw - Th.S(66)), Th.S(22));
            y += Th.S(28);
            drawerCard.Visible = true;
            if (drawer == "weather")
            {
                ShowWx(true); ShowWd(false); ShowEx(false); ShowSt(false);
                dWxTitle.SetBounds(ix, y, iw - Th.S(70), Th.S(20));
                dWxBadge.SetBounds(ix + iw - Th.S(70), y, Th.S(70), Th.S(20)); y += Th.S(26);
                // 效果
                Control lEff = FindByName("dw", true);
                if (lEff != null) lEff.SetBounds(ix, y, Th.S(36), Th.S(26));
                cbWeather.SetBounds(ix + Th.S(40), y, iw - Th.S(40), Th.S(26)); y += Th.S(32);
                rowWeatherStr.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnWxRegion.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnApplyWeather.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(34);
                dWxHint.SetBounds(ix, y, iw, Th.S(44)); y += Th.S(48);
            }
            else if (drawer == "decals")
            {
                ShowWx(false); ShowWd(true); ShowEx(false); ShowSt(false);
                int hwL = (iw - Th.S(6)) / 2;
                btnDecalPick2.SetBounds(ix, y, hwL, Th.S(24));
                btnPlaceLib.SetBounds(ix + hwL + Th.S(6), y, hwL, Th.S(24)); y += Th.S(27);
                lblDecalName2.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(18);
                rowDecalRot2.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(26);
                lblDecalHint2.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(18);
                lblScope3.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(17);
                cbDecalScope3.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(29);
                lblPlaceHead.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(18);
                int listH = Math.Max(Th.S(54), Math.Min(Th.S(110), sh - y - Th.S(384)));
                listPlace.SetBounds(ix, y, iw, listH); y += listH + Th.S(6);
                rowPlaceW.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(26);
                rowPlaceRot.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(26);
                rowPlaceOp.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                btnPlaceApply.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                int hwP = (iw - Th.S(6)) / 2;
                btnPlaceFlip.SetBounds(ix, y, hwP, Th.S(24));
                btnPlaceFlipV.SetBounds(ix + hwP + Th.S(6), y, hwP, Th.S(24)); y += Th.S(28);
                btnPlaceDel.SetBounds(ix, y, hwP, Th.S(24));
                btnPlaceClear.SetBounds(ix + hwP + Th.S(6), y, hwP, Th.S(24)); y += Th.S(28);
                btnPlaceDup.SetBounds(ix, y, hwP, Th.S(24));
                btnPlaceHide.SetBounds(ix + hwP + Th.S(6), y, hwP, Th.S(24)); y += Th.S(28);
                btnPlaceTint.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                btnPlaceResetTint.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                btnPlaceLib.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                lblPlaceHint.SetBounds(ix, y, iw, Th.S(32)); y += Th.S(34);
            }
            else if (drawer == "export")
            {
                ShowWx(false); ShowWd(false); ShowEx(true); ShowSt(false);
                chFolder.SetBounds(ix, y, iw, Th.S(44)); y += Th.S(48);
                chDds.SetBounds(ix, y, iw, Th.S(44)); y += Th.S(48);
                chPng.SetBounds(ix, y, iw, Th.S(44)); y += Th.S(52);
                lblSlotExport.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(18);
                btnSlotPick.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(27);
                int hwSl = (iw - Th.S(6)) / 2;
                btnSlotAll.SetBounds(ix, y, hwSl, Th.S(24));
                btnSlotMain.SetBounds(ix + hwSl + Th.S(6), y, hwSl, Th.S(24)); y += Th.S(29);
                lblFolder.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(18);
                txtFolder.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                lblDdsFmt.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(18);
                cbDds.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                lblBlkName.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(18);
                txtBlkName.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                lblInnerName.SetBounds(ix, y, iw, Th.S(16)); y += Th.S(18);
                txtInnerName.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                cbExpMip.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                cbExpSize.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                cbExpBleed.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                btnExpSeam.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                btnExpNormal.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                rowExpNormalStr.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnUserSkins.SetBounds(ix, y, iw, Th.S(30)); y += Th.S(36);
                btnViewShot.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnExportZip.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnExportBlkOnly.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnSaveProj.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnLoadProj.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
            }
            else if (drawer == "settings")
            {
                ShowWx(false); ShowWd(false); ShowEx(false); ShowSt(true);
                lblSetInfo.SetBounds(ix, y, iw, Th.S(40)); y += Th.S(46);
                btnCycleBg2.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnLight2.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnRightLock.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnShortcuts2.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnAbout2.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnAutoSave.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnRestoreAuto.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnAutoDiscard.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnPickAuto.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnRing.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnGridSet.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                rowAutoRot.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnPenPressure.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                cbPenCurve.SetBounds(ix, y, iw, Th.S(24)); y += Th.S(28);
                rowPenMin.SetBounds(ix, y, iw, Th.S(26)); y += Th.S(30);
                btnPenAlpha.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnPenEraser.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnPenReject.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                btnAgent.SetBounds(ix, y, iw, Th.S(28)); y += Th.S(32);
                if (listHistory != null) { listHistory.SetBounds(ix, y, iw, Th.S(140)); y += Th.S(146); }
            }
            int dh = Math.Min(maxH, y + Th.S(4));
            drawerCard.AutoScrollMinSize = new Size(0, y + Th.S(6));
            drawerCard.SetBounds(Th.S(6), Th.S(42), dw, dh);
            drawerCard.BringToFront();
            btnDrawerClose.BringToFront();
        }
        Control FindByName(string name, bool first)
        {
            foreach (Control c in drawerCard.Controls) if (c.Name == name && c.Visible) return c;
            return null;
        }
        Label FindExLabel(string prefix)
        {
            foreach (Control c in drawerCard.Controls) if (c is Label && c.Text != null && c.Text.StartsWith(prefix)) return (Label)c;
            return new Label();
        }
        string DrawerKey(int i) { return i == 0 ? "weather" : i == 1 ? "decals" : i == 2 ? "export" : "settings"; }
        void ShowWx(bool v) { dWxTitle.Visible = v; dWxBadge.Visible = v; dWxHint.Visible = v; cbWeather.Visible = v; rowWeatherStr.Visible = v; btnApplyWeather.Visible = v; btnWxRegion.Visible = v; foreach (Control c in drawerCard.Controls) if (c.Name == "dw") c.Visible = v; }
        void ShowWd(bool v) { btnDecalPick2.Visible = v; lblDecalName2.Visible = v; rowDecalRot2.Visible = v; lblDecalHint2.Visible = v; cbDecalScope3.Visible = v; lblScope3.Visible = v; lblPlaceHead.Visible = v; listPlace.Visible = v; rowPlaceW.Visible = v; rowPlaceRot.Visible = v; rowPlaceOp.Visible = v; btnPlaceApply.Visible = v; btnPlaceFlip.Visible = v; btnPlaceFlipV.Visible = v; btnPlaceDel.Visible = v; btnPlaceClear.Visible = v; lblPlaceHint.Visible = v; btnPlaceDup.Visible = v; btnPlaceHide.Visible = v; btnPlaceTint.Visible = v; btnPlaceResetTint.Visible = v; btnPlaceLib.Visible = v; }
        void ShowEx(bool v)
        {
            Control[] cs = { chFolder, chDds, chPng, lblFolder, txtFolder, lblDdsFmt, lblBlkName, lblInnerName, cbDds, btnUserSkins, btnViewShot, btnExportZip, btnExportBlkOnly, btnSaveProj, btnLoadProj, lblSlotExport, btnSlotPick, btnSlotAll, btnSlotMain, txtBlkName, txtInnerName, cbExpMip, cbExpSize, cbExpBleed, btnExpSeam, btnExpNormal, rowExpNormalStr };
            foreach (Control c in cs) c.Visible = v;
            foreach (Control c in drawerCard.Controls) if (c.Name == "ex2") c.Visible = v;
            foreach (Control c in drawerCard.Controls) if (c is Label && (c.Text.StartsWith("载具内部名") || c.Text.StartsWith("BLK 内名称"))) c.Visible = v;
        }
        void ShowSt(bool v)
        {
            Control[] cs = { lblSetInfo, btnCycleBg2, btnShortcuts2, btnAbout2, btnAutoSave, btnRestoreAuto, btnAgent, btnLight2, btnRightLock, btnAutoDiscard, btnPickAuto, btnRing, btnGridSet, rowAutoRot, btnPenPressure, cbPenCurve, rowPenMin, btnPenAlpha, btnPenEraser, btnPenReject, listHistory };
            foreach (Control c in cs) { if (c != null) c.Visible = v; }
        }

        // ---------------- 生命周期 ----------------
        void OnShownForm(object sender, EventArgs e)
        {
            if (!startupDone) { startupDone = true; if (!fullscreen) ToggleFullscreen(); }
            LayoutUi();
            if (ctx == IntPtr.Zero)
            {
                ctx = Wt.wt_create_window(vpHost.Handle, 0, 0, Math.Max(10, vpHost.Width), Math.Max(10, vpHost.Height));
                if (ctx == IntPtr.Zero)
                {
                    MessageBox.Show(this, "原生内核 wtcore.dll 初始化失败，请确认 wtcore.dll 与 涂装工坊.exe 在同一目录。", "涂装工坊", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                vpHwnd = Wt.wt_get_hwnd(ctx);
                board.SetCtx(ctx);
                Wt.wt_set_color(ctx, color.R, color.G, color.B);
                Wt.wt_set_bg_mode(ctx, bgMode);
                btnCycleBg2.Text = BgLabel();
                Wt.wt_set_grid(ctx, gridShow ? 1 : 0);
                Wt.wt_set_light_mode(ctx, savedLightMode);
                Wt.wt_set_shared_paint(ctx, sharedPaintOn ? 1 : 0);
                { string[] ln = { "默认", "全方位补光", "侧向主光" }; btnLight2.Text = "光照模式：" + ln[savedLightMode]; btnLight2.On = savedLightMode != 0; btnLight2.Invalidate(); }
                btnRightLock.Text = lockRightMenu ? "右键菜单锁：开" : "右键菜单锁：关"; btnRightLock.On = lockRightMenu; btnRightLock.Invalidate();
                PushDynamics(); PushExportOptions(); PushPenOptions();
                Wt.wt_set_pick_auto_back(ctx, pickAutoBack ? 1 : 0);
                Wt.wt_set_show_brush_ring(ctx, showBrushRing ? 1 : 0);
                SyncSettingLabels(); SyncExportChoiceLabels();
                PushBrush();
                SelectTool(0, true);
                RefreshAfterModelChange();
            }
            if (!string.IsNullOrEmpty(autoOpen))
            {
                var t = new Timer { Interval = 800 };
                t.Tick += (s, e) =>
                {
                    t.Stop();
                    if (File.Exists(autoOpen)) LoadModel(autoOpen);
                    if (Environment.GetEnvironmentVariable("WT_AUTO_THEME") == "1") ToggleTheme();
                    if (Environment.GetEnvironmentVariable("WT_AUTO_SHARED") == "1") { SwitchView(true); ToggleSharedView(); }
                    if (Environment.GetEnvironmentVariable("WT_AUTO_STICKER") == "1") EnterStickerMode();
                    if (!string.IsNullOrEmpty(autoLog)) { try { File.WriteAllText(autoLog, "loaded=" + modelName + " slots=" + Wt.wt_slot_count(ctx)); } catch { } }
                    if (!string.IsNullOrEmpty(autoShot))
                    {
                        var t2 = new Timer { Interval = 1600 };
                        t2.Tick += (s2, e2) => { t2.Stop(); try { Wt.wt_save_png(ctx, autoShot); } catch { } Close(); };
                        t2.Start();
                    }
                };
                t.Start();
            }
            if (!string.IsNullOrEmpty(autoSelfTest)) StartSelfTest();
            try { if (Environment.GetEnvironmentVariable("WT_NO_AGENT") != "1") StartAgent(); } catch { }
        }

        void StartSelfTest()
        {
            var t = new Timer { Interval = 800 };
            int phase = 0;
            StringBuilder log = new StringBuilder();
            string testDir = Path.Combine(Path.GetTempPath(), "wt2_selftest");
            t.Tick += (s, e) =>
            {
                try
                {
                    phase++;
                    if (phase == 1)
                    {
                        string glb = Path.Combine(exeDir, "模型", "cn_su_100_1945.glb");
                        log.AppendLine("load=" + LoadModel(glb));
                        log.AppendLine("slots=" + Wt.wt_slot_count(ctx) + " layers=" + Wt.wt_layer_count(ctx));
                    }
                    else if (phase == 2)
                    {
                        int ok = Wt.wt_test_paint_stroke(ctx, 0.4f, 0.4f, 0.6f, 0.6f);
                        log.AppendLine("paint=" + ok + " undo=" + Wt.wt_can_undo(ctx));
                        Wt.wt_render(ctx);
                        if (!string.IsNullOrEmpty(autoShot)) Wt.wt_save_png(ctx, autoShot);
                    }
                    else if (phase == 3)
                    {
                        int ok = Wt.wt_effect(ctx, 0, 0.6f);
                        log.AppendLine("effect_dirt=" + ok + " layers=" + Wt.wt_layer_count(ctx));
                        int ok2 = Wt.wt_effect(ctx, 1, 0.5f);
                        log.AppendLine("effect_rust=" + ok2);
                        Wt.wt_render(ctx);
                        RefreshLayers(true);
                        if (!string.IsNullOrEmpty(autoShot)) Wt.wt_save_png(ctx, autoShot.Replace(".png", "_fx1.png"));
                    }
                    else if (phase == 4)
                    {
                        int ok3 = Wt.wt_effect(ctx, 2, 0.6f);
                        int ok4 = Wt.wt_effect(ctx, 3, 0.6f);
                        log.AppendLine("effect_scratch=" + ok3 + " effect_rain=" + ok4);
                        int n = Wt.wt_layer_duplicate(ctx);
                        Wt.wt_layer_flip(ctx, 0);
                        log.AppendLine("dup=" + n + " layers=" + Wt.wt_layer_count(ctx));
                        int w = 0, h = 0;
                        Wt.wt_grab_slot_bgra(ctx, 0, null, 0, out w, out h);
                        byte[] tmp = new byte[Math.Max(1, w * h * 4)];
                        int g = Wt.wt_grab_slot_bgra(ctx, 0, tmp, tmp.Length, out w, out h);
                        log.AppendLine("grab=" + g + " " + w + "x" + h);
                        if (!string.IsNullOrEmpty(autoShot)) { Wt.wt_render(ctx); Wt.wt_save_png(ctx, autoShot.Replace(".png", "_fx.png")); }
                    }
                    else if (phase == 5)
                    {
                        Directory.CreateDirectory(testDir);
                        StringBuilder od = new StringBuilder(512);
                        int files = 0;
                        string root = Path.Combine(testDir, "out");
                        Directory.CreateDirectory(root);
                        int ex = Wt.wt_export_folder(ctx, "selftest_skin", root, od, 512, out files);
                        log.AppendLine("export=" + ex + " files=" + files + " dir=" + od.ToString());
                        if (ex != 0 && Directory.Exists(od.ToString()))
                        {
                            string[] fs = Directory.GetFiles(od.ToString());
                            string dds = Array.Find(fs, x => x.EndsWith(".dds"));
                            log.AppendLine("files=" + string.Join(",", Array.ConvertAll(fs, p => Path.GetFileName(p))) + " ddsBytes=" + (dds != null ? new FileInfo(dds).Length : 0));
                        }
                        Wt.wt_undo(ctx);
                        log.AppendLine("undo_after=" + Wt.wt_can_undo(ctx));
                    }
                    else if (phase == 6)
                    {
                        int la = Wt.wt_layer_add(ctx);
                        Wt.wt_test_paint_stroke(ctx, 0.3f, 0.3f, 0.5f, 0.5f);
                        Wt.wt_layer_set_blend(ctx, la, 1);
                        int bl = Wt.wt_layer_get_blend(ctx, la);
                        Wt.wt_layer_set_alpha_lock(ctx, la, 1);
                        int al = Wt.wt_layer_get_alpha_lock(ctx, la);
                        Wt.wt_layer_set_solo(ctx, la);
                        int so = Wt.wt_layer_get_solo(ctx);
                        Wt.wt_layer_set_solo(ctx, la);
                        int mv = Wt.wt_layer_move(ctx, la, -1);
                        int blur = Wt.wt_layer_blur(ctx, 3f);
                        int uc = Wt.wt_undo_count(ctx);
                        int act = Wt.wt_layer_active(ctx);
                        int mrg = Wt.wt_layer_merge_down(ctx, act);
                        int clr = 0; if (act >= 1) { Wt.wt_layer_clear(ctx, act); clr = 1; }
                        Wt.wt_set_view(ctx, 6); Wt.wt_set_view(ctx, 7); Wt.wt_orbit(ctx, 0.08f, 0f);
                        int w0 = 0, h0 = 0;
                        Wt.wt_grab_slot_bgra(ctx, 0, null, 0, out w0, out h0);
                        byte[] tmpI = new byte[Math.Max(1, w0 * h0 * 4)];
                        int gi = Wt.wt_grab_slot_bgra(ctx, 0, tmpI, tmpI.Length, out w0, out h0);
                        int imp = gi != 0 ? Wt.wt_import_slot_bgra(ctx, 0, w0, h0, tmpI) : 0;
                        log.AppendLine("v3 blend=" + bl + " alock=" + al + " solo=" + so + " move=" + mv + " blur=" + blur + " undo=" + uc + " merge=" + mrg + " clear=" + clr + " import=" + imp + " layers=" + Wt.wt_layer_count(ctx));
                        Wt.wt_render(ctx);
                    }
                    else if (phase == 7)
                    {
                        // v4：选区 / 蒙版 / 笔刷动态 / 贴花染色翻转
                        try
                        {
                            int la = Wt.wt_layer_add(ctx);
                            Wt.wt_slot_select(ctx, 0);
                            int selSet = Wt.wt_sel_set_rect(ctx, 0.1f, 0.1f, 0.5f, 0.5f);
                            int selHas = Wt.wt_sel_has(ctx);
                            int mk = Wt.wt_layer_mask_from_sel(ctx, Math.Max(1, Wt.wt_layer_active(ctx)));
                            int mh = Wt.wt_layer_mask_has(ctx, Math.Max(1, Wt.wt_layer_active(ctx)));
                            Wt.wt_layer_mask_enabled(ctx, Math.Max(1, Wt.wt_layer_active(ctx)), 1);
                            int me = Wt.wt_layer_mask_get_enabled(ctx, Math.Max(1, Wt.wt_layer_active(ctx)));
                            Wt.wt_layer_mask_invert(ctx, Math.Max(1, Wt.wt_layer_active(ctx)));
                            Wt.wt_set_brush_shape(ctx, 2); Wt.wt_set_brush_spacing(ctx, 25f); Wt.wt_set_continuous(ctx, 1);
                            Wt.wt_decal_set_flip(ctx, 1, 1); Wt.wt_decal_set_tint(ctx, 1, 255, 60, 20);
                            Wt.wt_fill_active(ctx);
                            Wt.wt_layer_mask_delete(ctx, Math.Max(1, Wt.wt_layer_active(ctx)));
                            int mh2 = Wt.wt_layer_mask_has(ctx, Math.Max(1, Wt.wt_layer_active(ctx)));
                            Wt.wt_sel_clear(ctx);
                            int selClr = Wt.wt_sel_has(ctx);
                            Wt.wt_render(ctx);
                            log.AppendLine("v4 sel=" + selSet + "/" + selHas + "/" + selClr + " mask=" + mk + "/" + mh + "/" + me + "/" + mh2 + " layer=" + la);
                        }
                        catch (Exception ex4) { log.AppendLine("v4 EX " + ex4.Message); }
                        // glTF 直读测试：把示例 GLB 拆成 .gltf + 外部 .bin 再载入
                        try
                        {
                            string glbSrc = Path.Combine(exeDir, "模型", "cn_su_100_1945.glb");
                            if (File.Exists(glbSrc))
                            {
                                byte[] gb = File.ReadAllBytes(glbSrc);
                                int jlen = BitConverter.ToInt32(gb, 12), jtype = BitConverter.ToInt32(gb, 16);
                                int blen = BitConverter.ToInt32(gb, 20 + jlen), btype = BitConverter.ToInt32(gb, 24 + jlen);
                                string js = Encoding.UTF8.GetString(gb, 20, jlen);
                                byte[] bin = new byte[blen]; Buffer.BlockCopy(gb, 20 + jlen + 8, bin, 0, blen);
                                string gd = Path.Combine(Path.GetTempPath(), "wt_gltf_test"); Directory.CreateDirectory(gd);
                                js = Regex.Replace(js, "\"buffers\"\\s*:\\s*\\[\\s*\\{[^}]*\\}", "\"buffers\":[{\"byteLength\":" + blen + ",\"uri\":\"sample.bin\"}");
                                // 另存一张外部 PNG 贴图，验证 images[].uri 外部文件读取
                                string png = Path.Combine(gd, "ext_tex.png");
                                string gltfPath = Path.Combine(gd, "sample.gltf");
                                File.WriteAllBytes(Path.Combine(gd, "sample.bin"), bin);
                                File.WriteAllText(gltfPath, js, new UTF8Encoding(false));
                                int okG = Wt.wt_load_glb(ctx, gltfPath);
                                log.AppendLine("gltf load=" + okG + " slots=" + Wt.wt_slot_count(ctx) + " err=" + (okG == 0 ? Wt.LastError() : ""));
                            }
                        }
                        catch (Exception exg) { log.AppendLine("gltf EX " + exg.Message); }
                    }
                    else if (phase == 8)
                    {
                        // v5：模糊笔刷 / 区块 / 选择工具 / 对称三模式 / 共用区可画 / 光照模式 / 噪点条纹贴花笔尖 / 刻蚀着色 / 导出槽位过滤
                        try
                        {
                            int nSlots = Wt.wt_slot_count(ctx);
                            Wt.wt_slot_select(ctx, 0);
                            Wt.wt_set_color(ctx, 230, 40, 40);
                            Wt.wt_set_brush_shape(ctx, 0);
                            Wt.wt_set_tool(ctx, 0);
                            Wt.wt_test_paint_stroke(ctx, 0.3f, 0.3f, 0.5f, 0.5f);
                            Wt.wt_set_tool(ctx, 7);
                            int blurOk = Wt.wt_test_paint_stroke(ctx, 0.3f, 0.3f, 0.4f, 0.4f);
                            Wt.wt_set_brush_shape(ctx, 2); int noiseOk = Wt.wt_test_paint_stroke(ctx, 0.4f, 0.4f, 0.55f, 0.45f);
                            Wt.wt_set_brush_shape(ctx, 3); int stripeOk = Wt.wt_test_paint_stroke(ctx, 0.3f, 0.55f, 0.5f, 0.55f);
                            string png0 = null;
                            try { png0 = EnsurePresetDecal(0); } catch { }
                            int tipOk = 0;
                            if (png0 != null && File.Exists(png0) && Wt.wt_decal_load(ctx, png0) != 0)
                            {
                                Wt.wt_set_tool(ctx, 0); Wt.wt_set_brush_shape(ctx, 4);
                                tipOk = Wt.wt_test_paint_stroke(ctx, 0.55f, 0.3f, 0.65f, 0.35f);
                            }
                            Wt.wt_set_brush_shape(ctx, 0);
                            Wt.wt_set_tool(ctx, 8); int rc0 = Wt.wt_region_count(ctx); int rf0 = Wt.wt_region_fill(ctx); Wt.wt_region_clear(ctx);
                            Wt.wt_set_tool(ctx, 9);
                            Wt.wt_set_symmetry_ex(ctx, 7); int sy1 = Wt.wt_get_symmetry_ex(ctx);
                            Wt.wt_set_symmetry_ex(ctx, 0); int sy0 = Wt.wt_get_symmetry_ex(ctx);
                            Wt.wt_set_shared_paint(ctx, 0); int sp0 = Wt.wt_get_shared_paint(ctx);
                            Wt.wt_set_shared_paint(ctx, 1); int sp1 = Wt.wt_get_shared_paint(ctx);
                            Wt.wt_set_light_mode(ctx, 1); int lm1 = Wt.wt_get_light_mode(ctx);
                            Wt.wt_set_light_mode(ctx, 2); int lm2 = Wt.wt_get_light_mode(ctx);
                            Wt.wt_set_light_mode(ctx, 0); int lm0 = Wt.wt_get_light_mode(ctx);
                            Wt.wt_set_etch_color(ctx, 1); int ec1 = Wt.wt_get_etch_color(ctx);
                            Wt.wt_set_etch_color(ctx, 0); int ec0 = Wt.wt_get_etch_color(ctx);
                            Wt.wt_set_tool(ctx, 0);
                            int fok = 0, fokAll = 0;
                            if (nSlots > 1)
                            {
                                Wt.wt_slot_select(ctx, 1);
                                Wt.wt_test_paint_stroke(ctx, 0.3f, 0.3f, 0.5f, 0.5f);
                                Wt.wt_slot_select(ctx, 0);
                                string r2 = Path.Combine(testDir, "v5out"); Directory.CreateDirectory(r2);
                                Wt.wt_set_export_filter(ctx, new int[] { 0 }, 1);
                                StringBuilder od2 = new StringBuilder(512); int fc = 0;
                                fok = Wt.wt_export_folder(ctx, "v5_one", r2, od2, 512, out fc);
                                int ddsOne = 0; if (fok != 0 && Directory.Exists(od2.ToString())) foreach (string df in Directory.GetFiles(od2.ToString(), "*.dds", SearchOption.AllDirectories)) ddsOne++;
                                Wt.wt_set_export_filter(ctx, new int[0], 0);
                                StringBuilder od3 = new StringBuilder(512); int fc3 = 0;
                                fokAll = Wt.wt_export_folder(ctx, "v5_all", r2, od3, 512, out fc3);
                                int ddsAll = 0; if (fokAll != 0 && Directory.Exists(od3.ToString())) foreach (string df in Directory.GetFiles(od3.ToString(), "*.dds", SearchOption.AllDirectories)) ddsAll++;
                                log.AppendLine("v5 filter one=" + fok + " dds=" + ddsOne + " all=" + fokAll + " dds=" + ddsAll + " slots=" + nSlots);
                            }
                            Wt.wt_render(ctx);
                            log.AppendLine("v5 blur=" + blurOk + " noise=" + noiseOk + " stripe=" + stripeOk + " tip=" + tipOk + " region=" + rc0 + "/" + rf0 + " sym=" + sy1 + "/" + sy0 + " shared=" + sp0 + "/" + sp1 + " light=" + lm1 + lm2 + lm0 + " etchColor=" + ec1 + "/" + ec0 + " shapes=" + Wt.wt_get_brush_shape(ctx));
                        }
                        catch (Exception ex5) { log.AppendLine("v5 EX " + ex5.Message); }
                    }
                    else if (phase == 9)
                    {
                        try
                        {
                            Wt.wt_slot_select(ctx, 0);
                            int total = 0, shared = 0, cov = 0, excl = 0; double tex = 1, area = 1;
                            int st = Wt.wt_shared_stats(ctx, out total, out shared, out cov, out excl, out tex, out area);
                            int sx = Math.Max(1, vpHost.Width / 2), sy = Math.Max(1, vpHost.Height / 2);
                            Wt.wt_set_tool(ctx, 8);
                            int rclick = Wt.wt_region_click(ctx, sx, sy, 0);
                            int rfill = Wt.wt_region_fill(ctx);
                            Wt.wt_region_clear(ctx);
                            // v17：喷枪模式（先用屏幕拾取拿一个模型上的 UV，避免打到空白 UV 区）
                            float au, av; int aslot = 0;
                            int apick = Wt.wt_test_pick(ctx, sx, sy + Math.Max(1, vpHost.Height / 8), out au, out av, out aslot);
                            if (apick != 0) Wt.wt_slot_select(ctx, aslot);
                            Wt.wt_layer_add(ctx);
                            Wt.wt_set_tool(ctx, 0); Wt.wt_set_airbrush(ctx, 1);
                            int airGet = Wt.wt_get_airbrush(ctx);
                            Wt.wt_set_brush(ctx, 90f, 0.7f, 1.0f); Wt.wt_set_color(ctx, 255, 40, 40);
                            int airStroke = apick != 0 ? Wt.wt_test_paint_stroke(ctx, au, av, Math.Min(0.99f, au + 0.06f), av) : -1;
                            Wt.wt_render(ctx);
                            if (!string.IsNullOrEmpty(autoShot)) Wt.wt_save_png(ctx, autoShot.Replace(".png", "_air.png"));
                            Wt.wt_set_airbrush(ctx, 0); int airGet0 = Wt.wt_get_airbrush(ctx);
                            Wt.wt_set_tool(ctx, 8); // REGION
                            int rp0 = Wt.wt_region_paint(ctx, sx, sy, 0);
                            int rp1 = Wt.wt_region_paint(ctx, sx + 30, sy, 1);
                            Wt.wt_render(ctx);
                            if (!string.IsNullOrEmpty(autoShot)) Wt.wt_save_png(ctx, autoShot.Replace(".png", "_region.png"));
                            int rp2 = Wt.wt_region_paint(ctx, sx, sy, 2);
                            int rp3 = Wt.wt_region_paint(ctx, sx, sy, 2);
                            Wt.wt_region_clear(ctx);
                            Wt.wt_set_tool(ctx, 0);
                            // v18：预设贴花库 45 项 / 自定义文字 / 贴花选框手柄
                            int presetN = PresetLibrary.Defs.Count, presetOk = 0;
                            for (int pi = 0; pi < presetN; ++pi)
                            {
                                string pp = PresetLibrary.Ensure(pi);
                                if (string.IsNullOrEmpty(pp) || !File.Exists(pp)) continue;
                                try
                                {
                                    using (Bitmap pb = new Bitmap(pp))
                                    {
                                        int nz = 0;
                                        for (int yy = 0; yy < pb.Height; yy += 4) for (int xx = 0; xx < pb.Width; xx += 4) if (pb.GetPixel(xx, yy).A > 8) nz++;
                                        if (nz > 16) presetOk++;
                                    }
                                }
                                catch { }
                            }
                            string cpng = PresetLibrary.EnsureCustom("测试 8", Color.White);
                            int customOk = (!string.IsNullOrEmpty(cpng) && File.Exists(cpng)) ? 1 : 0;
                            int geom0 = 0, cornerOk = 0, rotOk = 0; float dw = 0, drot = 0;
                            try
                            {
                                int tx = sx, ty = sy; float du, dv; int dslot = 0;
                                int dhit = Wt.wt_test_pick(ctx, tx, ty, out du, out dv, out dslot);
                                if (dhit == 0) { ty = sy + Math.Max(1, vpHost.Height / 10); dhit = Wt.wt_test_pick(ctx, tx, ty, out du, out dv, out dslot); }
                                string starPng = PresetLibrary.Ensure(0);
                                if (dhit != 0 && Wt.wt_decal_load(ctx, starPng) != 0)
                                {
                                    Wt.wt_slot_select(ctx, dslot);
                                    Wt.wt_set_brush(ctx, 46f, 0.7f, 1f);
                                    Wt.wt_set_tool(ctx, 5); // DECAL
                                    Wt.wt_test_decal_click(ctx, tx, ty);
                                    Wt.wt_set_tool(ctx, 9); // SELECT
                                    float[] g0 = new float[10];
                                    geom0 = Wt.wt_decal_overlay_geom(ctx, g0);
                                    if (geom0 != 0)
                                    {
                                        Wt.wt_render(ctx);
                                        if (!string.IsNullOrEmpty(autoShot)) Wt.wt_save_png(ctx, autoShot.Replace(".png", "_handle.png"));
                                        int selIdx = Wt.wt_decal_place_selected(ctx);
                                        float u0, v0, w0, r0, o0; int fl0, sl0;
                                        if (selIdx >= 0 && Wt.wt_decal_place_get(ctx, selIdx, out u0, out v0, out w0, out r0, out o0, out fl0, out sl0) != 0)
                                        {
                                            cornerOk = Wt.wt_test_decal_handle_drag(ctx, 2, 45, 25); // 拖右上角放大
                                            float u1, v1, w1, r1, o1; int fl1, sl1;
                                            Wt.wt_decal_place_get(ctx, selIdx, out u1, out v1, out w1, out r1, out o1, out fl1, out sl1);
                                            dw = w1 - w0;
                                            rotOk = Wt.wt_test_decal_handle_drag(ctx, 5, 50, -15); // 拖旋转圆点
                                            Wt.wt_decal_place_get(ctx, selIdx, out u1, out v1, out w1, out r1, out o1, out fl1, out sl1);
                                            drot = r1 - r0;
                                            Wt.wt_render(ctx);
                                            if (!string.IsNullOrEmpty(autoShot)) Wt.wt_save_png(ctx, autoShot.Replace(".png", "_handle_after.png"));
                                        }
                                    }
                                }
                            }
                            catch (Exception ex18) { log.AppendLine("v18 EX " + ex18.Message); }
                            log.AppendLine("v18 presets=" + presetOk + "/" + presetN + " custom=" + customOk + " geom=" + geom0 + " corner=" + cornerOk + " dw=" + dw.ToString("0.#") + " rot=" + rotOk + " drot=" + drot.ToString("0.#"));
                            // v19：区块工具炮管选面（默认视图扫炮管区域）+ 新网格/选区视觉截图
                            int barrelHit = 0, barrelSlot = -1, barrelFaces = 0, barrelOther = 0, barrelFill = 0;
                            try
                            {
                                Wt.wt_set_view(ctx, 0); Wt.wt_fit_view(ctx);
                                Wt.wt_slot_select(ctx, 0); Wt.wt_set_tool(ctx, 8);
                                Wt.wt_region_clear(ctx);
                                int vw = Math.Max(10, vpHost.Width), vh = Math.Max(10, vpHost.Height);
                                for (int yi = 0; yi <= 8 && barrelHit == 0; ++yi)
                                {
                                    int py = (int)(vh * (0.40f + yi * 0.025f));
                                    for (int xi = 0; xi <= 10 && barrelHit == 0; ++xi)
                                    {
                                        int px = (int)(vw * (0.72f + xi * 0.025f));
                                        int c0 = Wt.wt_region_paint(ctx, px, py, 0);
                                        if (c0 <= 0) continue;
                                        int a2, af2, of3; int[] os2 = new int[16]; int[] ofs2 = new int[16];
                                        int no2 = Wt.wt_region_slot_stats(ctx, out a2, out af2, out of3, os2, ofs2, 16);
                                        if (no2 > 0 && of3 > 0) { barrelHit = c0; barrelSlot = os2[0]; barrelFaces = ofs2[0]; barrelOther = of3; }
                                    }
                                }
                                if (barrelHit > 0)
                                {
                                    Wt.wt_render(ctx);
                                    if (!string.IsNullOrEmpty(autoShot)) Wt.wt_save_png(ctx, autoShot.Replace(".png", "_regionbar.png"));
                                    try
                                    {
                                        SelectTool(9, true); LayoutUi(); lastRegionSig = ""; UpdateRegionBar(true); Application.DoEvents();
                                        log.AppendLine("v19 ui bar=" + (regionBar.Visible ? 1 : 0) + " bounds=" + regionBar.Bounds.Width + "x" + regionBar.Bounds.Height + " count=" + regionBarCount.Text + " hint=" + regionBarHint.Text);
                                        using (Bitmap ub = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height)))
                                        {
                                            DrawToBitmap(ub, new Rectangle(0, 0, ub.Width, ub.Height));
                                            ub.Save(autoShot.Replace(".png", "_regionui.png"));
                                        }
                                    }
                                    catch (Exception exUi) { log.AppendLine("v19 ui EX " + exUi.Message); }
                                    if (barrelSlot >= 0) { Wt.wt_slot_select(ctx, barrelSlot); barrelFill = Wt.wt_region_fill(ctx); }
                                }
                                Wt.wt_region_clear(ctx);
                                Wt.wt_slot_select(ctx, 0);
                                Wt.wt_set_tool(ctx, 0);
                            }
                            catch (Exception ex19) { log.AppendLine("v19 EX " + ex19.Message); }
                            log.AppendLine("v19 barrelHit=" + barrelHit + " slot=" + barrelSlot + " faces=" + barrelFaces + " other=" + barrelOther + " fill=" + barrelFill);
                            try
                            {
                                LayoutUi(); Application.DoEvents();
                                string hb0 = mbHint.Text;
                                string vBefore = mbSharedView.Text; bool vEn = mbSharedView.Enabled;
                                int sv0 = Wt.wt_get_shared_view(ctx);
                                ToggleSharedView(); Application.DoEvents();
                                int sv1 = Wt.wt_get_shared_view(ctx); string vAfter = mbSharedView.Text; bool vOn = mbSharedView.On;
                                ToggleSharedView(); Application.DoEvents();
                                int sv2 = Wt.wt_get_shared_view(ctx); string vBack = mbSharedView.Text;
                                bool sp0 = sharedPaintOn; ToggleSharedPaint(); Application.DoEvents();
                                int sp1 = Wt.wt_get_shared_paint(ctx); string spTxt = mbSharedPaint.Text; bool spOn = mbSharedPaint.On;
                                ToggleSharedPaint(); Application.DoEvents();
                                int sp2 = Wt.wt_get_shared_paint(ctx); string spBack = mbSharedPaint.Text;
                                int wf0 = Wt.wt_get_wireframe(ctx); ToggleWire(); Application.DoEvents(); int wf1 = Wt.wt_get_wireframe(ctx); bool wOn = mbWire.On; ToggleWire(); Application.DoEvents();
                                string bg0 = mbBg.Text; CycleBg(); string bg1 = mbBg.Text; CycleBg(); CycleBg(); string bgBack = mbBg.Text;
                                SelectTool(6, true); drawer = "decals"; LayoutUi(); Application.DoEvents();
                                int sc0 = Wt.wt_decal_get_scope(ctx);
                                cbDecalScope3.SelectIndex(1); Application.DoEvents();
                                int sc1 = Wt.wt_decal_get_scope(ctx); string scTxt1 = btnDecalScope.Text; int scIdx1 = cbDecalScope3.SelectedIndex;
                                cbDecalScope3.SelectIndex(0); Application.DoEvents();
                                int sc2 = Wt.wt_decal_get_scope(ctx); string scTxt2 = btnDecalScope.Text;
                                log.AppendLine("v20 modebar vis=" + (modeBar.Visible ? 1 : 0) + " bounds=" + modeBar.Bounds.Width + "x" + modeBar.Bounds.Height
                                    + " view=[" + vBefore + "|en=" + (vEn ? 1 : 0) + "|sv=" + sv0 + "->" + vAfter + "|on=" + (vOn ? 1 : 0) + "|sv=" + sv1 + "->" + vBack + "|sv=" + sv2 + "]"
                                    + " paint=[sp0=" + (sp0 ? 1 : 0) + "->" + spTxt + "|on=" + (spOn ? 1 : 0) + "|k=" + sp1 + "->" + spBack + "|k=" + sp2 + "]"
                                    + " wire=[" + wf0 + "->" + wf1 + "|on=" + (wOn ? 1 : 0) + "] bg=[" + bg0 + "->" + bg1 + "->" + bgBack + "]"
                                    + " stat=[" + mbStat.Text + "] hint=" + (hb0.Length > 0 ? Math.Min(60, hb0.Length) + "chars" : "empty"));
                                log.AppendLine("v20 scope picker=[" + sc0 + "->" + sc1 + "|" + scTxt1 + "|idx=" + scIdx1 + "->" + sc2 + "|" + scTxt2 + "] leftSharedHidden=" + (!btnSharedView.Visible && !btnSharedPaint.Visible && !lblSharedStats.Visible ? 1 : 0));
                                SelectTool(0, true);
                            }
                            catch (Exception ex20) { log.AppendLine("v20 EX " + ex20.Message); }
                            // 共用区显示截图（放在最后，避免绿色填充干扰）
                            Wt.wt_set_shared_view(ctx, 1);
                            Wt.wt_set_color(ctx, 20, 200, 90);
                            int ff = Wt.wt_flood_fill(ctx, sx, sy, 18.0f / 255.0f);
                            Wt.wt_render(ctx);
                            if (!string.IsNullOrEmpty(autoShot)) Wt.wt_save_png(ctx, autoShot.Replace(".png", "_shared.png"));
                            Wt.wt_set_shared_view(ctx, 0);
                            int la7 = Math.Max(1, Wt.wt_layer_active(ctx));
                            Wt.wt_layer_set_blend(ctx, la7, 11);
                            int bl11 = Wt.wt_layer_get_blend(ctx, la7);
                            Wt.wt_layer_set_blend(ctx, la7, 0);
                            Wt.wt_render(ctx);
                            log.AppendLine("v7 shared=" + st + " total=" + total + " sharedFaces=" + shared + " cov=" + cov + " excl=" + excl + " texSafe=" + tex.ToString("0.###") + " areaSafe=" + area.ToString("0.###"));
                            log.AppendLine("v7 regionClick=" + rclick + " regionFill=" + rfill + " flood=" + ff + " blend11=" + bl11);
                            log.AppendLine("v17 air=" + airGet + "/" + airGet0 + " airPick=" + apick + " airStroke=" + airStroke + " regionPaint=" + rp0 + "/" + rp1 + "/" + rp2 + "/" + rp3);
                        }
                        catch (Exception ex7) { log.AppendLine("v7 EX " + ex7.Message); }
                        t.Stop();
                        log.AppendLine("DONE");
                        try { File.WriteAllText(autoSelfTest, log.ToString(), Encoding.UTF8); } catch { }
                        Close();
                    }
                }
                catch (Exception ex) { log.AppendLine("EX " + ex); try { File.WriteAllText(autoSelfTest, log.ToString(), Encoding.UTF8); } catch { } t.Stop(); Close(); }
            };
            t.Start();
        }

        void PollTick()
        {
            if (ctx == IntPtr.Zero) return;
            bool has = HasModel();
            if (has)
            {
                // v6：点击模型落字/落图（内核记录每次点击的 UV 与所在槽位）
                float cku, ckv; int ckslot, ckseq;
                if (Wt.wt_get_last_click(ctx, out cku, out ckv, out ckslot, out ckseq) != 0 && ckseq != lastClickSeq)
                {
                    lastClickSeq = ckseq;
                    if (pendingEtchMask != null && curTool == 7)
                    {
                        SelectSlot(ckslot);
                        int okE = Wt.wt_etch_mask(ctx, pendingMw, pendingMh, pendingEtchMask, cku, ckv, pendingEtchW, pendingEtchRot, pendingEtchDepth);
                        string what = pendingEtchLabel;
                        pendingEtchMask = null; pendingEtchLabel = "";
                        if (okE != 0)
                        {
                            Wt.wt_render(ctx); RefreshLayers(true); SyncUndo();
                            if (view2D || board.Visible) board.Reload();
                            txtCanvasStatus.Set("已在点击位置完成" + what + "（Ctrl+Z 撤销）");
                        }
                        else Info(what + "失败：" + Wt.LastError());
                    }
                }
                if (listPlace != null && drawer == "decals")
                {
                    int pc = Wt.wt_decal_place_count(ctx); if (pc != lastPlaceCount) RefreshPlaces();
                    int selK = Wt.wt_decal_place_selected(ctx);
                    if (selK >= 0 && selK != selPlace && selK < listPlace.Items.Count && !loadingPlace)
                    {
                        loadingPlace = true; listPlace.SelectedIndex = selK; selPlace = selK; loadingPlace = false;
                        LoadPlaceToSliders();
                    }
                }
                bool cu = Wt.wt_can_undo(ctx) != 0, cr = Wt.wt_can_redo(ctx) != 0;
                if (btnUndoRail.Enabled != cu) btnUndoRail.Enabled = cu;
                if (btnRedoRail.Enabled != cr) btnRedoRail.Enabled = cr;
                if (btnUndo3D.Enabled != cu) btnUndo3D.Enabled = cu;
                if (btnRedo3D.Enabled != cr) btnRedo3D.Enabled = cr;
                txtFootR.Set("原生内核 2.0 · 本地处理");
                if (!loading)
                {
                    int ka = Wt.wt_slot_active(ctx);
                    if (cbSlot != null && cbSlot.SelectedIndex != ka && ka >= 0) SyncSlots();
                    string sig = BuildLayerSig();
                    if (sig != layerSig) { RefreshLayers(false); SyncLayerProps(); if (view2D || dualView) board.Reload(); }
                    if (curTool == 9) UpdateRegionBar();
                }
            }
            else txtFootR.Set("原生内核 2.0 · 本地处理");
        }

        string BuildLayerSig()
        {
            if (ctx == IntPtr.Zero) return "";
            int n = Wt.wt_layer_count(ctx);
            StringBuilder sb = new StringBuilder();
            sb.Append(Wt.wt_slot_active(ctx)).Append(':').Append(n).Append(':').Append(Wt.wt_layer_active(ctx));
            for (int i = 0; i < n; ++i) sb.Append(Wt.wt_layer_painted(ctx, i) != 0 ? 'P' : '0').Append(Wt.wt_layer_visible(ctx, i) != 0 ? 'V' : 'h').Append((int)(Wt.wt_layer_opacity(ctx, i) * 100)).Append(',');
            return sb.ToString();
        }

        void RefreshAfterModelChange()
        {
            bool has = HasModel();
            if (has)
            {
                secModelOpen = false;
                secBrushOpen = true;
                txtCanvasStatus.Set("已载入模型 · " + modelName + " · " + Wt.wt_slot_count(ctx) + " 个可画网格" + (string.IsNullOrEmpty(templateName) ? "" : " · 模板 " + templateName));
                secModel.Mini = Path.GetFileName(modelPath);
                if (drawer == "") drawer = "weather";
            }
            else
            {
                secModelOpen = true;
                txtCanvasStatus.Set("3D 模块已就绪 · 把载具模型拖进来");
                secModel.Mini = "未加载模型";
                drawer = "";
            }
            secModel.Expanded = secModelOpen; secModel.Invalidate();
            secBrush.Expanded = secBrushOpen; secBrush.Invalidate();
            btnBase.On = has && Wt.wt_get_white_mode(ctx) == 0;
            btnWhite.On = has && Wt.wt_get_white_mode(ctx) != 0;
            btnBase.Invalidate(); btnWhite.Invalidate();
            SyncSlots();
            SyncLayerProps();
            RefreshLayers(true);
            UpdateFootInfo();
            SyncDecalLabels();
            if (ctx != IntPtr.Zero) { ClearSlotFilter(); SyncExportSlotLabel(); }
            UpdateSharedStats();
            LayoutUi();
        }

        void UpdateFootInfo()
        {
            if (!HasModel())
            {
                txtFootL.Set("拖入 GLB / glTF 后显示模型信息 · 只处理你主动选择的文件");
                return;
            }
            int tris, verts; double sx, sy, sz;
            Wt.wt_model_info(ctx, out tris, out verts, out sx, out sy, out sz);
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("{0} · {1:N0} 三角 · {2} 个可画网格", modelName, tris, Wt.wt_slot_count(ctx));
            if (!string.IsNullOrEmpty(templateName)) sb.Append(" · 模板 " + templateName);
            txtFootL.Set(sb.ToString());
        }

        // ---------------- 工具 / 笔刷 ----------------
        void SelectTool(int tool, bool force = false)
        {
            if (tool == 6 && !force && ctx != IntPtr.Zero && Wt.wt_decal_has(ctx) == 0)
            {
                if (!PickDecalFile()) return;
            }
            curTool = Math.Max(0, Math.Min(10, tool));
            if (ctx != IntPtr.Zero) { Wt.wt_set_tool(ctx, UiToKernel[curTool]); Wt.wt_set_airbrush(ctx, curTool == 1 ? 1 : 0); PushDynamics(); }
            for (int i = 0; i < toolBtns.Length; ++i) { toolBtns[i].On = (i == curTool); toolBtns[i].Invalidate(); }
            int kt = UiToKernel[curTool];
            board.tool = kt <= 4 ? kt : 0;
            PushBrush();
            if (HasModel()) secBrush.Mini = ToolNames[curTool];
            LayoutUi();
            if (curTool == 9 && HasModel()) { lastRegionSig = ""; UpdateRegionBar(true); }
        }
        void PushBrush()
        {
            brushSize = (int)Math.Round(rowSize.Value);
            brushHard = (int)Math.Round(rowHard.Value);
            brushOp = (int)Math.Round(rowAlpha.Value);
            for (int i = 0; i < presetBtns.Length; ++i) presetBtns[i].On = false;
            if (curTool == 1 && brushHard == 0) presetBtns[0].On = true;
            else if (brushHard == 100) presetBtns[1].On = true;
            else if (brushHard == 85) presetBtns[2].On = true;
            for (int i = 0; i < presetBtns.Length; ++i) presetBtns[i].Invalidate();
            int[] qs = { 8, 24, 64, 140 };
            for (int i = 0; i < 4; ++i) { sizeBtns[i].On = (brushSize == qs[i]); sizeBtns[i].Invalidate(); }
            if (ctx == IntPtr.Zero) return;
            float hard = (curTool == 1) ? 0f : brushHard / 100f;
            Wt.wt_set_brush(ctx, Math.Max(2f, brushSize), hard, brushOp / 100f);
            Wt.wt_set_airbrush(ctx, curTool == 1 ? 1 : 0);
            if (curTool != 0) markerPreset = false;
            PushDynamics();
        }
        void ApplyPreset(int i)
        {
            if (i == 0) { rowHard.SetValue(0, false); rowAlpha.SetValue(100, false); }
            else if (i == 1) { rowHard.SetValue(100, false); rowAlpha.SetValue(100, false); }
            else { rowHard.SetValue(85, false); rowAlpha.SetValue(75, false); }
            markerPreset = (i == 2);
            rowHard.Invalidate(); rowAlpha.Invalidate();
            PushBrush();
        }
        static bool TryHex(string s, out Color c)
        {
            c = Color.Black;
            if (string.IsNullOrEmpty(s)) return false;
            s = s.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return false;
            try { c = Th.Rgb(Convert.ToInt32(s.Substring(0, 2), 16), Convert.ToInt32(s.Substring(2, 2), 16), Convert.ToInt32(s.Substring(4, 2), 16)); return true; }
            catch { return false; }
        }
        void SetColor(Color c, bool syncBox)
        {
            color = c;
            if (ctx != IntPtr.Zero) Wt.wt_set_color(ctx, c.R, c.G, c.B);
            swatches.Current = c; swatches.Invalidate();
            colorBtn.Invalidate();
            if (regionBar != null) regionBar.Invalidate();
            if (syncBox) { syncingHex = true; hexBox.Text = "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2"); syncingHex = false; }
        }
        void PickColor()
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.Color = color; dlg.FullOpen = true;
                if (dlg.ShowDialog(this) == DialogResult.OK) SetColor(dlg.Color, true);
            }
        }
        void DoUndo()
        {
            if (ctx == IntPtr.Zero) return;
            if (Wt.wt_stroke_active(ctx) != 0) Wt.wt_stroke_end(ctx);
            Wt.wt_undo(ctx); Wt.wt_render(ctx);
            RefreshLayers(true); SyncLayerProps();
            if (view2D) board.Reload();
            SyncUndo();
        }
        void DoRedo()
        {
            if (ctx == IntPtr.Zero) return;
            Wt.wt_redo(ctx); Wt.wt_render(ctx);
            RefreshLayers(true); SyncLayerProps();
            if (view2D) board.Reload();
            SyncUndo();
        }
        void SyncUndo()
        {
            if (ctx == IntPtr.Zero) return;
            bool cu = Wt.wt_can_undo(ctx) != 0, cr = Wt.wt_can_redo(ctx) != 0;
            btnUndoRail.Enabled = cu; btnRedoRail.Enabled = cr; btnUndo3D.Enabled = cu; btnRedo3D.Enabled = cr;
            if (drawer == "settings") SyncHistoryList();
        }
        void ToggleSym() { if (ctx == IntPtr.Zero) return; int on = Wt.wt_get_symmetry(ctx) != 0 ? 0 : 1; Wt.wt_set_symmetry(ctx, on); }
        void ToggleWire() { if (ctx == IntPtr.Zero) return; int on = Wt.wt_get_wireframe(ctx) != 0 ? 0 : 1; Wt.wt_set_wireframe(ctx, on); ModeBarSync(); }
        void ToggleGrid() { if (ctx == IntPtr.Zero) return; int on = Wt.wt_get_grid(ctx) != 0 ? 0 : 1; Wt.wt_set_grid(ctx, on); gridShow = on != 0; SyncSettingLabels(); }
        string BgLabel() { return "视口背景：" + (bgMode == 0 ? "深黑" : bgMode == 1 ? "工业灰" : "浅灰"); }
        void CycleBg()
        {
            if (ctx == IntPtr.Zero) return;
            bgMode = (bgMode + 1) % 3;
            Wt.wt_set_bg_mode(ctx, bgMode); Wt.wt_render(ctx);
            btnCycleBg2.Text = BgLabel();
            ModeBarSync();
        }
        void SetWhite(bool on)
        {
            if (ctx == IntPtr.Zero) return;
            Wt.wt_set_white_mode(ctx, on ? 1 : 0);
            btnBase.On = !on; btnWhite.On = on;
            btnBase.Invalidate(); btnWhite.Invalidate();
        }
        void ClearPaint()
        {
            if (ctx == IntPtr.Zero || string.IsNullOrEmpty(modelPath)) return;
            if (MessageBox.Show(this, "清空当前模型上的全部 3D 涂装（重新载入原模型与原贴图）。继续？", "清空 3D 涂装", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            LoadModel(modelPath);
        }
        void DoView(int preset) { if (ctx != IntPtr.Zero) Wt.wt_set_view(ctx, preset); }
        void OnHud(int i)
        {
            if (ctx == IntPtr.Zero) return;
            switch (i)
            {
                case 0: Wt.wt_set_view(ctx, 1); break;              // 前
                case 1: Wt.wt_set_view(ctx, 5); break;              // 后
                case 2: Wt.wt_set_view(ctx, 3); break;              // 侧
                case 3: Wt.wt_set_view(ctx, 2); break;              // 顶
                case 4: Wt.wt_set_view(ctx, 6); break;              // 底
                case 5: Wt.wt_set_view(ctx, 0); break;              // 透视
                case 6: Wt.wt_fit_view(ctx); break;                 // 聚焦
                case 7: Wt.wt_set_view(ctx, 7); break;              // 座舱
                case 8: ToggleAutoRotate(); break;                  // 旋转
                case 9: autoRotate = false; Wt.wt_set_view(ctx, 0); Wt.wt_fit_view(ctx); break; // 重置
                case 10: ToggleFullscreen(); break;                 // 全屏
            }
        }
        void ToggleAutoRotate() { autoRotate = !autoRotate; }
        void EnterStickerMode()
        {
            if (stickerMode) return;
            stickerMode = true; view2D = false; dualView = false;
            if (ctx != IntPtr.Zero) Wt.wt_set_auto_render(ctx, 1);
            tabSticker.On = true; tabBoard.On = false; tabThree.On = false;
            tabSticker.Invalidate(); tabBoard.Invalidate(); tabThree.Invalidate();
            if (sticker == null) { sticker = new StickerStudio(this); Controls.Add(sticker); }
            sticker.Visible = true;
            int act = 0; try { if (ctx != IntPtr.Zero && Wt.wt_slot_count(ctx) > 0) act = Wt.wt_slot_active(ctx); } catch { }
            sticker.ReloadFromModel(ctx);
            LayoutUi(); sticker.BringToFront();
            string stlog = Environment.GetEnvironmentVariable("WT_STICKER_TEST");
            if (!string.IsNullOrEmpty(stlog)) { try { File.WriteAllText(stlog, sticker.SelfTest()); } catch { } }
        }
        void ExitStickerMode()
        {
            if (!stickerMode) return;
            stickerMode = false;
            tabSticker.On = false; tabSticker.Invalidate();
            if (sticker != null) sticker.Visible = false;
        }
        void SwitchView(bool to2D)
        {
            ExitStickerMode();
            dualView = false;
            selMode = false; board.selMode = false; btnSelRail.On = false; btnSelRail.Invalidate();
            view2D = to2D;
            tabBoard.On = to2D; tabThree.On = !to2D; tabSticker.On = false;
            tabBoard.Invalidate(); tabThree.Invalidate(); tabSticker.Invalidate();
            board.Visible = to2D;
            vpHost.Visible = !to2D;
            if (ctx != IntPtr.Zero) Wt.wt_set_auto_render(ctx, to2D ? 0 : 1); // 2D 贴图落笔期间不用每笔都白重绘 3D
            if (to2D && ctx != IntPtr.Zero)
            {
                int act = Math.Max(0, Wt.wt_slot_active(ctx));
                if (act >= Wt.wt_slot_count(ctx)) act = 0;
                board.slot = act; board.Reload();
                SyncBoardSlotPicker();
            }
            LayoutUi();
            if (ctx != IntPtr.Zero) Wt.wt_render(ctx);
        }
        void ToggleDrawer(int i)
        {
            if (!HasModel()) { Info("先打开一个模型，右侧面板才会出现。"); return; }
            string key = i < 0 ? "" : DrawerKey(i);
            drawer = (drawer == key) ? "" : key;
            txtDrawerTitle.Set(drawer == "weather" ? "旧化 / 战损" : drawer == "decals" ? "贴花" : drawer == "export" ? "导出 / 存档" : "设置");
            if (drawer == "settings") { SyncSettingLabels(); SyncHistoryList(); }
            LayoutUi();
        }

        // ---------------- 模型 ----------------
        void OpenModelDialog()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择载具模型（GLB / glTF）";
                dlg.Filter = "载具模型 (*.glb;*.gltf)|*.glb;*.gltf|GLB (*.glb)|*.glb|glTF (*.gltf)|*.gltf|所有文件 (*.*)|*.*";
                string md = Path.Combine(exeDir, "模型");
                if (Directory.Exists(md)) dlg.InitialDirectory = md;
                if (dlg.ShowDialog(this) == DialogResult.OK) LoadModel(dlg.FileName);
            }
        }
        bool LoadModel(string path)
        {
            if (ctx == IntPtr.Zero || !File.Exists(path)) return false;
            if (Wt.wt_load_glb(ctx, path) == 0)
            {
                MessageBox.Show(this, "模型加载失败：\n" + Wt.LastError(), "涂装工坊", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            modelPath = path; modelName = Path.GetFileNameWithoutExtension(path);
            templateName = ""; templatePath = "";
            string tpl = FindTemplate(modelName);
            if (tpl != null && Wt.wt_load_blk_template(ctx, tpl) != 0) { templatePath = tpl; templateName = Path.GetFileName(tpl); }
            Wt.wt_set_white_mode(ctx, 0);
            pbrCustom = false;
            if (rowRough != null)
            {
                syncingPbr = true;
                rowRough.SetValue(55, false); rowMetal.SetValue(25, false);
                syncingPbr = false;
            }
            Wt.wt_set_pbr(ctx, -1f, 0f);
            if (secMat != null) { secMat.Mini = "原模型 PBR"; secMat.Invalidate(); }
            Wt.wt_set_brush(ctx, Math.Max(2f, brushSize), (curTool == 1 ? 0f : brushHard / 100f), brushOp / 100f);
            Wt.wt_set_color(ctx, color.R, color.G, color.B);
            PushDynamics();
            Wt.wt_set_tool(ctx, UiToKernel[curTool]);
            Wt.wt_render(ctx);
            if (view2D)
            {
                board.ResetView(); board.slot = Math.Max(0, Wt.wt_slot_active(ctx)); board.Reload();
            }
            if (string.IsNullOrEmpty(savedFolder) || true) UpdateFolderDefault();
            RefreshAfterModelChange();
            UpdateSharedStats();
            DetectVehicleAfterModelLoad();
            return true;
        }
        // 载具选择检测（对齐网页版 perf141 rev6）：模型名能对上载具库但还没选载具时，提示一键选载具（匹配模板+导出命名）
        void DetectVehicleAfterModelLoad()
        {
            if (!string.IsNullOrEmpty(autoSelfTest)) return;
            if (!string.IsNullOrEmpty(templateName)) return;
            string stem = (modelName ?? "").Trim().ToLowerInvariant();
            if (stem.Length < 4) return;
            List<string[]> vs = LoadVehicles();
            string cand = null, candName = null;
            foreach (string[] v in vs)
            {
                string id = (v[0] ?? "").ToLowerInvariant();
                if (id.Length < 4) continue;
                if (id == stem || stem.StartsWith(id + "_") || stem.EndsWith("_" + id) || id.StartsWith(stem + "_") || id.EndsWith("_" + stem))
                { cand = v[0]; candName = v[1]; break; }
            }
            if (cand == null) return;
            if (MessageBox.Show(this, "检测到模型名「" + modelName + "」可能对应载具：\n" + cand + " · " + candName + "\n\n是否使用该载具（自动匹配 BLK 模板 + 导出命名）？", "载具选择检测", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                ApplyVehicle(cand, true);
        }
        string FindTemplate(string stem)
        {
            string tplDir = Path.Combine(dataDir, "templates\\gen");
            if (!Directory.Exists(tplDir)) return null;
            string exact = Path.Combine(tplDir, stem + ".blk");
            if (File.Exists(exact)) return exact;
            int us = stem.IndexOf('_');
            if (us >= 0)
            {
                string suffix = stem.Substring(us);
                try
                {
                    foreach (string f in Directory.GetFiles(tplDir, "*.blk"))
                    {
                        string n = Path.GetFileNameWithoutExtension(f);
                        if (n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return f;
                    }
                }
                catch { }
            }
            return null;
        }
        void UpdateFolderDefault()
        {
            string blkStem = !string.IsNullOrEmpty(templateName) ? Path.GetFileNameWithoutExtension(templateName) : (string.IsNullOrEmpty(modelName) ? "user_skin" : modelName);
            txtFolder.Text = (blkStem + " user_skin").Trim();
        }

        // ---------------- 图层 ----------------
        void RefreshLayers(bool force)
        {
            if (ctx == IntPtr.Zero) return;
            string sig = BuildLayerSig();
            if (!force && sig == layerSig) return;
            layerSig = sig;
            loading = true;
            int n = Wt.wt_layer_count(ctx);
            int act = Wt.wt_layer_active(ctx);
            List<string[]> rows = new List<string[]>();
            string[] BlendNames = { "正常", "正片叠底", "滤色", "叠加", "柔光", "强光", "变亮", "变暗", "差值", "颜色减淡", "颜色加深", "相加" };
            List<Bitmap> thumbs = new List<Bitmap>();
            byte[] tbuf = new byte[40 * 40 * 4];
            for (int i = 0; i < n; ++i)
            {
                Bitmap tb = null;
                if (Wt.wt_layer_thumb_bgra(ctx, i, tbuf, 40, 40) != 0)
                {
                    tb = new Bitmap(40, 40, PixelFormat.Format32bppArgb);
                    BitmapData tbd = tb.LockBits(new Rectangle(0, 0, 40, 40), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        for (int ty = 0; ty < 40; ++ty)
                        {
                            IntPtr row = new IntPtr(tbd.Scan0.ToInt64() + (long)ty * tbd.Stride);
                            for (int tx = 0; tx < 40; ++tx)
                            {
                                int si = (ty * 40 + tx) * 4;
                                int argb = (tbuf[si + 3] << 24) | (tbuf[si + 2] << 16) | (tbuf[si + 1] << 8) | tbuf[si + 0];
                                Marshal.WriteInt32(row, tx * 4, argb);
                            }
                        }
                    }
                    finally { tb.UnlockBits(tbd); }
                }
                thumbs.Add(tb);
                string nm = i == 0 ? "底图 · 原贴图（只读）" : ("涂装 " + i + (Wt.wt_layer_painted(ctx, i) == 0 ? " · 空" : ""));
                string ckey = Wt.wt_slot_active(ctx) + ":" + i;
                string cname;
                if (layerNames.TryGetValue(ckey, out cname) && !string.IsNullOrEmpty(cname)) nm = cname;
                if (i >= 1)
                {
                    int bl = Wt.wt_layer_get_blend(ctx, i);
                    if (bl > 0 && bl < BlendNames.Length) nm += " · " + BlendNames[bl];
                    if (Wt.wt_layer_get_alpha_lock(ctx, i) != 0) nm += " · 锁α";
                    if (Wt.wt_layer_get_solo(ctx) == i) nm += " · 独奏";
                    if (Wt.wt_layer_mask_has(ctx, i) != 0) nm += (Wt.wt_layer_mask_get_enabled(ctx, i) != 0 ? " · 蒙版" : " · 蒙版关");
                }
                string vis = Wt.wt_layer_visible(ctx, i) != 0 ? "1" : "0";
                string op = ((int)Math.Round(Wt.wt_layer_opacity(ctx, i) * 100f)).ToString();
                rows.Add(new string[] { nm, vis, op });
            }
            // PS 逻辑：选中的行永远就是当前落笔层（不再出现“黄框在这层、笔画跑到那层”）
            layerList.SetRows(rows, n > 0 ? act : -1, act, thumbs);
            lblLayerCount.Set(n + " 层 · 历史 " + Wt.wt_undo_count(ctx) + " 步");
            loading = false;
            SyncLayerProps();
        }
        void SyncLayerProps()
        {
            int sel = layerList.SelectedIndex;
            int nL = ctx != IntPtr.Zero ? Wt.wt_layer_count(ctx) : 0;
            bool canEdit = ctx != IntPtr.Zero && sel >= 1;
            btnLDel.Enabled = canEdit; btnLDup.Enabled = canEdit; btnLFlipH.Enabled = canEdit; btnLFlipV.Enabled = canEdit;
            btnLUp.Enabled = canEdit && sel < nL - 1;
            btnLDown.Enabled = canEdit && sel > 1;
            btnLMerge.Enabled = canEdit; btnLAlpha.Enabled = canEdit; btnLSolo.Enabled = canEdit; btnLClear.Enabled = canEdit;
            rowLayerOp.Enabled = canEdit;
            btnFillLayer.Enabled = ctx != IntPtr.Zero && Wt.wt_slot_count(ctx) > 0;
            btnLDel.Invalidate(); btnLDup.Invalidate(); btnLFlipH.Invalidate(); btnLFlipV.Invalidate();
            btnLUp.Invalidate(); btnLDown.Invalidate(); btnLMerge.Invalidate(); btnLAlpha.Invalidate(); btnLSolo.Invalidate(); btnLClear.Invalidate();
            bool hasMask = ctx != IntPtr.Zero && canEdit && Wt.wt_layer_mask_has(ctx, sel) != 0;
            btnMaskFromSel.Enabled = ctx != IntPtr.Zero && canEdit;
            btnMaskToggle.Enabled = hasMask; btnMaskInvert.Enabled = hasMask; btnMaskDel.Enabled = hasMask;
            btnMaskToggle.On = hasMask && Wt.wt_layer_mask_get_enabled(ctx, sel) != 0;
            btnMaskFromSel.Invalidate(); btnMaskToggle.Invalidate(); btnMaskInvert.Invalidate(); btnMaskDel.Invalidate();
            if (ctx == IntPtr.Zero || sel < 0) return;
            loading = true;
            int op = (int)Math.Round(Wt.wt_layer_opacity(ctx, sel) * 100f);
            rowLayerOp.SetValue(Math.Max(0, Math.Min(100, op)), false);
            loading = false;
            syncingBlend = true;
            int bl = Wt.wt_layer_get_blend(ctx, sel);
            cbBlend.SelectedIndex = Math.Max(0, Math.Min(BlendNames.Length - 1, bl));
            syncingBlend = false;
            bool al = sel >= 1 && Wt.wt_layer_get_alpha_lock(ctx, sel) != 0;
            bool solo = sel >= 1 && Wt.wt_layer_get_solo(ctx) == sel;
            btnLAlpha.On = al; btnLSolo.On = solo;
            btnLAlpha.Invalidate(); btnLSolo.Invalidate();
        }
        // ---------------- 槽位 / 模型扩展 ----------------
        string SlotName(int i)
        {
            StringBuilder sb = new StringBuilder(160); int w, h;
            if (ctx != IntPtr.Zero && Wt.wt_slot_info(ctx, i, sb, 160, out w, out h) != 0) return sb.ToString();
            return "槽位 " + (i + 1);
        }
        void SyncSlots()
        {
            if (cbSlot == null) return;
            syncingSlot = true;
            cbSlot.Items = new string[0]; cbSlot.SelectedIndex = -1;
            int n = HasModel() ? Wt.wt_slot_count(ctx) : 0;
            if (n > 0)
            {
                string[] names = new string[n];
                for (int i = 0; i < n; ++i) names[i] = SlotName(i);
                cbSlot.Items = names;
                int act = Math.Max(0, Math.Min(n - 1, Wt.wt_slot_active(ctx)));
                cbSlot.SelectedIndex = act;
            }
            syncingSlot = false;
            SyncBoardSlotPicker();
            UpdateStatusStrip();
        }
        void SyncBoardSlotPicker()
        {
            if (cbBoardSlot == null) return;
            syncingSlot = true;
            int n = HasModel() ? Wt.wt_slot_count(ctx) : 0;
            if (n > 0)
            {
                string[] names = new string[n];
                for (int i = 0; i < n; ++i) names[i] = "贴图 · " + SlotName(i);
                cbBoardSlot.Items = names;
                int cur = board.slot; if (cur < 0 || cur >= n) cur = Math.Max(0, Wt.wt_slot_active(ctx));
                cbBoardSlot.SelectedIndex = cur;
            }
            else { cbBoardSlot.Items = new string[0]; cbBoardSlot.SelectedIndex = -1; }
            syncingSlot = false;
        }
        void SelectSlot(int idx)
        {
            if (ctx == IntPtr.Zero || !HasModel() || idx < 0 || idx >= Wt.wt_slot_count(ctx)) return;
            Wt.wt_slot_select(ctx, idx);
            Wt.wt_render(ctx);
            if (view2D) { board.slot = idx; board.Reload(); }
            RefreshLayers(true); SyncLayerProps(); UpdateFootInfo();
            syncingSlot = true; cbSlot.SelectedIndex = idx; syncingSlot = false;
            SyncBoardSlotPicker();
            UpdateStatusStrip();
            UpdateSharedStats();
            LayoutUi();
            if (curTool == 9) { lastRegionSig = ""; UpdateRegionBar(true); }
        }
        void OpenModelFolderDialog()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择模型所在文件夹（自动载入其中的 GLB / glTF 文件）";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string glb = null;
                try { string[] fs = Directory.GetFiles(dlg.SelectedPath, "*.glb"); if (fs.Length == 0) fs = Directory.GetFiles(dlg.SelectedPath, "*.gltf"); if (fs.Length > 0) glb = fs[0]; } catch { }
                if (glb == null) { Info("这个文件夹里没有找到 .glb 或 .gltf 模型文件。"); return; }
                LoadModel(glb);
            }
        }
        void LoadDemoModel()
        {
            string p = Path.Combine(exeDir, "模型", "cn_su_100_1945.glb");
            if (!File.Exists(p))
            {
                string dir = Path.Combine(exeDir, "模型");
                if (Directory.Exists(dir)) { string[] fs = Directory.GetFiles(dir, "*.glb"); if (fs.Length > 0) p = fs[0]; }
            }
            if (!File.Exists(p)) { Info("没找到示例模型（程序目录 模型\\cn_su_100_1945.glb）。"); return; }
            LoadModel(p);
        }
        void ToggleWhiteDetail()
        {
            whiteDetail = !whiteDetail;
            btnWhiteDetail.Text = "白模细节：" + (whiteDetail ? "开" : "关");
            btnWhiteDetail.Invalidate();
            if (ctx != IntPtr.Zero && HasModel()) Wt.wt_render(ctx);
        }
        void ApplyPbr()
        {
            if (ctx == IntPtr.Zero) return;
            pbrRough = (int)Math.Round(rowRough.Value); pbrMetal = (int)Math.Round(rowMetal.Value);
            Wt.wt_set_pbr(ctx, (float)(rowRough.Value / 100.0), (float)(rowMetal.Value / 100.0));
            pbrCustom = true; secMat.Mini = "自定义 PBR"; secMat.Invalidate();
            SyncMatPresetButtons();
            Wt.wt_render(ctx);
        }
        void ResetPbr()
        {
            syncingPbr = true; rowRough.SetValue(55, false); rowMetal.SetValue(25, false); syncingPbr = false;
            pbrRough = 55; pbrMetal = 25;
            pbrCustom = false; secMat.Mini = "原模型 PBR"; secMat.Invalidate();
            SyncMatPresetButtons();
            if (ctx != IntPtr.Zero) { Wt.wt_set_pbr(ctx, -1f, 0f); Wt.wt_render(ctx); }
        }
        void ApplyBlurTool()
        {
            if (ctx == IntPtr.Zero || !HasModel()) return;
            float rad = Math.Max(1f, Math.Min(40f, brushSize / 20f));
            if (Wt.wt_layer_blur(ctx, rad) == 0) { Info("当前没有可模糊的涂装层。"); return; }
            Wt.wt_render(ctx); RefreshLayers(true);
            if (view2D) board.Reload();
            SyncUndo();
        }
        void UpdateStatusStrip() { }
        // ---------------- v4 笔刷动态 / 选区蒙版 / 贴花效果 / 双视图 / 自动保存 ----------------
        void PushDynamics()
        {
            if (ctx == IntPtr.Zero) return;
            Wt.wt_set_brush_shape(ctx, tipIndex);
            Wt.wt_set_airbrush(ctx, curTool == 1 ? 1 : 0);
            Wt.wt_set_brush_spacing(ctx, spacingPct);
            Wt.wt_set_continuous(ctx, continuousPaint ? 1 : 0);
            Wt.wt_set_symmetry_ex(ctx, SymKernelMask());
            float sign = etchConvex ? -1f : 1f;
            Wt.wt_set_etch(ctx, etchDepthVal * sign, EtchLightDirs[etchDir][0], EtchLightDirs[etchDir][1]);
            Wt.wt_set_etch_color(ctx, etchColorOn ? 1 : 0);
            Wt.wt_set_etch_color_rgb(ctx, etchColorOn ? 1 : 0, etchColorPick.R, etchColorPick.G, etchColorPick.B);
            Wt.wt_set_brush_dynamics(ctx, jitterPct, angleDeg, smoothPct, (markerPreset && curTool == 0) ? 1 : 0);
            Wt.wt_decal_set_scope(ctx, decalScopeSingle ? 1 : 0);
            Wt.wt_decal_set_tint2(ctx, decalTintOn ? 1 : 0, decalTintColor.R, decalTintColor.G, decalTintColor.B, decalTintOutColor.R, decalTintOutColor.G, decalTintOutColor.B);
            Wt.wt_set_effect_region_only(ctx, wxRegionOnly ? 1 : 0);
        }
        int SymKernelMask() { return ((symMask & 1) != 0 ? 4 : 0) | ((symMask & 2) != 0 ? 1 : 0) | ((symMask & 4) != 0 ? 2 : 0); }
        void ToggleSymBit(int uiBit)
        {
            symMask ^= (1 << uiBit);
            if (ctx != IntPtr.Zero) Wt.wt_set_symmetry_ex(ctx, SymKernelMask());
            LayoutUi();
        }
        void ToggleSharedPaint()
        {
            if (ctx == IntPtr.Zero || !HasModel()) { txtCanvasStatus.Set("先加载一个带 UV 的模型"); return; }
            int total = 0, shared = 0, cov = 0, excl = 0; double tex = 1, area = 1;
            if (Wt.wt_shared_stats(ctx, out total, out shared, out cov, out excl, out tex, out area) == 0 || total <= 0) { txtCanvasStatus.Set("先加载一个带 UV 的模型"); return; }
            if (tex <= 0.002 || (double)shared / total >= 0.9) { txtCanvasStatus.Set("这个模型逐 texel 独占为 0，已锁定为可画"); return; }
            sharedPaintOn = !sharedPaintOn;
            Wt.wt_set_shared_paint(ctx, sharedPaintOn ? 1 : 0);
            UpdateSharedStats();
            LayoutUi();
        }
        void SyncMatPresetButtons()
        {
            int r = (int)Math.Round(rowRough.Value), m = (int)Math.Round(rowMetal.Value);
            for (int i = 0; i < 5; ++i)
            {
                matPresetBtns[i].On = pbrCustom && r == MatPresetVals[i][0] && m == MatPresetVals[i][1];
                matPresetBtns[i].Invalidate();
            }
        }
        void ApplyMatPreset(int i)
        {
            syncingPbr = true;
            rowRough.SetValue(MatPresetVals[i][0], false);
            rowMetal.SetValue(MatPresetVals[i][1], false);
            syncingPbr = false;
            pbrRough = MatPresetVals[i][0]; pbrMetal = MatPresetVals[i][1];
            pbrCustom = true; secMat.Mini = "预设 · " + MatPresetNames[i]; secMat.Invalidate();
            if (ctx != IntPtr.Zero) { Wt.wt_set_pbr(ctx, pbrRough / 100f, pbrMetal / 100f); Wt.wt_render(ctx); }
            SyncMatPresetButtons();
        }
        void SetEtchMode(int i) { etchMode = i; LayoutUi(); }
        void SetEtchDir(int i) { etchDir = Math.Max(0, Math.Min(3, i)); PushDynamics(); LayoutUi(); }
        void ToggleEtchSign() { etchConvex = !etchConvex; PushDynamics(); LayoutUi(); }
        void ToggleEtchColor() { etchColorOn = !etchColorOn; PushDynamics(); LayoutUi(); }
        int QueryRegionStats(out int actSlot, out int actFaces, out int otherFaces, out string otherSummary)
        {
            actSlot = 0; actFaces = 0; otherFaces = 0; otherSummary = "";
            if (ctx == IntPtr.Zero || !HasModel()) return 0;
            int[] os = new int[16], of = new int[16];
            int n = Wt.wt_region_slot_stats(ctx, out actSlot, out actFaces, out otherFaces, os, of, 16);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < n && i < 3; ++i)
            {
                if (sb.Length > 0) sb.Append("、");
                sb.Append("「").Append(SlotName(os[i])).Append("」").Append(of[i]).Append(" 面");
            }
            if (n > 3) sb.Append(" 等");
            otherSummary = sb.ToString();
            return n;
        }
        void UpdateRegionBar(bool force = false)
        {
            if (regionBar == null || ctx == IntPtr.Zero || curTool != 9 || !HasModel()) return;
            int rc = Wt.wt_region_count(ctx);
            int aslot, af, of2; string osum;
            int nOther = QueryRegionStats(out aslot, out af, out of2, out osum);
            string sig = rc + "|" + aslot + "|" + af + "|" + of2 + "|" + osum;
            if (!force && sig == lastRegionSig) return;
            lastRegionSig = sig; lastRegionCount = rc;
            if (regionBarCount != null) regionBarCount.Set(rc + " 面");
            string barHint, status;
            if (rc == 0)
            {
                barHint = "按住左键在模型上拖划选面";
                status = "区块：按住左键在模型上拖划选面，松开后再点“填充选区”确认";
            }
            else if (af == 0 && of2 > 0)
            {
                barHint = "选区属于 " + osum + " · 点“填充选区”会自动切到该部位填入";
                status = "已划选 " + rc + " 个面，属于 " + osum + " · 点“填充选区”会自动切到该部位（当前正在画「" + SlotName(aslot) + "」）";
            }
            else if (of2 > 0)
            {
                barHint = "当前部位 " + af + " 面，另有 " + of2 + " 面在 " + osum + "；点填充先填当前部位，再切部位填其余";
                status = "已划选 " + rc + " 个面（当前部位 " + af + " 面，另有 " + of2 + " 面属于 " + osum + "）· 点“填充选区”确认当前部位，Esc 取消";
            }
            else
            {
                barHint = "按 Enter 或点“填充选区”确认 · 选区会保留";
                status = "已划选 " + rc + " 个面 · 点“填充选区”确认，Esc 取消";
            }
            if (regionBarHint != null) regionBarHint.Set(barHint);
            txtCanvasStatus.Set(status);
            regionBar.Invalidate();
        }
        void FillRegionSelection()
        {
            if (ctx == IntPtr.Zero || !HasModel()) return;
            int rc = Wt.wt_region_count(ctx);
            if (rc == 0) { Info("先用左侧「区块」工具（M）在模型上按住左键拖划选面（Shift 加划 / Ctrl 减划；单击选一个面），再按 Enter 或点“填充选区”。"); return; }
            int aslot, af, of2; string osum;
            int nOther = QueryRegionStats(out aslot, out af, out of2, out osum);
            int autoSwitched = 0;
            if (af == 0 && nOther > 0)
            {
                // 选区全在别的部位（典型：炮管在独立部位）：自动切到该部位，直接填，避免“选了炮管填不了”
                int[] os0 = new int[16], of0 = new int[16];
                if (Wt.wt_region_slot_stats(ctx, out aslot, out af, out of2, os0, of0, 16) > 0)
                {
                    SelectSlot(os0[0]);
                    autoSwitched = 1;
                    aslot = os0[0];
                    af = Wt.wt_region_count(ctx);
                }
            }
            if (Wt.wt_region_fill(ctx) == 0) { Info("填充失败：当前没有可填充的选中面。"); return; }
            if (ctx != IntPtr.Zero) Wt.wt_render(ctx);
            RefreshLayers(true); SyncLayerProps();
            if (view2D || dualView) board.Reload();
            SyncUndo();
            if (autoSwitched != 0)
                txtCanvasStatus.Set("选区属于其他部位，已自动切到「" + SlotName(aslot) + "」并填充（选区保留；可 Ctrl+Z 撤销）");
            else if (of2 > 0)
                txtCanvasStatus.Set("已填当前部位「" + SlotName(aslot) + "」的 " + af + " 个面；另有 " + of2 + " 面属于 " + osum + "，切到对应部位后再点“填充选区”（选区保留）");
            else
                txtCanvasStatus.Set("已把选中的 " + af + " 个面填充为当前颜色（选区保留；可 Ctrl+Z 撤销）");
            lastRegionSig = "";
            UpdateRegionBar(true);
        }
        void CancelRegionSelection()
        {
            if (ctx == IntPtr.Zero) return;
            Wt.wt_region_clear(ctx);
            lastRegionCount = 0; lastRegionSig = "";
            if (ctx != IntPtr.Zero) Wt.wt_render(ctx);
            if (curTool == 9) { UpdateRegionBar(true); txtCanvasStatus.Set("区块：按住左键在模型上拖划选面（Shift 加划 / Ctrl 减划；单击选一个面），Enter 填充选区，Esc 取消"); }
        }
        void ToggleFocusCanvas() { focusCanvas = !focusCanvas; LayoutUi(); if (ctx != IntPtr.Zero && vpHost != null && vpHost.Width > 0) Wt.wt_resize(ctx, vpHost.Width, vpHost.Height); }
        void CycleLightMode()
        {
            if (ctx == IntPtr.Zero) return;
            int m = (Wt.wt_get_light_mode(ctx) + 1) % 3;
            Wt.wt_set_light_mode(ctx, m);
            string[] names = { "默认", "全方位补光", "侧向主光" };
            btnLight2.Text = "光照模式：" + names[m]; btnLight2.On = m != 0; btnLight2.Invalidate();
            if (HasModel()) Wt.wt_render(ctx);
        }
        void ToggleRightLock()
        {
            lockRightMenu = !lockRightMenu;
            btnRightLock.Text = lockRightMenu ? "右键菜单锁：开" : "右键菜单锁：关"; btnRightLock.On = lockRightMenu; btnRightLock.Invalidate();
            if (lockRightMenu) { try { menuView.Close(); menuHelp.Close(); } catch { } }
        }
        void SyncSettingLabels()
        {
            if (btnPickAuto == null) return;
            btnPickAuto.Text = "吸管取色后自动切回画笔：" + (pickAutoBack ? "开" : "关"); btnPickAuto.On = pickAutoBack;
            btnRing.Text = "显示 3D 画笔光标圆环：" + (showBrushRing ? "开" : "关"); btnRing.On = showBrushRing;
            btnGridSet.Text = "显示地面参考网格：" + (gridShow ? "开" : "关"); btnGridSet.On = gridShow;
            btnPenPressure.Text = "数位板笔压：" + (penPressureOn ? "开" : "关"); btnPenPressure.On = penPressureOn;
            btnPenAlpha.Text = "笔压影响不透明度：" + (penAlphaOn ? "开" : "关"); btnPenAlpha.On = penAlphaOn;
            btnPenEraser.Text = "笔尾橡皮：" + (penEraser ? "开" : "关"); btnPenEraser.On = penEraser;
            btnPenReject.Text = "忽略手指（仅笔）：" + (penRejectTouch ? "开" : "关"); btnPenReject.On = penRejectTouch;
            btnPickAuto.Invalidate(); btnRing.Invalidate(); btnGridSet.Invalidate(); btnPenPressure.Invalidate(); btnPenAlpha.Invalidate(); btnPenEraser.Invalidate(); btnPenReject.Invalidate();
            if (cbPenCurve != null && cbPenCurve.SelectedIndex != penCurve) cbPenCurve.SelectedIndex = Math.Max(0, Math.Min(2, penCurve));
            if (rowPenMin != null) rowPenMin.SetValue(penMinPct, false);
            if (rowAutoRot != null) rowAutoRot.SetValue(autoRotSpeed, false);
        }
        void TogglePickAuto() { pickAutoBack = !pickAutoBack; if (ctx != IntPtr.Zero) Wt.wt_set_pick_auto_back(ctx, pickAutoBack ? 1 : 0); SyncSettingLabels(); }
        void ToggleBrushRing() { showBrushRing = !showBrushRing; if (ctx != IntPtr.Zero) Wt.wt_set_show_brush_ring(ctx, showBrushRing ? 1 : 0); SyncSettingLabels(); if (ctx != IntPtr.Zero) Wt.wt_render(ctx); }
        void ToggleGridSet() { gridShow = !gridShow; if (ctx != IntPtr.Zero) Wt.wt_set_grid(ctx, gridShow ? 1 : 0); SyncSettingLabels(); }
        void TogglePenPressure() { penPressureOn = !penPressureOn; PushPenOptions(); SyncSettingLabels(); }
        void TogglePenAlpha() { penAlphaOn = !penAlphaOn; PushPenOptions(); SyncSettingLabels(); }
        void TogglePenEraser() { penEraser = !penEraser; PushPenOptions(); SyncSettingLabels(); }
        void TogglePenReject() { penRejectTouch = !penRejectTouch; PushPenOptions(); SyncSettingLabels(); }
        void SyncHistoryList()
        {
            if (listHistory == null || ctx == IntPtr.Zero) return;
            int uc = Wt.wt_undo_count(ctx), rc = Wt.wt_redo_count(ctx);
            loadingHistory = true;
            listHistory.Items.Clear();
            listHistory.Items.Add("● 当前（可撤销 " + uc + " 步，可重做 " + rc + " 步）");
            for (int i = 1; i <= uc; ++i) listHistory.Items.Add("点此回退 " + i + " 步");
            listHistory.SelectedIndex = 0;
            loadingHistory = false;
        }
        void JumpHistory(int idx)
        {
            if (ctx == IntPtr.Zero || idx <= 0) return;
            int done = 0;
            for (int i = 0; i < idx; ++i) { if (Wt.wt_can_undo(ctx) == 0) break; Wt.wt_undo(ctx); ++done; }
            Wt.wt_render(ctx); RefreshLayers(true); SyncLayerProps();
            if (view2D || dualView) board.Reload();
            SyncUndo(); SyncHistoryList();
            txtCanvasStatus.Set("已回退 " + done + " 步（可 Ctrl+Shift+Z 重做）");
        }
        void DiscardAutoSave()
        {
            if (string.IsNullOrEmpty(autoSavePath) || !File.Exists(autoSavePath)) { Info("没有可丢弃的自动保存文件。"); return; }
            try { File.Delete(autoSavePath); Info("已丢弃上次自动保存。"); }
            catch (Exception ex) { Info("丢弃失败：" + ex.Message); }
        }
        void PushExportOptions()
        {
            if (ctx == IntPtr.Zero) return;
            int kfmt = ddsFormat == 0 ? 3 : ddsFormat == 1 ? 2 : 1;
            int nstr = rowExpNormalStr != null ? (int)Math.Round(rowExpNormalStr.Value) : 2;
            Wt.wt_set_export_options(ctx, kfmt, expMip, expSize, expBleed, expSeam ? 1 : 0, expNormal, (float)nstr);
            string stem = txtBlkName != null ? txtBlkName.Text.Trim() : "";
            string inner = txtInnerName != null ? txtInnerName.Text.Trim() : "";
            Wt.wt_set_export_names(ctx, string.IsNullOrEmpty(stem) ? null : stem, string.IsNullOrEmpty(inner) ? null : inner);
        }
        void PushPenOptions()
        {
            if (ctx == IntPtr.Zero) return;
            Wt.wt_set_pen_options(ctx, penPressureOn ? 1 : 0, penCurve, penMinPct, penAlphaOn ? 1 : 0, penEraser ? 1 : 0, penRejectTouch ? 1 : 0);
        }
        void SyncExportChoiceLabels()
        {
            if (btnExpSeam != null) { btnExpSeam.Text = "UV 岛外填充：" + (expSeam ? "开" : "关"); btnExpSeam.On = expSeam; btnExpSeam.Invalidate(); }
            if (btnExpNormal != null) { btnExpNormal.Text = "生成 _n 法线贴图：" + (expNormal != 0 ? "开" : "关"); btnExpNormal.On = expNormal != 0; btnExpNormal.Invalidate(); }
        }
        void ToggleExpSeam() { expSeam = !expSeam; SyncExportChoiceLabels(); }
        void ToggleExpNormal() { expNormal = expNormal == 0 ? 1 : 0; SyncExportChoiceLabels(); }
        void SyncExportSlotLabel()
        {
            if (lblSlotExport == null) return;
            if (exportSlotCount <= 0) { lblSlotExport.Text = "导出槽位：全部已绘制"; }
            else
            {
                int n = 0, only = -1;
                for (int i = 0; i < exportSlotCount; ++i) if (exportSlotOn[i]) { ++n; only = i; }
                if (n == 0 || n == exportSlotCount) lblSlotExport.Text = "导出槽位：全部已绘制";
                else if (n == 1) { StringBuilder sb = new StringBuilder(64); int sw, sh; Wt.wt_slot_info(ctx, only, sb, 64, out sw, out sh); lblSlotExport.Text = "导出槽位：仅 " + sb.ToString(); }
                else lblSlotExport.Text = "导出槽位：已选 " + n + " / " + exportSlotCount;
            }
            lblSlotExport.Invalidate();
        }
        void PushExportFilter()
        {
            if (ctx == IntPtr.Zero) return;
            int n = Wt.wt_slot_count(ctx);
            if (exportSlotCount != n) { for (int i = 0; i < 128; ++i) exportSlotOn[i] = false; exportSlotCount = n; }
            List<int> sel = new List<int>();
            for (int i = 0; i < n; ++i) if (exportSlotOn[i]) sel.Add(i);
            if (sel.Count == 0 || sel.Count == n) Wt.wt_set_export_filter(ctx, null, 0);
            else Wt.wt_set_export_filter(ctx, sel.ToArray(), sel.Count);
            SyncExportSlotLabel();
        }
        void ClearSlotFilter()
        {
            for (int i = 0; i < 128; ++i) exportSlotOn[i] = false;
            exportSlotCount = 0;
            if (ctx != IntPtr.Zero) Wt.wt_set_export_filter(ctx, null, 0);
            SyncExportSlotLabel();
        }
        void SelectMainSlotOnly()
        {
            if (ctx == IntPtr.Zero || !HasModel()) return;
            int n = Wt.wt_slot_count(ctx), act = Wt.wt_slot_active(ctx);
            exportSlotCount = n;
            for (int i = 0; i < 128; ++i) exportSlotOn[i] = false;
            if (act >= 0 && act < n) exportSlotOn[act] = true;
            PushExportFilter();
        }
        void OpenSlotFilterDialog()
        {
            if (ctx == IntPtr.Zero || !HasModel()) { Info("先打开模型。"); return; }
            int n = Wt.wt_slot_count(ctx);
            if (exportSlotCount != n)
            {
                for (int i = 0; i < 128; ++i) exportSlotOn[i] = false;
                exportSlotCount = n;
                for (int i = 0; i < n; ++i) exportSlotOn[i] = true;
            }
            using (Form f = new Form())
            {
                f.Text = "选择要导出的槽位"; f.BackColor = Th.Panel; f.ForeColor = Th.Text; f.Font = Th.FBase;
                f.ClientSize = new Size(Th.S(360), Th.S(380)); f.StartPosition = FormStartPosition.CenterParent;
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MinimizeBox = false; f.MaximizeBox = false;
                CheckedListBox cl = new CheckedListBox { BackColor = Th.Panel2, ForeColor = Th.Text, BorderStyle = BorderStyle.None, CheckOnClick = true };
                cl.SetBounds(Th.S(12), Th.S(12), Th.S(336), Th.S(300)); f.Controls.Add(cl);
                for (int i = 0; i < n; ++i)
                {
                    StringBuilder sb = new StringBuilder(128); int sw, sh;
                    Wt.wt_slot_info(ctx, i, sb, 128, out sw, out sh);
                    cl.Items.Add((i + 1) + " · " + sb.ToString() + "  " + sw + "x" + sh, exportSlotOn[i]);
                }
                Button ok = new Button { Text = "确定", BackColor = Th.Accent, ForeColor = Th.Rgb(0x1a, 0x0b, 0x00), FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.OK };
                ok.FlatAppearance.BorderSize = 0; ok.SetBounds(Th.S(12), Th.S(328), Th.S(120), Th.S(34)); f.Controls.Add(ok);
                Button cancel = new Button { Text = "取消", BackColor = Th.Panel2, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
                cancel.FlatAppearance.BorderSize = 0; cancel.SetBounds(Th.S(142), Th.S(328), Th.S(90), Th.S(34)); f.Controls.Add(cancel);
                f.AcceptButton = ok; f.CancelButton = cancel;
                if (f.ShowDialog(this) != DialogResult.OK) return;
                int checkedN = 0;
                for (int i = 0; i < n; ++i) { exportSlotOn[i] = cl.GetItemChecked(i); if (exportSlotOn[i]) ++checkedN; }
                if (checkedN == 0) ClearSlotFilter(); else PushExportFilter();
            }
        }
        bool LoadBlkAsTemplate(string blkPath)
        {
            if (ctx == IntPtr.Zero || !File.Exists(blkPath)) return false;
            if (Wt.wt_load_blk_template(ctx, blkPath) == 0) { Info("模板加载失败：\n" + Wt.LastError()); return false; }
            templatePath = blkPath; templateName = Path.GetFileName(blkPath);
            string stem = Path.GetFileNameWithoutExtension(blkPath);
            txtFolder.Text = stem + " user_skin"; savedFolder = txtFolder.Text;
            if (HasModel()) txtCanvasStatus.Set("已载入模型 · " + modelName + " · 模板 " + templateName);
            UpdateFootInfo(); LayoutUi();
            return true;
        }
        void ImportTemplateFolderDialog()
        {
            if (ctx == IntPtr.Zero || !HasModel()) { Info("先打开模型。"); return; }
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "选择模板文件夹（包含 .blk 与贴图 .dds/.png）";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                ImportTemplateFromDir(d.SelectedPath);
            }
        }
        void ImportTemplateZipDialog()
        {
            if (ctx == IntPtr.Zero || !HasModel()) { Info("先打开模型。"); return; }
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "选择模板 ZIP"; d.Filter = "模板压缩包 (*.zip)|*.zip";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string tmp = Path.Combine(Path.GetTempPath(), "wt_tpl_" + Guid.NewGuid().ToString("N"));
                try
                {
                    System.IO.Compression.ZipFile.ExtractToDirectory(d.FileName, tmp);
                    ImportTemplateFromDir(tmp);
                }
                catch (Exception ex) { Info("读取模板 ZIP 失败：" + ex.Message); }
                finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
            }
        }
        void ImportTemplateFromDir(string dir)
        {
            string[] blks = Directory.GetFiles(dir, "*.blk", SearchOption.AllDirectories);
            if (blks.Length == 0) { Info("这个文件夹里没有找到 .blk 模板文件。"); return; }
            string blk = blks[0];
            string baseDir = Path.GetDirectoryName(blk);
            if (!LoadBlkAsTemplate(blk)) return;
            int imported = 0, n = Wt.wt_slot_count(ctx);
            string[] exts = { ".dds", ".png", ".jpg", ".bmp" };
            for (int i = 0; i < n; ++i)
            {
                StringBuilder sb = new StringBuilder(160); int sw, sh;
                Wt.wt_slot_info(ctx, i, sb, 160, out sw, out sh);
                string stem = sb.ToString();
                string found = null;
                foreach (string ext in exts)
                {
                    string p = Path.Combine(baseDir, stem + ext);
                    if (File.Exists(p)) { found = p; break; }
                }
                if (found == null) continue;
                try
                {
                    using (Bitmap src = found.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) ? StickerStudio.DecodeDds(File.ReadAllBytes(found)) : new Bitmap(found))
                    {
                        if (src == null) continue;
                        // 缩放到槽位尺寸，保证与模型贴图尺寸一致
                        int w = sw > 0 ? sw : src.Width, h = sh > 0 ? sh : src.Height;
                        using (Bitmap conv = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(conv)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(src, 0, 0, w, h); }
                            byte[] px = new byte[w * h * 4];
                            BitmapData bd = conv.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                            for (int y = 0; y < h; ++y) Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), px, y * w * 4, w * 4);
                            conv.UnlockBits(bd);
                            // ARGB（字节序 B,G,R,A）即内核需要的 BGRA
                            if (Wt.wt_import_slot_bgra(ctx, i, w, h, px) != 0) ++imported;
                        }
                    }
                }
                catch { }
            }
            Wt.wt_render(ctx);
            RefreshLayers(true);
            if (view2D || board.Visible) board.Reload();
            txtCanvasStatus.Set("模板已导入：" + Path.GetFileName(blk) + " · 替换了 " + imported + " 个槽位贴图");
        }
        void PickBlkOnlyDialog()
        {
            if (ctx == IntPtr.Zero || !HasModel()) { Info("先打开模型。"); return; }
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "选择只读 BLK 模板（只用于导出 BLK，不改贴图）"; d.Filter = "战雷 BLK 模板 (*.blk)|*.blk";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (LoadBlkAsTemplate(d.FileName)) Info("已载入只读 BLK 模板：" + templateName + "\n导出文件夹名默认：" + txtFolder.Text);
            }
        }
        // ---------------- 贴花落点列表 ----------------
        void RefreshPlaces()
        {
            if (ctx == IntPtr.Zero || !HasModel() || listPlace == null) return;
            int n = Wt.wt_decal_place_count(ctx);
            lastPlaceCount = n;
            int prev = selPlace;
            loadingPlace = true;
            listPlace.Items.Clear();
            for (int i = 0; i < n; ++i)
            {
                float u, v, wpx, rot, op; int flags, slot;
                Wt.wt_decal_place_get(ctx, i, out u, out v, out wpx, out rot, out op, out flags, out slot);
                listPlace.Items.Add(string.Format("#{0}  位置({1:0.0}%,{2:0.0}%)  {3:0}px  {4:0}°  {5:0}%{6}{7}{8}", i + 1, u * 100, v * 100, wpx, rot, op * 100, (flags & 8) != 0 ? " 染色" : "", (flags & 2) != 0 ? " 翻转" : "", (flags & 16) != 0 ? " 已隐藏" : ""));
            }
            if (n == 0) { selPlace = -1; }
            else { selPlace = Math.Max(0, Math.Min(n - 1, prev < 0 ? n - 1 : prev)); }
            if (selPlace >= 0 && selPlace < listPlace.Items.Count) listPlace.SelectedIndex = selPlace;
            loadingPlace = false;
            LoadPlaceToSliders();
            btnPlaceApply.Enabled = n > 0; btnPlaceFlip.Enabled = n > 0; btnPlaceDel.Enabled = n > 0; btnPlaceClear.Enabled = n > 0; listPlace.Enabled = n > 0;
            if (btnPlaceDup != null) { btnPlaceDup.Enabled = n > 0; btnPlaceHide.Enabled = n > 0; btnPlaceTint.Enabled = n > 0; btnPlaceResetTint.Enabled = n > 0; }
            UpdatePlaceHideLabel();
        }
        void LoadPlaceToSliders()
        {
            if (loadingPlace || ctx == IntPtr.Zero || listPlace == null) return;
            selPlace = listPlace.SelectedIndex;
            if (selPlace < 0) return;
            float u, v, wpx, rot, op; int flags, slot;
            if (Wt.wt_decal_place_get(ctx, selPlace, out u, out v, out wpx, out rot, out op, out flags, out slot) == 0) return;
            loadingPlace = true;
            rowPlaceW.SetValue((int)Math.Round(wpx), true);
            rowPlaceRot.SetValue((int)Math.Round(rot), true);
            rowPlaceOp.SetValue((int)Math.Round(op * 100), true);
            loadingPlace = false;
            if (ctx != IntPtr.Zero && selPlace >= 0) Wt.wt_decal_place_select(ctx, selPlace);
            UpdatePlaceHideLabel();
        }
        void UpdatePlaceHideLabel()
        {
            if (btnPlaceHide == null) return;
            bool hidden = false;
            float u, v, wpx, rot, op; int flags, slot;
            if (ctx != IntPtr.Zero && selPlace >= 0 && Wt.wt_decal_place_get(ctx, selPlace, out u, out v, out wpx, out rot, out op, out flags, out slot) != 0) hidden = (flags & 16) != 0;
            btnPlaceHide.Text = hidden ? "显示选中" : "隐藏选中";
            btnPlaceHide.On = hidden; btnPlaceHide.Invalidate();
        }
        void ApplyPlaceEdit()
        {
            if (ctx == IntPtr.Zero || selPlace < 0) return;
            float u, v, wpx, rot, op; int flags, slot;
            if (Wt.wt_decal_place_get(ctx, selPlace, out u, out v, out wpx, out rot, out op, out flags, out slot) == 0) return;
            Wt.wt_decal_place_set(ctx, selPlace, u, v, (float)rowPlaceW.Value, (float)rowPlaceRot.Value, (float)rowPlaceOp.Value / 100f, flags);
            RefreshPlaces(); RefreshLayers(false);
        }
        void TogglePlaceFlip()
        {
            if (ctx == IntPtr.Zero || selPlace < 0) return;
            float u, v, wpx, rot, op; int flags, slot;
            if (Wt.wt_decal_place_get(ctx, selPlace, out u, out v, out wpx, out rot, out op, out flags, out slot) == 0) return;
            Wt.wt_decal_place_set(ctx, selPlace, u, v, wpx, rot, op, flags ^ 2);
            RefreshPlaces();
        }
        void DeletePlace()
        {
            if (ctx == IntPtr.Zero || selPlace < 0) return;
            Wt.wt_decal_place_remove(ctx, selPlace);
            selPlace = Math.Max(0, selPlace - 1);
            RefreshPlaces();
        }
        void ClearPlaces()
        {
            if (ctx == IntPtr.Zero) return;
            Wt.wt_decal_place_clear(ctx);
            selPlace = -1; RefreshPlaces();
        }
        void DuplicatePlace()
        {
            if (ctx == IntPtr.Zero || selPlace < 0) { Info("先在落点列表里选中一个落点。"); return; }
            int ni = Wt.wt_decal_place_dup(ctx, selPlace);
            if (ni < 0) { Info("复制失败。"); return; }
            selPlace = ni;
            RefreshPlaces(); RefreshLayers(false);
            if (view2D || board.Visible) board.Reload();
        }
        void TogglePlaceHidden()
        {
            if (ctx == IntPtr.Zero || selPlace < 0) { Info("先在落点列表里选中一个落点。"); return; }
            float u, v, wpx, rot, op; int flags, slot;
            if (Wt.wt_decal_place_get(ctx, selPlace, out u, out v, out wpx, out rot, out op, out flags, out slot) == 0) return;
            Wt.wt_decal_place_set(ctx, selPlace, u, v, wpx, rot, op, flags ^ 16);
            RefreshPlaces(); RefreshLayers(false);
            if (view2D || board.Visible) board.Reload();
        }
        byte[] MaskFromBitmap(Bitmap src)
        {
            int w = src.Width, h = src.Height;
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp)) { g.Clear(Color.Black); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(src, 0, 0, w, h); }
                byte[] mask = new byte[w * h];
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] row = new byte[w * 4];
                for (int y = 0; y < h; ++y)
                {
                    Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), row, 0, w * 4);
                    for (int x = 0; x < w; ++x)
                    {
                        int b = row[x * 4], gg = row[x * 4 + 1], r = row[x * 4 + 2], a = row[x * 4 + 3];
                        int lum = Math.Max(r, Math.Max(gg, b));
                        mask[y * w + x] = (byte)(lum * a / 255);
                    }
                }
                bmp.UnlockBits(bd);
                return mask;
            }
        }
        void DoEtchText()
        {
            if (ctx == IntPtr.Zero || !HasModel()) return;
            string s = txtEtchText.Text; if (string.IsNullOrWhiteSpace(s)) { Info("先在「刻字内容」输入要刻的文字。"); return; }
            if (pendingEtchMask != null && pendingEtchLabel == "刻字") { pendingEtchMask = null; pendingEtchLabel = ""; txtCanvasStatus.Set("已取消落字。"); return; }
            using (Bitmap tmp = new Bitmap(1, 1))
            using (Graphics tg = Graphics.FromImage(tmp))
            {
                int fi = Math.Max(0, Math.Min(EtchFontFamilies.Length - 1, etchFont));
                FontStyle fs = (fi == 0 || fi == 1) ? FontStyle.Bold : FontStyle.Regular;
                using (Font f = new Font(EtchFontFamilies[fi], 64, fs, GraphicsUnit.Pixel))
                {
                    SizeF sz = tg.MeasureString(s, f);
                    int mw = Math.Max(64, Math.Min(1024, (int)Math.Ceiling(sz.Width) + 16));
                    int mh = Math.Max(64, Math.Min(512, (int)Math.Ceiling(sz.Height) + 16));
                    using (Bitmap bmp = new Bitmap(mw, mh, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.Clear(Color.Black); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                                g.DrawString(s, f, Brushes.White, new RectangleF(0, 0, mw, mh), sf);
                        }
                        if (fi == 3)
                        {
                            // 模板体：横切几条镂空缝，更像喷字模板
                            for (int k = 1; k <= 2; ++k)
                            {
                                int yy = mh * k / 3;
                                for (int dy = -2; dy <= 2; ++dy) { int y2 = yy + dy; if (y2 < 0 || y2 >= mh) continue; for (int x = 0; x < mw; ++x) bmp.SetPixel(x, y2, Color.Black); }
                            }
                        }
                        pendingEtchMask = MaskFromBitmap(bmp); pendingMw = mw; pendingMh = mh;
                        pendingEtchW = etchSize; pendingEtchRot = etchAngle + etchRot;
                        pendingEtchDepth = 1.2f * (etchConvex ? -1f : 1f);
                        pendingEtchLabel = "刻字";
                        txtCanvasStatus.Set("刻字已准备好：请在模型上点击要落字的位置（再点一次按钮取消）。");
                    }
                }
            }
        }
        void DoEtchTextWith(string s, float widthPx)
        {
            if (ctx == IntPtr.Zero || !HasModel() || string.IsNullOrEmpty(s)) return;
            int fi = Math.Max(0, Math.Min(EtchFontFamilies.Length - 1, etchFont));
            FontStyle fs = (fi == 0 || fi == 1) ? FontStyle.Bold : FontStyle.Regular;
            using (Bitmap tmp = new Bitmap(1, 1))
            using (Graphics tg = Graphics.FromImage(tmp))
            using (Font f = new Font(EtchFontFamilies[fi], 64, fs, GraphicsUnit.Pixel))
            {
                SizeF sz = tg.MeasureString(s, f);
                int mw = Math.Max(64, Math.Min(1024, (int)Math.Ceiling(sz.Width) + 16));
                int mh = Math.Max(64, Math.Min(512, (int)Math.Ceiling(sz.Height) + 16));
                using (Bitmap bmp = new Bitmap(mw, mh, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Black); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(s, f, Brushes.White, new RectangleF(0, 0, mw, mh), sf);
                    }
                    byte[] mask = MaskFromBitmap(bmp);
                    int ok = Wt.wt_etch_mask(ctx, mw, mh, mask, 0.5f, 0.5f, widthPx, etchAngle + etchRot, 1.2f * (etchConvex ? -1f : 1f));
                    if (ok != 0) { Wt.wt_render(ctx); RefreshLayers(true); SyncUndo(); if (view2D || board.Visible) board.Reload(); }
                }
            }
        }
        void DoEtchImage()
        {
            if (ctx == IntPtr.Zero || !HasModel()) return;
            if (pendingEtchMask != null && pendingEtchLabel == "刻图") { pendingEtchMask = null; pendingEtchLabel = ""; txtCanvasStatus.Set("已取消落图。"); return; }
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择刻蚀图片（PNG 透明底最佳）";
                dlg.Filter = "图片 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (Bitmap src = new Bitmap(dlg.FileName))
                    {
                        pendingEtchMask = MaskFromBitmap(src); pendingMw = src.Width; pendingMh = src.Height;
                        pendingEtchW = etchSize; pendingEtchRot = etchAngle + etchRot;
                        pendingEtchDepth = 1.2f * (etchConvex ? -1f : 1f);
                        pendingEtchLabel = "刻图";
                        txtCanvasStatus.Set("刻图图片已准备好：请在模型上点击要落图的位置（再点一次按钮取消）。");
                    }
                }
                catch (Exception ex) { Info("读取图片失败：" + ex.Message); }
            }
        }
        void PickEtchColor()
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.Color = etchColorPick; dlg.FullOpen = true;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    etchColorPick = dlg.Color;
                    if (!etchColorOn) etchColorOn = true;
                    PushDynamics(); LayoutUi();
                }
            }
        }
        void ToggleWxRegion()
        {
            wxRegionOnly = !wxRegionOnly;
            btnWxRegion.Text = "只作用于区块选区：" + (wxRegionOnly ? "开" : "关");
            btnWxRegion.On = wxRegionOnly; btnWxRegion.Invalidate();
            if (ctx != IntPtr.Zero) Wt.wt_set_effect_region_only(ctx, wxRegionOnly ? 1 : 0);
        }
        void SyncScopeControls()
        {
            if (btnDecalScope != null) { btnDecalScope.Text = decalScopeSingle ? "落点方式：单面绘制（截断片外）" : "落点方式：共享 UV"; btnDecalScope.On = decalScopeSingle; btnDecalScope.Invalidate(); }
            if (cbDecalScope3 != null)
            {
                int want = decalScopeSingle ? 1 : 0;
                if (cbDecalScope3.SelectedIndex != want) { syncingScope = true; try { cbDecalScope3.SelectedIndex = want; } finally { syncingScope = false; } }
            }
        }
        void ToggleDecalScope()
        {
            decalScopeSingle = !decalScopeSingle;
            if (ctx != IntPtr.Zero) Wt.wt_decal_set_scope(ctx, decalScopeSingle ? 1 : 0);
            SyncScopeControls();
            txtCanvasStatus.Set(decalScopeSingle ? "贴合方式：单面绘制（只保留落点这块连续装甲，碰到共用 UV 面直接截掉）" : "贴合方式：共享 UV（原版，贴花可跨共用面/相邻装甲）");
            LayoutUi();
        }
        void ToggleContinuous()
        {
            continuousPaint = !continuousPaint;
            btnContinuous.On = continuousPaint;
            btnContinuous.Invalidate();
            PushDynamics();
        }
        void ToggleSelMode()
        {
            if (!HasModel()) return;
            if (!view2D) SwitchView(true);
            selMode = !selMode;
            board.selMode = selMode;
            if (!selMode && board.hasSel)
            {
                board.hasSel = false;
                if (ctx != IntPtr.Zero) Wt.wt_sel_clear(ctx);
            }
            btnSelRail.On = selMode; btnSelRail.Invalidate();
            board.Invalidate();
            if (selMode) txtCanvasStatus.Set("2D 贴图 · 选区模式：按住左键拖出矩形选区");
            else txtCanvasStatus.Set("2D 贴图 · 左键绘制");
        }
        void ClearSelection()
        {
            if (ctx != IntPtr.Zero) Wt.wt_sel_clear(ctx);
            board.hasSel = false; board.Invalidate();
            if (layerList != null) SyncLayerProps();
        }
        void MaskFromSelection()
        {
            int idx = layerList.SelectedIndex;
            if (ctx == IntPtr.Zero || idx < 1) { Info("先在图层列表里选一个涂装层。"); return; }
            if (Wt.wt_layer_mask_from_sel(ctx, idx) == 0) { Info("先在 2D 贴图视图点左侧工具轨「选区」，拖出一块矩形选区，再点「选区→蒙版」。"); return; }
            Wt.wt_render(ctx); RefreshLayers(true); SyncLayerProps();
            if (board.Visible) board.Reload();
        }
        void MaskToggle()
        {
            int idx = layerList.SelectedIndex;
            if (ctx == IntPtr.Zero || idx < 1 || Wt.wt_layer_mask_has(ctx, idx) == 0) { Info("当前图层还没有蒙版（先用选区→蒙版创建）。"); return; }
            int cur = Wt.wt_layer_mask_get_enabled(ctx, idx);
            Wt.wt_layer_mask_enabled(ctx, idx, cur != 0 ? 0 : 1);
            Wt.wt_render(ctx); RefreshLayers(true); SyncLayerProps();
            if (board.Visible) board.Reload();
        }
        void MaskInvert()
        {
            int idx = layerList.SelectedIndex;
            if (ctx == IntPtr.Zero || idx < 1 || Wt.wt_layer_mask_has(ctx, idx) == 0) { Info("当前图层还没有蒙版。"); return; }
            Wt.wt_layer_mask_invert(ctx, idx);
            Wt.wt_render(ctx); RefreshLayers(true); SyncLayerProps();
            if (board.Visible) board.Reload();
        }
        void MaskDelete()
        {
            int idx = layerList.SelectedIndex;
            if (ctx == IntPtr.Zero || idx < 1) return;
            Wt.wt_layer_mask_delete(ctx, idx);
            Wt.wt_render(ctx); RefreshLayers(true); SyncLayerProps();
            if (board.Visible) board.Reload();
        }
        void ApplyDecalFx()
        {
            if (ctx == IntPtr.Zero) return;
            Wt.wt_decal_set_flip(ctx, decalFlipH ? 1 : 0, decalFlipV ? 1 : 0);
            Wt.wt_decal_set_tint(ctx, decalTintOn ? 1 : 0, decalTintColor.R, decalTintColor.G, decalTintColor.B);
            Wt.wt_decal_set_tint2(ctx, decalTintOn ? 1 : 0, decalTintColor.R, decalTintColor.G, decalTintColor.B, decalTintOutColor.R, decalTintOutColor.G, decalTintOutColor.B);
        }
        void ToggleDecalFlip(bool horizontal)
        {
            if (horizontal) decalFlipH = !decalFlipH; else decalFlipV = !decalFlipV;
            btnDecalFlipH.On = decalFlipH; btnDecalFlipV.On = decalFlipV;
            btnDecalFlipH.Invalidate(); btnDecalFlipV.Invalidate();
            ApplyDecalFx();
        }
        void ToggleDecalTint() { ToggleDecalTint(!decalTintOn); }
        void ToggleDecalTint(bool on)
        {
            decalTintOn = on;
            btnDecalTint.Text = "染色：" + (decalTintOn ? "开" : "关");
            btnDecalTint.On = decalTintOn; btnDecalTint.Invalidate();
            ApplyDecalFx();
        }
        void PickDecalTintColor()
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.Color = decalTintColor; dlg.FullOpen = true;
                if (dlg.ShowDialog(this) == DialogResult.OK) { decalTintColor = dlg.Color; btnDecalTintColor.Invalidate(); if (decalTintOn) ApplyDecalFx(); }
            }
        }
        void PickDecalTintOutColor()
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.Color = decalTintOutColor; dlg.FullOpen = true;
                if (dlg.ShowDialog(this) == DialogResult.OK) { decalTintOutColor = dlg.Color; btnDecalTintOut.Invalidate(); if (decalTintOn) ApplyDecalFx(); }
            }
        }
        void ApplyPlaceTint()
        {
            if (ctx == IntPtr.Zero || selPlace < 0) { Info("先在落点列表里选中一个落点。"); return; }
            if (Wt.wt_decal_place_set_tint(ctx, selPlace, 1, decalTintColor.R, decalTintColor.G, decalTintColor.B, decalTintOutColor.R, decalTintOutColor.G, decalTintOutColor.B) == 0) { Info("应用配色失败。"); return; }
            RefreshPlaces(); RefreshLayers(false);
            if (view2D || board.Visible) board.Reload();
        }
        void ResetPlaceTint()
        {
            if (ctx == IntPtr.Zero || selPlace < 0) { Info("先在落点列表里选中一个落点。"); return; }
            Wt.wt_decal_place_set_tint(ctx, selPlace, 0, 0, 0, 0, 0, 0, 0);
            RefreshPlaces(); RefreshLayers(false);
            if (view2D || board.Visible) board.Reload();
        }
        void TogglePlaceFlipV()
        {
            if (ctx == IntPtr.Zero || selPlace < 0) return;
            float u, v, wpx, rot, op; int flags, slot;
            if (Wt.wt_decal_place_get(ctx, selPlace, out u, out v, out wpx, out rot, out op, out flags, out slot) == 0) return;
            Wt.wt_decal_place_set(ctx, selPlace, u, v, wpx, rot, op, flags ^ 4);
            RefreshPlaces(); RefreshLayers(false);
            if (view2D || board.Visible) board.Reload();
        }
        void ToggleDualView()
        {
            if (!HasModel()) return;
            dualView = !dualView;
            if (ctx != IntPtr.Zero) Wt.wt_set_auto_render(ctx, 1);
            if (dualView)
            {
                view2D = false; tabBoard.On = false; tabThree.On = true; tabBoard.Invalidate(); tabThree.Invalidate();
                board.slot = Math.Max(0, Wt.wt_slot_active(ctx));
                board.Reload();
            }
            LayoutUi();
            if (ctx != IntPtr.Zero) Wt.wt_render(ctx);
        }

        string PromptText(string title, string initial)
        {
            using (Form f = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(360, 118), BackColor = Th.Rgb(0x12, 0x17, 0x1f), ForeColor = Th.Text, Font = Th.FSmall, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false })
            {
                TextBox tb = new TextBox { Text = initial ?? "", BorderStyle = BorderStyle.FixedSingle, BackColor = Th.Rgb(0x0d, 0x10, 0x15), ForeColor = Th.Text, MaxLength = 40, Bounds = new Rectangle(16, 18, 328, 26) };
                Btn ok = MakeBtn(f, "确定", BtnKind.SmallPrimary, () => { f.DialogResult = DialogResult.OK; f.Close(); });
                Btn cancel = MakeBtn(f, "取消", BtnKind.Small, () => { f.DialogResult = DialogResult.Cancel; f.Close(); });
                ok.SetBounds(182, 70, 74, 26); cancel.SetBounds(264, 70, 74, 26);
                f.Controls.Add(tb); f.Controls.Add(ok); f.Controls.Add(cancel);
                tb.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { f.DialogResult = DialogResult.OK; f.Close(); } else if (e.KeyCode == Keys.Escape) { f.DialogResult = DialogResult.Cancel; f.Close(); } };
                f.Shown += (s, e) => { tb.Focus(); tb.SelectAll(); };
                return f.ShowDialog(this) == DialogResult.OK ? tb.Text.Trim() : null;
            }
        }
        void RenameLayer(int idx)
        {
            if (ctx == IntPtr.Zero || idx < 1) return;
            string ckey = Wt.wt_slot_active(ctx) + ":" + idx;
            string cur = layerNames.ContainsKey(ckey) ? layerNames[ckey] : ("涂装 " + idx);
            string nm = PromptText("重命名图层", cur);
            if (nm == null) return;
            if (nm == "") layerNames.Remove(ckey); else layerNames[ckey] = nm;
            RefreshLayers(true);
        }
        // ---------------- 图层扩展操作 ----------------
        void AfterLayerOp(bool selectActive = true)
        {
            Wt.wt_render(ctx); RefreshLayers(true);
            if (selectActive) { int act = Wt.wt_layer_active(ctx); layerList.SelectedIndex = act; }
            SyncLayerProps();
            if (view2D) board.Reload();
            SyncUndo();
        }
        void LayerMoveUp()
        {
            int idx = layerList.SelectedIndex; if (ctx == IntPtr.Zero || idx < 1) return;
            int slot = Wt.wt_slot_active(ctx);
            int ni = Wt.wt_layer_move(ctx, idx, 1); if (ni >= 0) { LayerNamesMove(slot, idx, ni); AfterLayerOp(true); }
        }
        void LayerMoveDown()
        {
            int idx = layerList.SelectedIndex; if (ctx == IntPtr.Zero || idx < 1) return;
            int slot = Wt.wt_slot_active(ctx);
            int ni = Wt.wt_layer_move(ctx, idx, -1); if (ni >= 0) { LayerNamesMove(slot, idx, ni); AfterLayerOp(true); }
        }
        void LayerMerge()
        {
            int idx = layerList.SelectedIndex; if (ctx == IntPtr.Zero || idx < 1) return;
            if (idx == 1 && Wt.wt_layer_painted(ctx, 1) == 0) { Info("当前涂装层是空的，没有可合并的内容。"); return; }
            int slot = Wt.wt_slot_active(ctx);
            if (Wt.wt_layer_merge_down(ctx, idx) != 0) { LayerNamesShiftRemove(slot, idx); AfterLayerOp(true); }
        }
        void LayerToggleAlpha()
        {
            int idx = layerList.SelectedIndex; if (ctx == IntPtr.Zero || idx < 1) return;
            Wt.wt_layer_set_alpha_lock(ctx, idx, Wt.wt_layer_get_alpha_lock(ctx, idx) != 0 ? 0 : 1);
            RefreshLayers(true); SyncLayerProps(); btnLAlpha.Invalidate();
        }
        void LayerToggleSolo()
        {
            int idx = layerList.SelectedIndex; if (ctx == IntPtr.Zero || idx < 1) return;
            Wt.wt_layer_set_solo(ctx, idx);
            Wt.wt_render(ctx); RefreshLayers(true); SyncLayerProps();
            if (view2D) board.Reload();
        }
        void LayerClear()
        {
            int idx = layerList.SelectedIndex; if (ctx == IntPtr.Zero || idx < 1) return;
            Wt.wt_layer_clear(ctx, idx);
            AfterLayerOp(true);
        }
                string LayerKey(int slot, int idx) { return slot + ":" + idx; }
        void LayerNamesMove(int slot, int idx, int ni)
        {
            if (idx == ni) return;
            string ka = LayerKey(slot, idx), kb = LayerKey(slot, ni);
            bool ha = layerNames.ContainsKey(ka), hb = layerNames.ContainsKey(kb);
            string va = ha ? layerNames[ka] : null, vb = hb ? layerNames[kb] : null;
            if (hb) layerNames[ka] = vb; else layerNames.Remove(ka);
            if (ha) layerNames[kb] = va; else layerNames.Remove(kb);
        }
        void LayerNamesShiftRemove(int slot, int idx)
        {
            var kept = new List<KeyValuePair<string, string>>();
            var changed = new List<KeyValuePair<int, string>>();
            foreach (var kv in layerNames)
            {
                string[] p = kv.Key.Split(':');
                int sl, k;
                if (p.Length != 2 || !int.TryParse(p[0], out sl) || !int.TryParse(p[1], out k)) { kept.Add(kv); continue; }
                if (sl != slot) { kept.Add(kv); continue; }
                if (k == idx) continue;
                changed.Add(new KeyValuePair<int, string>(k > idx ? k - 1 : k, kv.Value));
            }
            layerNames.Clear();
            foreach (var kv in kept) layerNames[kv.Key] = kv.Value;
            foreach (var kv in changed) layerNames[LayerKey(slot, kv.Key)] = kv.Value;
        }
        void LayerNamesAppendNamed(int slot, int newIdx, string name)
        {
            if (!string.IsNullOrEmpty(name)) layerNames[LayerKey(slot, newIdx)] = name;
        }
        void LayerAdd() { if (ctx == IntPtr.Zero || !HasModel()) return; int ni = Wt.wt_layer_add(ctx); Wt.wt_render(ctx); RefreshLayers(true); if (view2D) { board.slot = Wt.wt_slot_active(ctx); board.Reload(); } }
        void LayerDup()
        {
            int idx = layerList.SelectedIndex;
            if (ctx == IntPtr.Zero || idx < 1) return;
            int slot = Wt.wt_slot_active(ctx);
            string baseNm = layerNames.ContainsKey(LayerKey(slot, idx)) ? layerNames[LayerKey(slot, idx)] : ("涂装 " + idx);
            Wt.wt_layer_select(ctx, idx);
            int ni = Wt.wt_layer_duplicate(ctx); Wt.wt_render(ctx);
            if (ni >= 1) LayerNamesAppendNamed(slot, ni, baseNm + " 副本");
            RefreshLayers(true);
            if (view2D) board.Reload();
        }
        void LayerDel()
        {
            int idx = layerList.SelectedIndex;
            if (ctx == IntPtr.Zero || idx < 1) return;
            int slot = Wt.wt_slot_active(ctx);
            Wt.wt_layer_delete(ctx, idx);
            LayerNamesShiftRemove(slot, idx);
            Wt.wt_render(ctx); RefreshLayers(true);
            if (view2D) board.Reload();
        }
        void DoFlip(int axis)
        {
            if (ctx == IntPtr.Zero || layerList.SelectedIndex < 1) return;
            Wt.wt_layer_select(ctx, layerList.SelectedIndex);
            Wt.wt_layer_flip(ctx, axis);
            RefreshLayers(true);
            if (view2D) board.Reload();
        }

        // ---------------- 贴花 / 旧化 ----------------
        void SyncDecalPalette()
        {
            if (ctx == IntPtr.Zero) return;
            int ir, ig, ib, or_, og, ob;
            if (Wt.wt_decal_palette(ctx, out ir, out ig, out ib, out or_, out og, out ob) != 0)
            {
                decalTintColor = Color.FromArgb(255, Math.Max(0, Math.Min(255, ir)), Math.Max(0, Math.Min(255, ig)), Math.Max(0, Math.Min(255, ib)));
                decalTintOutColor = Color.FromArgb(255, Math.Max(0, Math.Min(255, or_)), Math.Max(0, Math.Min(255, og)), Math.Max(0, Math.Min(255, ob)));
                if (btnDecalTintColor != null) btnDecalTintColor.Invalidate();
                if (btnDecalTintOut != null) btnDecalTintOut.Invalidate();
            }
        }
        void SyncDecalLabels()
        {
            string nm = string.IsNullOrEmpty(decalName) ? "未选择贴花" : (decalName + " · " + decalRot + "°");
            lblDecalName.Set(nm);
            lblDecalName2.Set(string.IsNullOrEmpty(decalName) ? "未选择贴花（PNG / JPG，透明底最佳）" : (decalName + " · 旋转 " + decalRot + "°"));
        }
        bool PickDecalFile()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择贴花图片（PNG / JPG，透明底最佳）";
                dlg.Filter = "图片 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp";
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                if (ctx == IntPtr.Zero) return false;
                if (Wt.wt_decal_load(ctx, dlg.FileName) == 0)
                {
                    MessageBox.Show(this, "贴花加载失败：" + Wt.LastError(), "贴花", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
                decalPath = dlg.FileName; decalName = Path.GetFileName(dlg.FileName);
                Wt.wt_decal_set_rot(ctx, decalRot);
                SyncDecalPalette();
                ApplyDecalFx();
                SyncDecalLabels();
                return true;
            }
        }
        void ApplyWeather()
        {
            if (ctx == IntPtr.Zero || !HasModel()) return;
            int kindUi = Math.Max(0, cbWeather.SelectedIndex); int[] kMap = { 0, 2, 4, 1, 3, 5 }; int kind = kMap[Math.Max(0, Math.Min(5, kindUi))];
            if (ctx != IntPtr.Zero) Wt.wt_set_effect_region_only(ctx, wxRegionOnly ? 1 : 0);
            if (Wt.wt_effect(ctx, kind, (float)(rowWeatherStr.Value / 100.0)) != 0)
            {
                RefreshLayers(true);
                if (view2D) board.Reload();
                SyncUndo();
            }
            else MessageBox.Show(this, "应用失败：" + Wt.LastError(), "旧化", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ---------------- 导出 ----------------
        void ExportDdsDialog()
        {
            if (!HasModel()) { Info("先打开一个模型并选中贴图槽位。"); return; }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出当前槽位 DDS";
                dlg.Filter = "DDS 贴图 (*.dds)|*.dds";
                int act = Wt.wt_slot_active(ctx);
                StringBuilder nm = new StringBuilder(160); int w, h;
                Wt.wt_slot_info(ctx, act, nm, 160, out w, out h);
                dlg.FileName = (nm.Length > 0 ? nm.ToString() : "skin") + ".dds";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (Wt.wt_export_dds(ctx, dlg.FileName, ddsFormat == 0 ? 3 : ddsFormat == 1 ? 2 : 1) != 0) Info("已导出 DDS：\n" + dlg.FileName);
                else Info("导出失败：" + Wt.LastError());
            }
        }
        void ExportFolderDialog()
        {
            if (!HasModel()) { Info("先打开一个模型并画几笔再导出。"); return; }
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择皮肤文件夹的上级目录（会在里面创建以「文件夹名」命名的皮肤目录）";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                ExportFolderTo(dlg.SelectedPath);
            }
        }
        void ExportFolderTo(string root)
        {
            PushExportOptions();
            StringBuilder od = new StringBuilder(1024);
            int files = 0;
            if (Wt.wt_export_folder(ctx, txtFolder.Text.Trim(), root, od, 1024, out files) != 0)
                Info(string.Format("已导出皮肤文件夹（{0} 个文件）：\n{1}\n\n整个文件夹放进 War Thunder\\UserSkins 即可在游戏里选择。", files, od.ToString()));
            else
                Info("导出失败：" + Wt.LastError());
        }
        void ExportPngDialog()
        {
            if (!HasModel()) { Info("先打开模型并选中槽位。"); return; }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "另存当前槽位为 PNG";
                dlg.Filter = "PNG 图片 (*.png)|*.png";
                int act = Wt.wt_slot_active(ctx);
                StringBuilder nm = new StringBuilder(160); int w, h;
                Wt.wt_slot_info(ctx, act, nm, 160, out w, out h);
                dlg.FileName = (nm.Length > 0 ? nm.ToString() : "slot") + ".png";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Wt.wt_grab_slot_bgra(ctx, act, null, 0, out w, out h);
                if (w > 0 && h > 0)
                {
                    byte[] tmp = new byte[w * h * 4];
                    if (Wt.wt_grab_slot_bgra(ctx, act, tmp, tmp.Length, out w, out h) != 0)
                    {
                        using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                        {
                            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                            for (int y = 0; y < h; ++y) Marshal.Copy(tmp, y * w * 4, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), w * 4);
                            bmp.UnlockBits(bd);
                            bmp.Save(dlg.FileName, ImageFormat.Png);
                        }
                        Info("已保存 PNG：\n" + dlg.FileName);
                    }
                }
            }
        }
        string FindUserSkins()
        {
            try
            {
                string steam = "";
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) { if (k != null) steam = k.GetValue("SteamPath") as string; }
                List<string> roots = new List<string>();
                if (!string.IsNullOrEmpty(steam)) roots.Add(steam.Replace('/', '\\'));
                foreach (string r in new List<string>(roots))
                {
                    string vdf = Path.Combine(r, "steamapps\\libraryfolders.vdf");
                    if (File.Exists(vdf))
                    {
                        try
                        {
                            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                            {
                                string p = m.Groups[1].Value.Replace("\\\\", "\\");
                                if (!roots.Contains(p)) roots.Add(p);
                            }
                        }
                        catch { }
                    }
                }
                foreach (string r in roots)
                {
                    string us = Path.Combine(r, @"steamapps\common\War Thunder\UserSkins");
                    if (Directory.Exists(us)) return us;
                }
            }
            catch { }
            return "";
        }
        void ExportToUserSkins()
        {
            if (!HasModel()) { Info("先打开模型并画几笔再导出。"); return; }
            string us = FindUserSkins();
            if (us == "")
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "没自动找到 War Thunder\\UserSkins，请手动选择该目录";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    us = dlg.SelectedPath;
                }
            }
            ExportFolderTo(us);
        }

        // ---------------- 导出 / 工程 / 贴图总览 / 预设贴画（v3 移植） ----------------
        void ExportZipDialog()
        {
            if (!HasModel()) { Info("先打开模型并画几笔再导出。"); return; }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出皮肤 ZIP";
                dlg.Filter = "ZIP 压缩包 (*.zip)|*.zip";
                dlg.FileName = (txtFolder.Text.Trim() == "" ? "user_skin" : txtFolder.Text.Trim()) + ".zip";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string tmpRoot = Path.Combine(Path.GetTempPath(), "wt_zip_" + Guid.NewGuid().ToString("N"));
                try
                {
                    PushExportOptions();
                    Directory.CreateDirectory(tmpRoot);
                    StringBuilder od = new StringBuilder(1024); int files = 0;
                    if (Wt.wt_export_folder(ctx, txtFolder.Text.Trim(), tmpRoot, od, 1024, out files) == 0) { Info("导出失败：" + Wt.LastError()); return; }
                    if (File.Exists(dlg.FileName)) File.Delete(dlg.FileName);
                    ZipFile.CreateFromDirectory(od.ToString(), dlg.FileName, CompressionLevel.Optimal, true);
                    Info("已导出 ZIP：\n" + dlg.FileName);
                }
                catch (Exception ex) { Info("导出 ZIP 失败：" + ex.Message); }
                finally { try { Directory.Delete(tmpRoot, true); } catch { } }
            }
        }
        void ExportBlkOnlyDialog()
        {
            if (!HasModel()) { Info("先打开模型并选择模板。"); return; }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "只导出 BLK";
                dlg.Filter = "BLK 模板 (*.blk)|*.blk";
                string stem = !string.IsNullOrEmpty(templateName) ? Path.GetFileNameWithoutExtension(templateName) : modelName;
                dlg.FileName = (stem == null ? "user_skin" : stem) + ".blk";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string tmpRoot = Path.Combine(Path.GetTempPath(), "wt_blk_" + Guid.NewGuid().ToString("N"));
                try
                {
                    PushExportOptions();
                    Directory.CreateDirectory(tmpRoot);
                    StringBuilder od = new StringBuilder(1024); int files = 0;
                    if (Wt.wt_export_folder(ctx, txtFolder.Text.Trim(), tmpRoot, od, 1024, out files) == 0) { Info("导出失败：" + Wt.LastError()); return; }
                    string blk = null; try { string[] fs = Directory.GetFiles(od.ToString(), "*.blk"); if (fs.Length > 0) blk = fs[0]; } catch { }
                    if (blk == null) { Info("未生成 BLK 文件（可能还没匹配到模板）。"); return; }
                    File.Copy(blk, dlg.FileName, true);
                    Info("已导出 BLK：\n" + dlg.FileName);
                }
                catch (Exception ex) { Info("导出 BLK 失败：" + ex.Message); }
                finally { try { Directory.Delete(tmpRoot, true); } catch { } }
            }
        }
        void ExportViewShotDialog()
        {
            if (ctx == IntPtr.Zero || !HasModel()) { Info("先打开模型。"); return; }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "保存当前 3D 视口截图";
                dlg.Filter = "PNG 图片 (*.png)|*.png";
                dlg.FileName = (string.IsNullOrEmpty(modelName) ? "viewport" : modelName) + "_viewport.png";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Wt.wt_render(ctx);
                if (Wt.wt_save_png(ctx, dlg.FileName) != 0) Info("已保存视口截图：\n" + dlg.FileName);
                else Info("截图失败：" + Wt.LastError());
            }
        }
        void CopyGltfResources(string gltfPath, string dstDir)
        {
            try
            {
                string srcDir = Path.GetDirectoryName(gltfPath) ?? ".";
                string json = File.ReadAllText(gltfPath, Encoding.UTF8);
                foreach (Match mm in Regex.Matches(json, "\"uri\"\\s*:\\s*\"([^\"]+)\""))
                {
                    string uri = mm.Groups[1].Value;
                    if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                    string rel = Uri.UnescapeDataString(uri).Replace('/', Path.DirectorySeparatorChar).TrimStart('\\', '/');
                    if (rel.Contains("..")) rel = Path.GetFileName(rel);
                    string src = Path.Combine(srcDir, rel);
                    if (!File.Exists(src)) continue;
                    string dst = Path.Combine(dstDir, rel);
                    string dd = Path.GetDirectoryName(dst);
                    if (!string.IsNullOrEmpty(dd)) Directory.CreateDirectory(dd);
                    File.Copy(src, dst, true);
                }
            }
            catch { }
        }
        void AutoSaveTick()
        {
            if (!autoSaveOn || ctx == IntPtr.Zero || !HasModel() || string.IsNullOrEmpty(modelPath)) return;
            if (!File.Exists(modelPath)) return;
            int stamp = Wt.wt_undo_count(ctx) * 31 + Wt.wt_slot_count(ctx) * 7 + Wt.wt_layer_count(ctx);
            if (stamp == autoSaveStamp) return;
            SaveProjectTo(autoSavePath, true);
            autoSaveStamp = stamp;
        }
        void ToggleAutoSave()
        {
            autoSaveOn = !autoSaveOn;
            btnAutoSave.Text = "自动保存：" + (autoSaveOn ? "开" : "关");
            btnAutoSave.On = autoSaveOn; btnAutoSave.Invalidate();
            if (autoSaveOn) { autoSaveStamp = -1; AutoSaveTick(); }
        }
        void RestoreAutoSave()
        {
            if (ctx == IntPtr.Zero) return;
            if (string.IsNullOrEmpty(autoSavePath) || !File.Exists(autoSavePath)) { Info("还没有自动保存记录（打开模型并绘制后每 30 秒自动保存一次）。"); return; }
            LoadProjectFrom(autoSavePath, true);
        }
        bool SaveProjectTo(string path, bool silent)
        {
            if (ctx == IntPtr.Zero || !HasModel() || string.IsNullOrEmpty(modelPath)) return false;
            string tmpDir = Path.Combine(Path.GetTempPath(), "wt_proj_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmpDir);
                bool isGltf = modelPath.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase);
                File.Copy(modelPath, Path.Combine(tmpDir, isGltf ? "model.gltf" : "model.glb"), true);
                if (isGltf) CopyGltfResources(modelPath, tmpDir);
                if (!string.IsNullOrEmpty(templatePath) && File.Exists(templatePath)) File.Copy(templatePath, Path.Combine(tmpDir, "template.blk"), true);
                int n = Wt.wt_slot_count(ctx);
                StringBuilder meta = new StringBuilder();
                meta.AppendLine("WTProj=1");
                meta.AppendLine("modelName=" + (modelName ?? ""));
                meta.AppendLine("templateName=" + (templateName ?? ""));
                meta.AppendLine("folder=" + txtFolder.Text.Trim());
                meta.AppendLine("slots=" + n);
                for (int i = 0; i < n; ++i)
                {
                    string fn = "slot_" + i + ".png";
                    if (Wt.wt_save_slot_png(ctx, i, Path.Combine(tmpDir, fn)) != 0) meta.AppendLine("slot=" + i + "=" + fn + "|" + Uri.EscapeDataString(SlotName(i)));
                }
                File.WriteAllText(Path.Combine(tmpDir, "project.txt"), meta.ToString(), Encoding.UTF8);
                string zipPath = Path.Combine(Path.GetTempPath(), "wt_out_" + Guid.NewGuid().ToString("N") + ".wtproj");
                ZipFile.CreateFromDirectory(tmpDir, zipPath, silent ? CompressionLevel.Fastest : CompressionLevel.Optimal, false);
                string dirp = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dirp)) Directory.CreateDirectory(dirp);
                File.Copy(zipPath, path, true);
                try { File.Delete(zipPath); } catch { }
                if (!silent) Info("工程已保存：\n" + path);
                return true;
            }
            catch (Exception ex) { if (!silent) Info("保存工程失败：" + ex.Message); return false; }
            finally { try { Directory.Delete(tmpDir, true); } catch { } }
        }
        void SaveProjectDialog()
        {
            if (ctx == IntPtr.Zero || !HasModel() || string.IsNullOrEmpty(modelPath)) { Info("先打开模型并绘制后再保存工程。"); return; }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "保存工程文件";
                dlg.Filter = "涂装工坊工程 (*.wtproj)|*.wtproj";
                dlg.FileName = (string.IsNullOrEmpty(modelName) ? "project" : modelName) + ".wtproj";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                SaveProjectTo(dlg.FileName, false);
            }
        }
        void LoadProjectDialog()
        {
            if (ctx == IntPtr.Zero) return;
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "打开工程文件";
                dlg.Filter = "涂装工坊工程 (*.wtproj)|*.wtproj";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                LoadProjectFrom(dlg.FileName, false);
            }
        }
        bool LoadProjectFrom(string path, bool silent)
        {
            if (ctx == IntPtr.Zero) return false;
            string persistDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WTcoating", "loaded_project");
            try
            {
                if (Directory.Exists(persistDir)) Directory.Delete(persistDir, true);
                Directory.CreateDirectory(persistDir);
                ZipFile.ExtractToDirectory(path, persistDir);
                string metaPath = Path.Combine(persistDir, "project.txt");
                if (!File.Exists(metaPath)) { if (!silent) Info("工程文件损坏：缺少 project.txt"); return false; }
                string[] lines = File.ReadAllLines(metaPath, Encoding.UTF8);
                string pName = "", pTpl = "", pFolder = "";
                List<string[]> slots = new List<string[]>();
                foreach (string raw in lines)
                {
                    string ln = raw.Trim();
                    if (ln.StartsWith("modelName=")) pName = ln.Substring(10);
                    else if (ln.StartsWith("templateName=")) pTpl = ln.Substring(13);
                    else if (ln.StartsWith("folder=")) pFolder = ln.Substring(7);
                    else if (ln.StartsWith("slot="))
                    {
                        string v = ln.Substring(5);
                        int eq = v.IndexOf('='); if (eq < 0) continue;
                        string idxS = v.Substring(0, eq); string rest = v.Substring(eq + 1);
                        int bar = rest.IndexOf('|');
                        string fn = bar >= 0 ? rest.Substring(0, bar) : rest;
                        slots.Add(new string[] { idxS, fn });
                    }
                }
                string glb = Path.Combine(persistDir, "model.glb");
                if (!File.Exists(glb)) glb = Path.Combine(persistDir, "model.gltf");
                if (!File.Exists(glb)) { if (!silent) Info("工程文件损坏：缺少模型 model.glb / model.gltf"); return false; }
                if (Wt.wt_load_glb(ctx, glb) == 0) { if (!silent) Info("工程模型加载失败：" + Wt.LastError()); return false; }
                modelPath = glb; modelName = string.IsNullOrEmpty(pName) ? "project" : pName;
                templateName = ""; templatePath = "";
                string tpl = Path.Combine(persistDir, "template.blk");
                if (File.Exists(tpl) && Wt.wt_load_blk_template(ctx, tpl) != 0) { templatePath = tpl; templateName = string.IsNullOrEmpty(pTpl) ? "template.blk" : pTpl; }
                foreach (string[] sl in slots)
                {
                    int si; if (!int.TryParse(sl[0], out si)) continue;
                    string png = Path.Combine(persistDir, sl[1]);
                    if (File.Exists(png)) ImportSlotPng(si, png);
                }
                if (!string.IsNullOrEmpty(pFolder)) txtFolder.Text = pFolder;
                Wt.wt_render(ctx);
                RefreshAfterModelChange();
                autoSaveStamp = -1;
                if (!silent) Info("已打开工程：" + Path.GetFileName(path));
                return true;
            }
            catch (Exception ex) { if (!silent) Info("打开工程失败：" + ex.Message); return false; }
        }
        void ImportSlotPng(int slot, string pngPath)
        {
            try
            {
                using (Bitmap src = new Bitmap(pngPath))
                using (Bitmap bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp)) { g.DrawImage(src, 0, 0, src.Width, src.Height); }
                    int w = bmp.Width, h = bmp.Height;
                    byte[] px = new byte[w * h * 4];
                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    for (int y = 0; y < h; ++y) Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), px, y * w * 4, w * 4);
                    bmp.UnlockBits(bd);
                    Wt.wt_import_slot_bgra(ctx, slot, w, h, px);
                }
            }
            catch { }
        }
        void OpenTexOverview()
        {
            if (ctx == IntPtr.Zero || !HasModel()) { Info("先打开模型。"); return; }
            int n = Wt.wt_slot_count(ctx);
            using (Form f = new Form())
            {
                f.Text = "模型贴图总览 · 双击切换槽位";
                f.BackColor = Th.Panel; f.ForeColor = Th.Text; f.Font = Th.FBase;
                f.ClientSize = new Size(Th.S(700), Th.S(480));
                f.StartPosition = FormStartPosition.CenterParent; f.MinimizeBox = false; f.MaximizeBox = false;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                ImageList il = new ImageList { ImageSize = new Size(Th.S(96), Th.S(96)), ColorDepth = ColorDepth.Depth32Bit };
                ListView lv = new ListView();
                lv.BackColor = Th.Panel2; lv.ForeColor = Th.Text; lv.BorderStyle = BorderStyle.None;
                lv.View = View.LargeIcon; lv.LargeImageList = il; lv.MultiSelect = false;
                lv.SetBounds(Th.S(12), Th.S(12), Th.S(676), Th.S(400)); f.Controls.Add(lv);
                int active = Wt.wt_slot_active(ctx);
                for (int i = 0; i < n; ++i)
                {
                    int w = 0, h = 0;
                    if (Wt.wt_grab_slot_bgra(ctx, i, null, 0, out w, out h) == 0) continue;
                    byte[] tmp = new byte[w * h * 4];
                    if (Wt.wt_grab_slot_bgra(ctx, i, tmp, tmp.Length, out w, out h) == 0) continue;
                    using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                    {
                        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                        for (int y = 0; y < h; ++y) Marshal.Copy(tmp, y * w * 4, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), w * 4);
                        bmp.UnlockBits(bd);
                        il.Images.Add(i.ToString(), new Bitmap(bmp, Th.S(96), Th.S(96)));
                    }
                    ListViewItem it = new ListViewItem(SlotName(i) + (i == active ? " ★" : ""), i.ToString()) { Tag = i };
                    lv.Items.Add(it);
                }
                Button ok = new Button { Text = "切换到此槽位", BackColor = Th.Accent, ForeColor = Th.Rgb(0x1a, 0x0b, 0x00), FlatStyle = FlatStyle.Flat };
                ok.FlatAppearance.BorderSize = 0; ok.SetBounds(Th.S(12), Th.S(426), Th.S(150), Th.S(34)); f.Controls.Add(ok);
                Button cancel = new Button { Text = "关闭", BackColor = Th.Panel2, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
                cancel.FlatAppearance.BorderSize = 0; cancel.SetBounds(Th.S(172), Th.S(426), Th.S(90), Th.S(34)); f.Controls.Add(cancel);
                f.AcceptButton = ok; f.CancelButton = cancel;
                int pickSlot = -1;
                ok.Click += (s, e) => { if (lv.SelectedItems.Count > 0) { pickSlot = (int)lv.SelectedItems[0].Tag; f.DialogResult = DialogResult.OK; f.Close(); } };
                lv.DoubleClick += (s, e) => { if (lv.SelectedItems.Count > 0) ok.PerformClick(); };
                if (f.ShowDialog(this) == DialogResult.OK && pickSlot >= 0) SelectSlot(pickSlot);
            }
        }
        // ---- 预设贴画 / 贴花库（内置生成，无需外部文件） ----
        // ---- 预设贴画 / 贴花库（v18 完整移植：46 个原版矢量预设 + 搜索/分类/随机 + 自定义文字颜色 + 本地贴花） ----
        class LibItem
        {
            public string Name, Cat, Tags, Path, Key;
            public bool Local;
        }
        public static string EnsurePresetDecal(int index) { return PresetLibrary.Ensure(index); }
        public static int PresetCount { get { return PresetLibrary.Defs.Count; } }
        public static string[] PresetNames { get { return PresetLibrary.Defs.ConvertAll(d => d.Name).ToArray(); } }

        void OpenPresetDecalDialog()
        {
            if (ctx == IntPtr.Zero) return;
            using (Form f = new Form())
            {
                f.Text = "贴花库 · 预设贴画 / 自定义文字 / 我的贴花（双击应用）";
                f.BackColor = Th.Panel; f.ForeColor = Th.Text; f.Font = Th.FBase;
                f.ClientSize = new Size(Th.S(780), Th.S(590));
                f.StartPosition = FormStartPosition.CenterParent; f.MinimizeBox = false; f.MaximizeBox = false;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;

                Color inpBg = Th.Rgb(0x0d, 0x10, 0x15);
                Label lblSearch = new Label { Text = "搜索", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true };
                lblSearch.Location = new Point(Th.S(14), Th.S(18)); f.Controls.Add(lblSearch);
                TextBox tbSearch = new TextBox { BackColor = inpBg, ForeColor = Th.Text, BorderStyle = BorderStyle.FixedSingle, Font = Th.FSmall };
                tbSearch.SetBounds(Th.S(56), Th.S(14), Th.S(190), Th.S(26)); f.Controls.Add(tbSearch);
                Label lblCat = new Label { Text = "分类", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true };
                lblCat.Location = new Point(Th.S(258), Th.S(18)); f.Controls.Add(lblCat);
                ComboBox cbCat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = inpBg, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, Font = Th.FSmall };
                cbCat.Items.AddRange(new object[] { "全部", "标识", "数字", "字母", "警示", "战术", "自定义", "本地" });
                cbCat.SelectedIndex = 0; cbCat.SetBounds(Th.S(300), Th.S(13), Th.S(110), Th.S(26)); f.Controls.Add(cbCat);
                Button btnRandom = new Button { Text = "随机一张", BackColor = Th.Panel2, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, Font = Th.FSmall };
                btnRandom.FlatAppearance.BorderSize = 0; btnRandom.SetBounds(Th.S(422), Th.S(12), Th.S(92), Th.S(28)); f.Controls.Add(btnRandom);
                Label lblCount = new Label { Text = "", ForeColor = Th.Dim, Font = Th.FSmall, TextAlign = ContentAlignment.MiddleRight };
                lblCount.SetBounds(Th.S(522), Th.S(16), Th.S(244), Th.S(20)); f.Controls.Add(lblCount);

                ImageList il = new ImageList { ImageSize = new Size(Th.S(102), Th.S(102)), ColorDepth = ColorDepth.Depth32Bit };
                ListView lv = new ListView();
                lv.BackColor = Th.Panel2; lv.ForeColor = Th.Text; lv.BorderStyle = BorderStyle.None;
                lv.View = View.LargeIcon; lv.LargeImageList = il; lv.MultiSelect = false;
                lv.SetBounds(Th.S(12), Th.S(50), Th.S(756), Th.S(392)); f.Controls.Add(lv);

                List<LibItem> all = new List<LibItem>();
                HashSet<string> localPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int keySeq = 0;
                Action<LibItem> addItem = (it) =>
                {
                    it.Key = "k" + (keySeq++);
                    all.Add(it);
                    try
                    {
                        using (Bitmap src = new Bitmap(it.Path))
                        {
                            int side = Math.Min(src.Width, src.Height);
                            using (Bitmap sq = new Bitmap(side, side, PixelFormat.Format32bppArgb))
                            {
                                using (Graphics g = Graphics.FromImage(sq))
                                {
                                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    g.Clear(Color.Transparent);
                                    g.DrawImage(src, new Rectangle(0, 0, side, side), new Rectangle((src.Width - side) / 2, (src.Height - side) / 2, side, side), GraphicsUnit.Pixel);
                                }
                                il.Images.Add(it.Key, new Bitmap(sq, Th.S(102), Th.S(102)));
                            }
                        }
                    }
                    catch { }
                };

                for (int i = 0; i < PresetLibrary.Defs.Count; ++i)
                {
                    PresetDef d = PresetLibrary.Defs[i];
                    string p = PresetLibrary.Ensure(i);
                    if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                    addItem(new LibItem { Name = d.Name, Cat = d.Cat, Tags = d.Tags, Path = p });
                }
                // 本地贴花：stickers 目录下 png（可删除）
                try
                {
                    string sd = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stickers");
                    if (Directory.Exists(sd))
                        foreach (string sp in Directory.GetFiles(sd, "*.png"))
                        {
                            string sn = Path.GetFileNameWithoutExtension(sp);
                            if (sn.StartsWith("_")) continue;
                            if (all.Exists(x => string.Equals(x.Path, sp, StringComparison.OrdinalIgnoreCase))) continue;
                            LibItem li = new LibItem { Name = sn + " · 本地", Cat = "本地", Tags = "本地 我的贴花 " + sn, Path = sp, Local = true };
                            addItem(li);
                            localPaths.Add(sp);
                        }
                }
                catch { }

                List<LibItem> shown = new List<LibItem>();
                Action refresh = () =>
                {
                    string q = (tbSearch.Text ?? "").Trim().ToLowerInvariant();
                    string cat = cbCat.SelectedItem as string ?? "全部";
                    lv.BeginUpdate();
                    lv.Items.Clear();
                    shown.Clear();
                    ListViewItem first = null;
                    foreach (LibItem it in all)
                    {
                        if (cat != "全部" && it.Cat != cat) continue;
                        if (q.Length > 0)
                        {
                            string hay = (it.Name + " " + it.Cat + " " + it.Tags).ToLowerInvariant();
                            if (hay.IndexOf(q, StringComparison.Ordinal) < 0) continue;
                        }
                        ListViewItem row = new ListViewItem(it.Name, it.Key) { Tag = it };
                        lv.Items.Add(row);
                        shown.Add(it);
                        if (first == null) first = row;
                    }
                    lv.EndUpdate();
                    lblCount.Text = "显示 " + shown.Count + " / 共 " + all.Count + " 张（内置预设 " + PresetLibrary.Defs.Count + "）";
                };
                tbSearch.TextChanged += (s, e) => refresh();
                cbCat.SelectedIndexChanged += (s, e) => refresh();
                refresh();

                // 自定义文字贴花：文字（≤12 字）+ 颜色 + 生成
                Label lblCustom = new Label { Text = "自定义文字（最多 12 字）", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true };
                lblCustom.Location = new Point(Th.S(14), Th.S(456)); f.Controls.Add(lblCustom);
                TextBox tbText = new TextBox { BackColor = inpBg, ForeColor = Th.Text, BorderStyle = BorderStyle.FixedSingle, Font = Th.FSmall, MaxLength = 12 };
                tbText.SetBounds(Th.S(180), Th.S(452), Th.S(150), Th.S(26)); f.Controls.Add(tbText);
                Color textColor = Th.Rgb(0xf2, 0xf2, 0xf2);
                Button btnColor = new Button { Text = "文字颜色…", BackColor = textColor, ForeColor = Th.Rgb(0x18, 0x18, 0x18), FlatStyle = FlatStyle.Flat, Font = Th.FSmall };
                btnColor.FlatAppearance.BorderSize = 0; btnColor.SetBounds(Th.S(338), Th.S(451), Th.S(88), Th.S(28)); f.Controls.Add(btnColor);
                Button btnGen = new Button { Text = "生成文字贴花", BackColor = Th.Panel2, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, Font = Th.FSmall };
                btnGen.FlatAppearance.BorderSize = 0; btnGen.SetBounds(Th.S(434), Th.S(451), Th.S(108), Th.S(28)); f.Controls.Add(btnGen);
                Label lblGenHint = new Label { Text = "白字黑描边、带两条漏喷断口；生成后选中再点「用此贴花」即可预览/落图", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true };
                lblGenHint.Location = new Point(Th.S(550), Th.S(456)); f.Controls.Add(lblGenHint);

                btnColor.Click += (s, e) =>
                {
                    using (ColorDialog cd = new ColorDialog { Color = textColor, FullOpen = true })
                    {
                        if (cd.ShowDialog(f) == DialogResult.OK)
                        {
                            textColor = cd.Color;
                            btnColor.BackColor = textColor;
                            btnColor.ForeColor = (textColor.R + textColor.G + textColor.B > 360) ? Th.Rgb(0x18, 0x18, 0x18) : Color.White;
                        }
                    }
                };
                btnGen.Click += (s, e) =>
                {
                    string t = (tbText.Text ?? "").Trim();
                    if (t.Length == 0) { MessageBox.Show(f, "先在输入框里写要生成的文字（最多 12 个字）。", "自定义文字贴花", MessageBoxButtons.OK, MessageBoxIcon.Information); tbText.Focus(); return; }
                    string p = PresetLibrary.EnsureCustom(t, textColor);
                    if (string.IsNullOrEmpty(p) || !File.Exists(p)) { MessageBox.Show(f, "文字贴花生成失败。", "自定义文字贴花", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    LibItem li = new LibItem { Name = "自定义 · " + t, Cat = "自定义", Tags = "自定义 文字 " + t, Path = p };
                    addItem(li);
                    tbSearch.Text = "";
                    cbCat.SelectedItem = "自定义";
                    refresh();
                    foreach (ListViewItem row in lv.Items)
                    {
                        if (row.Tag == li) { row.Selected = true; row.EnsureVisible(); lv.Focus(); break; }
                    }
                };
                btnRandom.Click += (s, e) =>
                {
                    if (lv.Items.Count == 0) return;
                    int idx = new Random(Guid.NewGuid().GetHashCode()).Next(lv.Items.Count);
                    lv.Items[idx].Selected = true;
                    lv.Items[idx].EnsureVisible();
                    lv.Focus();
                };

                Button ok = new Button { Text = "用此贴花", BackColor = Th.Accent, ForeColor = Th.Rgb(0x1a, 0x0b, 0x00), FlatStyle = FlatStyle.Flat };
                ok.FlatAppearance.BorderSize = 0; ok.SetBounds(Th.S(12), Th.S(500), Th.S(130), Th.S(36)); f.Controls.Add(ok);
                Button cancel = new Button { Text = "关闭", BackColor = Th.Panel2, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
                cancel.FlatAppearance.BorderSize = 0; cancel.SetBounds(Th.S(152), Th.S(500), Th.S(90), Th.S(36)); f.Controls.Add(cancel);
                Button delLocal = new Button { Text = "删除选中本地贴花", BackColor = Th.Panel2, ForeColor = Th.Rgb(0xff, 0x9a, 0x8a), FlatStyle = FlatStyle.Flat };
                delLocal.FlatAppearance.BorderSize = 0; delLocal.SetBounds(Th.S(566), Th.S(500), Th.S(200), Th.S(36)); f.Controls.Add(delLocal);
                Label lblTip = new Label { Text = "选中后双击或点「用此贴花」载入；预设与自定义文字不会写入 stickers 文件夹", ForeColor = Th.Dim, Font = Th.FSmall, AutoSize = true };
                lblTip.Location = new Point(Th.S(256), Th.S(510)); f.Controls.Add(lblTip);

                delLocal.Click += (s, e) =>
                {
                    if (lv.SelectedItems.Count == 0) { MessageBox.Show(f, "先在列表里选中一个本地贴花。", "贴花库", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                    LibItem it = lv.SelectedItems[0].Tag as LibItem;
                    string p = it != null ? it.Path : null;
                    string lsd = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stickers");
                    try
                    {
                        string full = Path.GetFullPath(p ?? "");
                        if (it == null || !it.Local || !localPaths.Contains(p) || !full.StartsWith(Path.GetFullPath(lsd), StringComparison.OrdinalIgnoreCase))
                        { MessageBox.Show(f, "只能删除自己放进 stickers 文件夹的本地贴花，预设贴画和自定义文字不能删。", "贴花库", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                        if (MessageBox.Show(f, "删除本地贴花「" + lv.SelectedItems[0].Text + "」？此操作只删除 stickers 文件夹里的这张图。", "贴花库", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        File.Delete(full);
                        if (decalPath == full) { decalPath = ""; decalName = ""; }
                        all.Remove(it); localPaths.Remove(p);
                        refresh();
                    }
                    catch (Exception ex) { MessageBox.Show(f, "删除失败：" + ex.Message, "贴花库", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                };
                f.AcceptButton = ok; f.CancelButton = cancel;
                string chosen = null, chosenName = null;
                ok.Click += (s, e) =>
                {
                    if (lv.SelectedItems.Count == 0) return;
                    LibItem it = lv.SelectedItems[0].Tag as LibItem;
                    if (it == null) return;
                    chosen = it.Path; chosenName = it.Name;
                    f.DialogResult = DialogResult.OK; f.Close();
                };
                lv.DoubleClick += (s, e) => ok.PerformClick();
                if (f.ShowDialog(this) == DialogResult.OK && chosen != null)
                {
                    if (Wt.wt_decal_load(ctx, chosen) != 0)
                    {
                        decalPath = chosen; decalName = chosenName;
                        Wt.wt_decal_set_rot(ctx, decalRot);
                        SyncDecalPalette();
                        ApplyDecalFx();
                        SyncDecalLabels();
                        if (curTool != 6) SelectTool(6);
                    }
                    else Info("贴花加载失败：" + Wt.LastError());
                }
            }
        }

        // ---------------- 载具库 / 对话框 ----------------
        void Info(string text) { MessageBox.Show(this, text, "涂装工坊", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        void OpenVehicleLibDialog()
        {
            using (Form f = new Form())
            {
                f.Text = "载具库 · 选择载具（匹配 BLK 模板与导出命名）";
                f.BackColor = Th.Panel; f.ForeColor = Th.Text; f.Font = Th.FBase;
                f.ClientSize = new Size(Th.S(720), Th.S(520));
                f.StartPosition = FormStartPosition.CenterParent; f.MinimizeBox = false; f.MaximizeBox = false;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                TextBox tb = new TextBox { BackColor = Th.Rgb(0x0d, 0x10, 0x15), ForeColor = Th.Text, BorderStyle = BorderStyle.FixedSingle };
                tb.SetBounds(Th.S(14), Th.S(14), Th.S(692), Th.S(24)); f.Controls.Add(tb);
                Label hint = new Label { Text = "输入载具 ID / 名称 / 国家筛选，双击或选中后点「使用此载具」", ForeColor = Th.Dim, Font = Th.FSmall };
                hint.SetBounds(Th.S(14), Th.S(42), Th.S(692), Th.S(18)); f.Controls.Add(hint);
                ListBox lb = new ListBox();
                lb.BackColor = Th.Panel2; lb.ForeColor = Th.Text; lb.BorderStyle = BorderStyle.None; lb.Font = Th.FSmall;
                lb.DrawMode = DrawMode.OwnerDrawFixed; lb.ItemHeight = Th.S(24);
                lb.SetBounds(Th.S(14), Th.S(64), Th.S(692), Th.S(392)); f.Controls.Add(lb);
                Button ok = new Button { Text = "使用该载具", BackColor = Th.Accent, ForeColor = Th.Rgb(0x1a, 0x0b, 0x00), FlatStyle = FlatStyle.Flat };
                ok.FlatAppearance.BorderSize = 0; ok.SetBounds(Th.S(14), Th.S(468), Th.S(140), Th.S(34));
                Button cancel = new Button { Text = "关闭", BackColor = Th.Panel2, ForeColor = Th.Text, FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
                cancel.FlatAppearance.BorderSize = 0; cancel.SetBounds(Th.S(164), Th.S(468), Th.S(90), Th.S(34));
                f.Controls.Add(ok); f.Controls.Add(cancel);
                f.AcceptButton = ok; f.CancelButton = cancel;
                List<string[]> vehicles = LoadVehicles();
                List<string[]> shown = new List<string[]>();
                Action refresh = () =>
                {
                    string q = tb.Text.Trim().ToLowerInvariant();
                    shown.Clear(); lb.BeginUpdate(); lb.Items.Clear();
                    foreach (string[] v in vehicles)
                    {
                        if (q != "" && !(v[0] + " " + v[1] + " " + v[2] + " " + v[4]).ToLowerInvariant().Contains(q)) continue;
                        shown.Add(v);
                        lb.Items.Add(v[0] + "  ·  " + v[1] + "  ·  " + v[2] + (v[3] != "" ? " · " + v[3] : "") + ("  r" + v[5]));
                        if (shown.Count >= 500) break;
                    }
                    lb.EndUpdate();
                };
                lb.DrawItem += (s, e) =>
                {
                    if (e.Index < 0) return;
                    using (SolidBrush b = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Th.Rgb(0x24, 0x2a, 0x34) : Th.Panel2)) e.Graphics.FillRectangle(b, e.Bounds);
                    TextRenderer.DrawText(e.Graphics, lb.Items[e.Index].ToString(), Th.FSmall, new Rectangle(e.Bounds.X + Th.S(8), e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height), (e.State & DrawItemState.Selected) != 0 ? Color.White : Th.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                };
                tb.TextChanged += (s, e) => refresh();
                refresh();
                string chosen = null;
                ok.Click += (s, e) => { if (lb.SelectedIndex < 0) return; chosen = shown[lb.SelectedIndex][0]; f.DialogResult = DialogResult.OK; f.Close(); };
                lb.DoubleClick += (s, e) => { if (lb.SelectedIndex >= 0) ok.PerformClick(); };
                if (f.ShowDialog(this) == DialogResult.OK && chosen != null) ApplyVehicle(chosen);
            }
        }
        void ApplyVehicle(string id, bool quiet = false)
        {
            string tplDir = Path.Combine(dataDir, "templates\\gen");
            string tpl = null;
            if (Directory.Exists(tplDir))
            {
                string exact = Path.Combine(tplDir, id + ".blk");
                if (File.Exists(exact)) tpl = exact;
                else
                {
                    try { foreach (string f in Directory.GetFiles(tplDir, "*.blk")) { if (Path.GetFileNameWithoutExtension(f).EndsWith("_" + id, StringComparison.OrdinalIgnoreCase)) { tpl = f; break; } } } catch { }
                }
            }
            if (tpl != null && ctx != IntPtr.Zero)
            {
                if (Wt.wt_load_blk_template(ctx, tpl) != 0)
                {
                    templatePath = tpl; templateName = Path.GetFileName(tpl);
                    txtFolder.Text = id + " user_skin";
                    if (HasModel()) txtCanvasStatus.Set("已载入模型 · " + modelName + " · 模板 " + templateName);
                    UpdateFootInfo();
                    if (!quiet) Info("已选择模板：" + templateName + "\n导出文件夹名默认：" + txtFolder.Text);
                }
                else if (!quiet) Info("模板加载失败：\n" + Wt.LastError());
            }
            else
            {
                templateName = ""; templatePath = "";
                txtFolder.Text = id + " user_skin";
                UpdateFootInfo();
                if (!quiet) Info("模板库里没有找到载具 " + id + " 的 BLK 模板，已把导出文件夹名设为 " + id + " user_skin。");
            }
        }
        static List<string[]> LoadVehicles()
        {
            List<string[]> list = new List<string[]>();
            try
            {
                string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), "data", "wt_vehicles.json");
                if (!File.Exists(p)) return list;
                string txt = File.ReadAllText(p, Encoding.UTF8);
                Regex re = new Regex("\\{\"id\":\"([^\"]*)\",\"name\":\"([^\"]*)\",\"short\":\"([^\"]*)\",\"category\":\"([^\"]*)\",\"categoryName\":\"([^\"]*)\",\"nation\":\"([^\"]*)\",\"nationName\":\"([^\"]*)\",\"unitClass\":\"([^\"]*)\",\"classZh\":\"([^\"]*)\",\"rank\":(\\d+)");
                foreach (Match m in re.Matches(txt))
                {
                    string id = m.Groups[1].Value, name = Clean(m.Groups[2].Value), nation = m.Groups[7].Value, cat = m.Groups[5].Value, cls = m.Groups[9].Value, rank = m.Groups[10].Value;
                    list.Add(new string[] { id, name == "" ? id : name, nation, cat + " · " + cls, cat, rank });
                }
            }
            catch { }
            return list;
        }
        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char ch in s)
            {
                if (ch < 0x20) continue;
                if (ch >= 0xE000 && ch <= 0xF8FF) continue;
                if (ch >= 0x2400 && ch <= 0x27BF) continue;
                sb.Append(ch);
            }
            return sb.ToString().Trim();
        }
        void ShowShortcuts()
        {
            Info("快捷键 / 鼠标\n\n" +
                "3D 视口：\n  左键 绘制 · 右键 旋转 · 中键 / Shift+右键 平移 · 滚轮 缩放\n  F 聚焦 · [ ] 笔刷大小 · W 线框 · Esc 取消当前一笔\n\n" +
                "工具：B 画笔 · A 喷枪 · E 橡皮 · L 直线 · I 吸管 · K 填充 · T 贴花\n" +
                "撤销 Ctrl+Z · 重做 Ctrl+Y（或 Ctrl+Shift+Z）\n" +
                "打开模型 Ctrl+O\n" +
                "全屏 / 普通窗口 F11（全屏时 Esc 也可退出全屏）\n\n" +
                "2D 贴图视图：滚轮缩放 · 右键拖动平移 · 左键绘制");
        }
        void ShowHelpDoc()
        {
            string path = Path.Combine(exeDir, "使用说明.txt");
            string text = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "使用说明.txt 未找到。";
            if (text.Length > 3200) text = text.Substring(0, 3200) + "\n……（完整内容见程序目录 使用说明.txt）";
            Info(text);
        }
        void ShowAbout()
        {
            Info("涂装工坊 · 桌面版（原生内核 2.0）\n\n" +
                "纯原生 Windows 桌面程序：\n" +
                "· 界面：WinForms 原生控件自绘，不使用 WebView2 / 浏览器 / HTML / 本地端口\n" +
                "· 内核：自研 C++ / Direct3D 11（wtcore.dll）——GLB / glTF 解析、渲染、拾取、\n" +
                "  分层贴图绘制、DDS(BC1/BC3+mip)、BLK 导出\n" +
                "· 绘制：画笔 / 喷枪 / 橡皮 / 直线 / 吸管 / 填充 / 贴花、2D 贴图、做旧、对称、撤销重做");
        }

        // ---------------- Agent 本地动作接口 ----------------
        static string JStr(string s) { if (s == null) return ""; return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n"); }
        static Dictionary<string, string> ParseFlatJson(string body)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(body)) return d;
            foreach (Match m in Regex.Matches(body, "\"([^\"]+)\"\\s*:\\s*(\"((?:\\\\.|[^\"\\\\])*)\"|true|false|-?[0-9.]+)"))
            {
                string k = m.Groups[1].Value;
                string v = m.Groups[3].Success ? Regex.Unescape(m.Groups[3].Value) : m.Groups[2].Value;
                d[k] = v;
            }
            return d;
        }
        static float F(Dictionary<string, string> d, string k, float def) { string s; float f; return d.TryGetValue(k, out s) && float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f) ? f : def; }
        static int I(Dictionary<string, string> d, string k, int def) { string s; int n; return d.TryGetValue(k, out s) && int.TryParse(s, out n) ? n : def; }
        static string S(Dictionary<string, string> d, string k, string def = "") { string s; return d.TryGetValue(k, out s) ? s : def; }
        static bool B(Dictionary<string, string> d, string k, bool def) { string s; if (!d.TryGetValue(k, out s)) return def; return s == "true" || s == "1"; }

        void ToggleAgent()
        {
            if (agentOn) StopAgent(); else StartAgent();
        }
        void StartAgent()
        {
            if (agentOn) return;
            int port = 17890;
            string envPort = Environment.GetEnvironmentVariable("WT_AGENT_PORT");
            if (!string.IsNullOrEmpty(envPort)) int.TryParse(envPort, out port);
            for (int tries = 0; tries < 20; ++tries, ++port)
            {
                try
                {
                    HttpListener l = new HttpListener();
                    l.Prefixes.Add("http://127.0.0.1:" + port + "/");
                    l.Start();
                    agentServer = l; agentPort = port; agentOn = true;
                    agentThread = new System.Threading.Thread(() => AgentLoop(l)) { IsBackground = true };
                    agentThread.Start();
                    try
                    {
                        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WTcoating");
                        Directory.CreateDirectory(dir);
                        File.WriteAllText(Path.Combine(dir, "agent_port.txt"), port.ToString());
                    }
                    catch { }
                    break;
                }
                catch { agentServer = null; }
            }
            if (btnAgent != null) { btnAgent.Text = agentOn ? "Agent 接口：开（" + agentPort + "）" : "Agent 接口：关"; btnAgent.On = agentOn; btnAgent.Invalidate(); }
        }
        void StopAgent()
        {
            agentOn = false;
            try { if (agentServer != null) { agentServer.Stop(); agentServer.Close(); } } catch { }
            agentServer = null;
            try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WTcoating", "agent_port.txt")); } catch { }
            if (btnAgent != null) { btnAgent.Text = "Agent 接口：关"; btnAgent.On = false; btnAgent.Invalidate(); }
        }
        void AgentLoop(HttpListener l)
        {
            while (agentOn && l.IsListening)
            {
                HttpListenerContext hc = null;
                try { hc = l.GetContext(); } catch { break; }
                try
                {
                    string resp = "";
                    string path = hc.Request.Url.AbsolutePath.Trim('/').ToLowerInvariant();
                    string body = "";
                    if (hc.Request.HasEntityBody) using (StreamReader sr = new StreamReader(hc.Request.InputStream, Encoding.UTF8)) body = sr.ReadToEnd();
                    Dictionary<string, string> p = ParseFlatJson(body);
                    foreach (string key in hc.Request.QueryString.AllKeys) if (!string.IsNullOrEmpty(key)) p[key] = hc.Request.QueryString[key];
                    Dictionary<string, object> parsedArgs = null;
                    try { parsedArgs = JX.ParseObj(body); } catch { }
                    if (parsedArgs == null) parsedArgs = new Dictionary<string, object>();
                    if (p != null) foreach (string key in hc.Request.QueryString.AllKeys) if (!string.IsNullOrEmpty(key) && !parsedArgs.ContainsKey(key)) parsedArgs[key] = hc.Request.QueryString[key];
                    foreach (KeyValuePair<string, string> kv in p) if (!parsedArgs.ContainsKey(kv.Key)) parsedArgs[kv.Key] = kv.Value;
                    string action = S(p, "action", path == "state" ? "state" : path == "action" ? "" : path);
                    if (IsHandleCreated)
                    {
                        bool done = false;
                        Invoke((Action)(() => { agentArgs = parsedArgs; try { resp = AgentDispatch(action, p); } catch (Exception ex) { resp = "{\"ok\":false,\"error\":\"" + JStr(ex.Message) + "\"}"; } finally { done = true; } }));
                        if (!done) resp = "{\"ok\":false,\"error\":\"busy\"}";
                    }
                    else resp = "{\"ok\":false,\"error\":\"not ready\"}";
                    byte[] buf = Encoding.UTF8.GetBytes(resp);
                    hc.Response.ContentType = "application/json; charset=utf-8";
                    hc.Response.Headers["Access-Control-Allow-Origin"] = "*";
                    hc.Response.StatusCode = 200;
                    hc.Response.ContentLength64 = buf.Length;
                    hc.Response.OutputStream.Write(buf, 0, buf.Length);
                }
                catch { }
                finally { try { hc.Response.Close(); } catch { } }
            }
        }
        string AgentState()
        {
            if (ctx == IntPtr.Zero) return "{\"ok\":true,\"model\":false,\"agentPort\":" + agentPort + "}";
            int tris = 0, verts = 0; double sx = 0, sy = 0, sz = 0;
            bool has = HasModel();
            if (has) Wt.wt_model_info(ctx, out tris, out verts, out sx, out sy, out sz);
            int r = 0, g = 0, b = 0; Wt.wt_get_color(ctx, out r, out g, out b);
            float bs = 0, bh = 0, bo = 0; Wt.wt_get_brush(ctx, out bs, out bh, out bo);
            int n = 0, rc = 0;
            if (has) { try { n = Wt.wt_decal_place_count(ctx); } catch { } }
            if (has) { try { rc = Wt.wt_region_count(ctx); } catch { } }
            int stTotal = 0, stShared = 0, stCov = 0, stExcl = 0; double stTex = 1, stArea = 1;
            if (has) { try { Wt.wt_shared_stats(ctx, out stTotal, out stShared, out stCov, out stExcl, out stTex, out stArea); } catch { } }
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{{\"ok\":true,\"model\":{0},\"modelName\":\"{1}\",\"tris\":{2},\"slots\":{3},\"activeSlot\":{4},\"tool\":\"{5}\",\"color\":[{6},{7},{8}],\"brush\":[{9:0.##},{10:0.##},{11:0.##}],\"layers\":{12},\"activeLayer\":{13},\"undo\":{14},\"decalPlaces\":{15},\"agentPort\":{16},\"regionCount\":{17},\"sharedFaces\":{18},\"totalFaces\":{19},\"texelSafePct\":{20:0.##},\"areaSafePct\":{21:0.##},\"sharedView\":{22},\"sharedPaint\":{23}}}",
                has ? "true" : "false", JStr(modelName ?? ""), tris, has ? Wt.wt_slot_count(ctx) : 0, has ? Wt.wt_slot_active(ctx) : -1,
                curTool >= 0 && curTool < ToolNames.Length ? ToolNames[curTool] : "", r, g, b, bs, bh * 100, bo * 100,
                has ? Wt.wt_layer_count(ctx) : 0, has ? Wt.wt_layer_active(ctx) : -1, has ? Wt.wt_undo_count(ctx) : 0, n, agentPort, rc,
                stShared, stTotal, stTex * 100, stArea * 100, sharedView ? "true" : "false", sharedPaintOn ? "true" : "false");
        }
        string AgentDispatch(string action, Dictionary<string, string> p)
        {
            string a = (action ?? "").Trim().ToLowerInvariant();
            if (a == "" || a == "state" || a == "get_state") return AgentState();
            string extRes = AgentExtendedDispatch(a, p);
            if (extRes != null) return extRes;
            if (ctx == IntPtr.Zero) return "{\"ok\":false,\"error\":\"kernel not ready\"}";
            switch (a)
            {
                case "load_model": { string path = S(p, "path"); if (!File.Exists(path)) return "{\"ok\":false,\"error\":\"file not found\"}"; LoadModel(path); return AgentState(); }
                case "load_demo": LoadDemoModel(); return AgentState();
                case "set_tool":
                    {
                        string t = S(p, "tool", "brush").ToLowerInvariant();
                        string[] names = { "brush", "air", "airbrush", "eraser", "line", "pick", "fill", "decal", "etch", "blur", "region", "select", "block", "bao" };
                        int[] ids = { 0, 1, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 9, 8 };
                        int id = -1; for (int i = 0; i < names.Length; ++i) if (names[i] == t) { id = ids[i]; break; }
                        if (id < 0) return "{\"ok\":false,\"error\":\"unknown tool\"}";
                        SelectTool(id, true); return AgentState();
                    }
                case "set_color":
                    {
                        int r = I(p, "r", -1), g = I(p, "g", -1), b = I(p, "b", -1);
                        string hex = S(p, "hex"); if (hex.StartsWith("#")) hex = hex.Substring(1);
                        if (hex.Length == 6) { try { r = Convert.ToInt32(hex.Substring(0, 2), 16); g = Convert.ToInt32(hex.Substring(2, 2), 16); b = Convert.ToInt32(hex.Substring(4, 2), 16); } catch { } }
                        if (r < 0 || g < 0 || b < 0) return "{\"ok\":false,\"error\":\"need r,g,b or hex\"}";
                        SetColor(Th.Rgb(Math.Min(255, r), Math.Min(255, g), Math.Min(255, b)), true); return AgentState();
                    }
                case "set_brush":
                    {
                        float size = F(p, "size", 0), hard = F(p, "hardness", -1), op = F(p, "opacity", -1);
                        if (size > 0) { brushSize = (int)Math.Max(2, Math.Min(400, Math.Round(size))); rowSize.SetValue(brushSize, true); }
                        if (hard >= 0) { brushHard = (int)Math.Max(0, Math.Min(100, Math.Round(hard))); rowHard.SetValue(brushHard, true); }
                        if (op >= 0) { brushOp = (int)Math.Max(0, Math.Min(100, Math.Round(op))); rowAlpha.SetValue(brushOp, true); }
                        PushBrush(); return AgentState();
                    }
                case "stroke":
                    {
                        if (!HasModel()) return "{\"ok\":false,\"error\":\"no model\"}";
                        float u = F(p, "u", 0), v = F(p, "v", 0), u1 = F(p, "u1", u), v1 = F(p, "v1", v);
                        if (p.ContainsKey("slot")) Wt.wt_slot_select(ctx, Math.Max(0, Math.Min(Wt.wt_slot_count(ctx) - 1, I(p, "slot", 0))));
                        if (p.ContainsKey("u") && p.ContainsKey("u1") && p.ContainsKey("v") && p.ContainsKey("v1"))
                        { Wt.wt_stroke_begin(ctx); Wt.wt_stroke_uv(ctx, u, v, u1, v1); Wt.wt_stroke_end(ctx); }
                        else { Wt.wt_test_paint_stroke(ctx, u, v, u1, v1); }
                        Wt.wt_render(ctx); RefreshLayers(true); if (board.Visible) board.Reload();
                        return AgentState();
                    }
                case "fill": if (HasModel()) { Wt.wt_fill_active(ctx); Wt.wt_render(ctx); RefreshLayers(true); if (board.Visible) board.Reload(); } return AgentState();
                case "undo": DoUndo(); return AgentState();
                case "redo": DoRedo(); return AgentState();
                case "effect": if (HasModel()) { Wt.wt_effect(ctx, I(p, "kind", 0), F(p, "strength", 0.45f)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "select_slot": if (HasModel()) SelectSlot(I(p, "index", 0)); return AgentState();
                case "layer_add": if (HasModel()) { Wt.wt_layer_add(ctx); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "layer_select": if (HasModel()) { Wt.wt_layer_select(ctx, I(p, "index", 1)); RefreshLayers(true); } return AgentState();
                case "layer_delete": if (HasModel()) { Wt.wt_layer_delete(ctx, I(p, "index", 1)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "layer_opacity": if (HasModel()) { Wt.wt_layer_set_opacity(ctx, I(p, "index", 1), F(p, "opacity", 100) / 100f); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "layer_visible": if (HasModel()) { Wt.wt_layer_set_visible(ctx, I(p, "index", 1), B(p, "visible", true) ? 1 : 0); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "layer_move": if (HasModel()) { int i = I(p, "index", 1); Wt.wt_layer_move(ctx, i, I(p, "dir", -1)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "layer_merge": if (HasModel()) { Wt.wt_layer_merge_down(ctx, I(p, "index", 1)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "layer_clear": if (HasModel()) { Wt.wt_layer_clear(ctx, I(p, "index", 1)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "layer_blend": if (HasModel()) { Wt.wt_layer_set_blend(ctx, I(p, "index", 1), I(p, "mode", 0)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "layer_blur": if (HasModel()) { Wt.wt_layer_blur(ctx, F(p, "radius", 3f)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "select_rect": if (HasModel()) { int ok = Wt.wt_sel_set_rect(ctx, F(p, "u0", 0.1f), F(p, "v0", 0.1f), F(p, "u1", 0.5f), F(p, "v1", 0.5f)); return ok != 0 ? AgentState() : "{\"ok\":false,\"error\":\"selection failed\"}"; } return AgentState();
                case "select_clear": Wt.wt_sel_clear(ctx); return AgentState();
                case "mask_from_sel": if (HasModel()) { Wt.wt_layer_mask_from_sel(ctx, Wt.wt_layer_active(ctx)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "mask_toggle": if (HasModel()) { int li = Wt.wt_layer_active(ctx), cur = Wt.wt_layer_mask_get_enabled(ctx, li); Wt.wt_layer_mask_enabled(ctx, li, cur != 0 ? 0 : 1); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "mask_invert": if (HasModel()) { Wt.wt_layer_mask_invert(ctx, Wt.wt_layer_active(ctx)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "mask_delete": if (HasModel()) { Wt.wt_layer_mask_delete(ctx, Wt.wt_layer_active(ctx)); Wt.wt_render(ctx); RefreshLayers(true); } return AgentState();
                case "decal_load": { string path = S(p, "path"); if (!File.Exists(path)) return "{\"ok\":false,\"error\":\"file not found\"}"; if (ctx != IntPtr.Zero) { int ok = Wt.wt_decal_load(ctx, path); return ok != 0 ? AgentState() : "{\"ok\":false,\"error\":\"load failed\"}"; } return AgentState(); }
                case "decal_rot": Wt.wt_decal_set_rot(ctx, F(p, "deg", 0)); return AgentState();
                case "decal_flip": Wt.wt_decal_set_flip(ctx, B(p, "h", false) ? 1 : 0, B(p, "v", false) ? 1 : 0); return AgentState();
                case "decal_tint": Wt.wt_decal_set_tint(ctx, I(p, "mode", 0), I(p, "r", 255), I(p, "g", 255), I(p, "b", 255)); return AgentState();
                case "view": if (HasModel()) { Wt.wt_set_view(ctx, I(p, "preset", 1)); Wt.wt_render(ctx); } return AgentState();
                case "fit": if (HasModel()) { Wt.wt_fit_view(ctx); Wt.wt_render(ctx); } return AgentState();
                case "orbit": if (HasModel()) { Wt.wt_orbit(ctx, F(p, "yaw", 0.1f), F(p, "pitch", 0)); Wt.wt_render(ctx); } return AgentState();
                case "wire": if (HasModel()) { int on = B(p, "on", true) ? 1 : 0; Wt.wt_set_wireframe(ctx, on); Wt.wt_render(ctx); } return AgentState();
                case "symmetry": if (HasModel()) { Wt.wt_set_symmetry(ctx, B(p, "on", true) ? 1 : 0); Wt.wt_render(ctx); } return AgentState();
                case "render": Wt.wt_render(ctx); return AgentState();
                case "export_png": { string path = S(p, "path"); int ok = string.IsNullOrEmpty(path) ? 0 : Wt.wt_save_png(ctx, path); return "{\"ok\":" + (ok != 0 ? "true" : "false") + "}"; }
                case "export_folder":
                    {
                        if (!HasModel()) return "{\"ok\":false,\"error\":\"no model\"}";
                        string folder = S(p, "folder", string.IsNullOrEmpty(txtFolder.Text) ? "wt_skin" : txtFolder.Text.Trim());
                        string root = S(p, "root", Path.Combine(exeDir, "导出"));
                        StringBuilder ob = new StringBuilder(1024); int files = 0;
                        int ok = Wt.wt_export_folder(ctx, folder, root, ob, ob.Capacity, out files);
                        return "{\"ok\":" + (ok != 0 ? "true" : "false") + ",\"dir\":\"" + JStr(ob.ToString()) + "\",\"files\":" + files + "}";
                    }
                case "save_project": { string path = S(p, "path"); if (string.IsNullOrEmpty(path) || !HasModel()) return "{\"ok\":false,\"error\":\"need model and path\"}"; return "{\"ok\":" + (SaveProjectTo(path, true) ? "true" : "false") + "}"; }
                case "load_project": { string path = S(p, "path"); if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "{\"ok\":false,\"error\":\"file not found\"}"; return "{\"ok\":" + (LoadProjectFrom(path, true) ? "true" : "false") + "}"; }
                case "decal_place_count": return "{\"ok\":true,\"count\":" + (HasModel() ? Wt.wt_decal_place_count(ctx) : 0) + "}";
                case "decal_place_clear": if (HasModel()) Wt.wt_decal_place_clear(ctx); return AgentState();
                case "etch_text":
                    {
                        if (!HasModel()) return "{\"ok\":false,\"error\":\"no model\"}";
                        string s = S(p, "text"); if (string.IsNullOrEmpty(s)) return "{\"ok\":false,\"error\":\"need text\"}";
                        DoEtchTextWith(s, F(p, "width", 200)); return AgentState();
                    }
                // ===== v7：共用区检测 / 3D 共用区显示 / 点选区块 / 连通填充 =====
                case "shared_stats":
                    {
                        if (!HasModel()) return "{\"ok\":false,\"error\":\"no model\"}";
                        int total = 0, shared = 0, cov = 0, excl = 0; double tex = 1, area = 1;
                        Wt.wt_shared_stats(ctx, out total, out shared, out cov, out excl, out tex, out area);
                        return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "{{\"ok\":true,\"totalFaces\":{0},\"sharedFaces\":{1},\"sharePct\":{2:0.##},\"texCovered\":{3},\"texExclusive\":{4},\"texelSafePct\":{5:0.##},\"areaSafePct\":{6:0.##}}}",
                            total, shared, total > 0 ? 100.0 * shared / total : 0.0, cov, excl, tex * 100, area * 100);
                    }
                case "shared_slots":
                    {
                        if (!HasModel()) return "{\"ok\":false,\"error\":\"no model\"}";
                        var sbj = new StringBuilder(); sbj.Append("{\"ok\":true,\"slots\":[");
                        int n = Wt.wt_slot_count(ctx);
                        for (int i = 0; i < n; i++) {
                            var nb = new StringBuilder(160); int w = 0, h = 0, cv = 0, ex = 0;
                            Wt.wt_slot_info(ctx, i, nb, 160, out w, out h);
                            Wt.wt_slot_coverage(ctx, i, out cv, out ex);
                            if (i > 0) sbj.Append(",");
                            sbj.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{{\"i\":{0},\"name\":\"{1}\",\"w\":{2},\"h\":{3},\"covered\":{4},\"exclusive\":{5}}}", i, nb.ToString().Replace("\\", "\\\\").Replace("\"", "\\\""), w, h, cv, ex);
                        }
                        sbj.Append("]}"); return sbj.ToString();
                    }
                case "shared_view": if (HasModel()) { sharedView = B(p, "on", true); Wt.wt_set_shared_view(ctx, sharedView ? 1 : 0); if (board != null) { board.showShared = sharedView; board.LoadSharedOverlay(); board.Invalidate(); } UpdateSharedStats(); LayoutUi(); } return AgentState();
                case "shared_paint": if (HasModel()) { sharedPaintOn = B(p, "on", true); Wt.wt_set_shared_paint(ctx, sharedPaintOn ? 1 : 0); UpdateSharedStats(); LayoutUi(); } return AgentState();
                case "region_select":
                    {
                        if (!HasModel()) return "{\"ok\":false,\"error\":\"no model\"}";
                        int n = Wt.wt_region_click(ctx, I(p, "x", 0), I(p, "y", 0), I(p, "mode", 0));
                        Wt.wt_render(ctx);
                        return "{\"ok\":" + (n > 0 ? "true" : "false") + ",\"count\":" + n + "}";
                    }
                case "region_fill":
                    {
                        if (!HasModel()) return "{\"ok\":false,\"error\":\"no model\"}";
                        int ok = Wt.wt_region_fill(ctx);
                        Wt.wt_render(ctx); RefreshLayers(true); if (board.Visible) board.Reload(); SyncUndo();
                        return "{\"ok\":" + (ok != 0 ? "true" : "false") + ",\"count\":" + Wt.wt_region_count(ctx) + "}";
                    }
                case "region_clear": Wt.wt_region_clear(ctx); if (ctx != IntPtr.Zero) Wt.wt_render(ctx); return AgentState();
                case "flood_fill":
                    {
                        if (!HasModel()) return "{\"ok\":false,\"error\":\"no model\"}";
                        int n = Wt.wt_flood_fill(ctx, I(p, "x", 0), I(p, "y", 0), F(p, "tol", 18.0f / 255.0f));
                        Wt.wt_render(ctx); RefreshLayers(true); if (board.Visible) board.Reload(); SyncUndo();
                        return "{\"ok\":" + (n > 0 ? "true" : "false") + ",\"pixels\":" + n + "}";
                    }
                default: return "{\"ok\":false,\"error\":\"unknown action: " + JStr(a) + "\"}";
            }
        }

        // ---------------- 窗口形态 ----------------
        Rectangle ClampToScreen(Rectangle b)
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int w = Math.Max(Th.S(960), Math.Min(b.Width, wa.Width));
            int h = Math.Max(Th.S(600), Math.Min(b.Height, wa.Height));
            int x = Math.Max(wa.X, Math.Min(b.X, wa.Right - w));
            int y = Math.Max(wa.Y, Math.Min(b.Y, wa.Bottom - h));
            return new Rectangle(x, y, w, h);
        }
        void ToggleFullscreen()
        {
            try
            {
                if (!fullscreen)
                {
                    prevState = WindowState;
                    prevBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                    fullscreen = true;
                    WindowState = FormWindowState.Normal;
                    FormBorderStyle = FormBorderStyle.None;
                    Bounds = Screen.FromControl(this).Bounds;
                    TopMost = false; // 不置顶，保证 Alt+Tab 可以正常切到其它窗口
                }
                else
                {
                    fullscreen = false;
                    TopMost = false;
                    FormBorderStyle = FormBorderStyle.Sizable;
                    ControlBox = true; MinimizeBox = true; MaximizeBox = true;
                    if (prevState == FormWindowState.Maximized)
                    {
                        WindowState = FormWindowState.Normal;
                        Rectangle nb = ClampToScreen(prevBounds.Width >= 400 && prevBounds.Height >= 300 ? prevBounds : new Rectangle(100, 100, Th.S(1360), Th.S(820)));
                        Bounds = nb;
                        WindowState = FormWindowState.Maximized;
                    }
                    else
                    {
                        WindowState = FormWindowState.Normal;
                        Rectangle b = ClampToScreen(prevBounds.Width >= 400 && prevBounds.Height >= 300 ? prevBounds : new Rectangle(100, 100, Th.S(1360), Th.S(820)));
                        Bounds = b;
                    }
                    Activate();
                    BringToFront();
                }
                ApplyDarkFrame();
                LayoutUi();
                Invalidate(true);
            }
            catch { }
        }
        void ApplyDarkFrame()
        {
            try
            {
                int on = 1;
                DwmSetWindowAttribute(Handle, 20, ref on, 4);
                DwmSetWindowAttribute(Handle, 19, ref on, 4);
                int cap = (24 << 16) | (28 << 8) | 36;
                DwmSetWindowAttribute(Handle, 35, ref cap, 4);
                int txt = (230 << 16) | (235 << 8) | 243;
                DwmSetWindowAttribute(Handle, 36, ref txt, 4);
                int brd = (31 << 16) | (38 << 8) | 46;
                DwmSetWindowAttribute(Handle, 34, ref brd, 4);
                int round = 2;
                DwmSetWindowAttribute(Handle, 33, ref round, 4);
            }
            catch { }
        }
        void TopDrag(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !fullscreen) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        // 快捷键
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x100) return false;
            Keys k = (Keys)(int)m.WParam;
            Keys mod = Control.ModifierKeys;
            // 模态对话框 / 其它窗口在前台时，不劫持键盘
            if (Form.ActiveForm != this) return false;
            if (k == Keys.F4 && (mod & Keys.Alt) != 0) return false; // Alt+F4 正常关闭
            if (k == Keys.F11) { ToggleFullscreen(); return true; }
            if (k == Keys.Escape && fullscreen) { ToggleFullscreen(); return true; }
            if (m.HWnd == vpHwnd) return false;
            if (m.HWnd == board.Handle) return false;
            if (ActiveControl is TextBoxBase) return false;
            bool ctrl = (mod & Keys.Control) != 0;
            if (ctrl && k == Keys.Z) { DoUndo(); return true; }
            if (ctrl && k == Keys.Y) { DoRedo(); return true; }
            if (ctrl && k == Keys.O) { OpenModelDialog(); return true; }
            if ((mod & Keys.Alt) != 0) return false;
            if (k == Keys.B) { SelectTool(0); return true; }
            if (k == Keys.A) { SelectTool(1); return true; }
            if (k == Keys.E) { SelectTool(2); return true; }
            if (k == Keys.L) { SelectTool(3); return true; }
            if (k == Keys.I) { SelectTool(4); return true; }
            if (k == Keys.K) { SelectTool(5); return true; }
            if (k == Keys.T) { SelectTool(6); return true; }
            if (k == Keys.G) { SelectTool(7); return true; }
            if (k == Keys.R) { SelectTool(8); return true; }
            if (k == Keys.M) { SelectTool(9); return true; }
            if (k == Keys.S) { if (view2D) ToggleSelMode(); else SelectTool(10); return true; }
            if (k == Keys.Enter) { if (curTool == 9 || Wt.wt_region_count(ctx) > 0) { FillRegionSelection(); return true; } }
            if (k == Keys.F) { if (ctx != IntPtr.Zero) Wt.wt_fit_view(ctx); return true; }
            if (k == Keys.W) { ToggleWire(); return true; }
            if (k == Keys.OemOpenBrackets) { rowSize.SetValue(rowSize.Value - Math.Max(2, rowSize.Value * 0.12), true); return true; }
            if (k == Keys.OemCloseBrackets) { rowSize.SetValue(rowSize.Value + Math.Max(2, rowSize.Value * 0.15), true); return true; }
            return false;
        }

        // 原版 refreshSharedUI + toggleSharedView/toggleSharedPaint 的桌面实现：驱动 3D 视口顶部模式条
        void ModeBarSync()
        {
            if (modeBar == null || ctx == IntPtr.Zero) return;
            bool has = HasModel();
            if (!has)
            {
                mbSharedPaint.Enabled = false; mbSharedPaint.Text = "共用区可画"; mbSharedPaint.On = false; mbSharedPaint.Invalidate();
                mbSharedView.Enabled = false; mbSharedView.Text = "显示共用区"; mbSharedView.On = false; mbSharedView.Invalidate();
                mbWire.Enabled = false; mbWire.On = false; mbWire.Invalidate();
                mbBg.Enabled = false; mbBg.Text = "背景: 深黑"; mbBg.On = false; mbBg.Invalidate();
                mbStat.Set("未加载模型");
                mbHint.Set("加载带 UV 的模型后，会标出原 UV 共用面。");
                return;
            }
            int wf = Wt.wt_get_wireframe(ctx) != 0 ? 1 : 0;
            mbWire.Enabled = true; mbWire.On = wf != 0; mbWire.Invalidate();
            mbBg.Enabled = true; mbBg.Text = bgMode == 0 ? "背景: 深黑" : bgMode == 1 ? "背景: 工业灰" : "背景: 浅灰"; mbBg.On = bgMode != 0; mbBg.Invalidate();
            int total = 0, shared = 0, cov = 0, excl = 0; double tex = 1, area = 1;
            if (Wt.wt_shared_stats(ctx, out total, out shared, out cov, out excl, out tex, out area) == 0 || total <= 0)
            {
                mbSharedPaint.Enabled = false; mbSharedPaint.Text = "共用区可画"; mbSharedPaint.On = false; mbSharedPaint.Invalidate();
                mbSharedView.Enabled = false; mbSharedView.Text = "显示共用区"; mbSharedView.On = false; mbSharedView.Invalidate();
                mbStat.Set("未加载模型"); mbHint.Set("加载带 UV 的模型后，会标出原 UV 共用面。");
                return;
            }
            double ratio = (double)shared / total;
            bool noExcl = tex <= 0.002 || ratio >= 0.9;
            string areaPct = (area * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            string facePct = (ratio * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            string texPct = (tex * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            mbStat.Set("面积安全率 " + areaPct + "%");
            if (shared <= 0)
            {
                mbSharedView.Enabled = false; mbSharedView.Text = "显示共用区"; mbSharedView.On = false; mbSharedView.Invalidate();
                mbSharedPaint.Enabled = false; mbSharedPaint.Text = noExcl ? "共用区可画（锁定）" : "共用区可画"; mbSharedPaint.On = false; mbSharedPaint.Invalidate();
                mbHint.Set("当前模型没有检测到共用 UV 面。");
                return;
            }
            bool show = sharedView;
            mbSharedView.Enabled = true; mbSharedView.Text = show ? "隐藏共用区" : "显示共用区"; mbSharedView.On = show; mbSharedView.Invalidate();
            if (noExcl)
            {
                sharedPaintOn = true;
                if (Wt.wt_get_shared_paint(ctx) != 1) Wt.wt_set_shared_paint(ctx, 1);
                mbSharedPaint.Enabled = false; mbSharedPaint.Text = "共用区可画（锁定）"; mbSharedPaint.On = false; mbSharedPaint.Invalidate();
                mbHint.Set("逐 texel 独占为 0；关闭“共用区可画”会一笔也画不上，所以锁定为可画。");
                return;
            }
            sharedPaintOn = Wt.wt_get_shared_paint(ctx) != 0;
            mbSharedPaint.Enabled = true; mbSharedPaint.Text = sharedPaintOn ? "共用区可画" : "只画独占区（3D 落笔）"; mbSharedPaint.On = sharedPaintOn; mbSharedPaint.Invalidate();
            // 逐槽位独占为 0 的部位提示（原版 zeroParts；轨道槽不提示）
            string zeroNote = "";
            int nSlots = Wt.wt_slot_count(ctx);
            var zeros = new System.Collections.Generic.List<string>();
            for (int i = 0; i < nSlots; ++i)
            {
                int sc, se;
                if (Wt.wt_slot_coverage(ctx, i, out sc, out se) == 0) continue;
                if (sc > 0 && se == 0)
                {
                    string bn = Path.GetFileNameWithoutExtension(SlotName(i));
                    if (bn == "ussr_t_34_1944_track_c") continue;
                    if (!zeros.Contains(bn)) zeros.Add(bn);
                }
            }
            if (zeros.Count > 0) zeroNote = "独占率为 0、关掉“共用区可画”后一笔也画不上的部位：" + string.Join("、", zeros) + "。";
            mbHint.Set("三个口径：面积安全率 " + areaPct + "%（主指标，按 3D 表面积加权，零半径落笔不会串色的表面占比）；面级共用 " + facePct + "%（" + shared + "/" + total + " 个面至少碰到一个共用 texel，会标红、整面禁画，不代表完全不能画）；独占 texel " + texPct + "%（按贴图像素算，会被平铺 UV 撑大）。笔刷有半径后安全面积会更小。" + zeroNote);
        }
        void ModeToggleSharedPaint()
        {
            if (ctx == IntPtr.Zero || !HasModel()) { txtCanvasStatus.Set("先加载一个带 UV 的模型"); return; }
            int total = 0, shared = 0, cov = 0, excl = 0; double tex = 1, area = 1;
            if (Wt.wt_shared_stats(ctx, out total, out shared, out cov, out excl, out tex, out area) == 0 || total <= 0) { txtCanvasStatus.Set("先加载一个带 UV 的模型"); return; }
            double ratio = (double)shared / total;
            if (tex <= 0.002 || ratio >= 0.9) { txtCanvasStatus.Set("这个模型逐 texel 独占为 0，已锁定为可画"); return; }
            sharedPaintOn = !sharedPaintOn;
            Wt.wt_set_shared_paint(ctx, sharedPaintOn ? 1 : 0);
            UpdateSharedStats();
            LayoutUi();
        }
        void ToggleSharedView()
        {
            if (ctx == IntPtr.Zero || !HasModel()) { txtCanvasStatus.Set("先加载一个带 UV 的模型"); return; }
            int total = 0, shared = 0, cov = 0, excl = 0; double tex = 1, area = 1;
            if (Wt.wt_shared_stats(ctx, out total, out shared, out cov, out excl, out tex, out area) == 0 || total <= 0) { txtCanvasStatus.Set("先加载一个带 UV 的模型"); return; }
            if (shared <= 0) { txtCanvasStatus.Set("这个模型没有检测到共用 UV 面"); return; }
            sharedView = !sharedView;
            Wt.wt_set_shared_view(ctx, sharedView ? 1 : 0);
            if (board != null) { board.showShared = sharedView; board.LoadSharedOverlay(); board.Invalidate(); }
            if (ctx != IntPtr.Zero) Wt.wt_render(ctx);
            UpdateSharedStats();
            LayoutUi();
        }
        // 共用区检测结果（与网页版同口径）：面积安全率 / 面级共用 / 独占 texel
        void UpdateSharedStats()
        {
            if (lblSharedStats == null) return;
            if (!HasModel()) { lblSharedStats.Text = ""; ModeBarSync(); return; }
            int want = sharedView ? 1 : 0;
            if (Wt.wt_get_shared_view(ctx) != want) Wt.wt_set_shared_view(ctx, want);
            int total = 0, shared = 0, cov = 0, excl = 0; double tex = 1, area = 1;
            if (Wt.wt_shared_stats(ctx, out total, out shared, out cov, out excl, out tex, out area) == 0) { lblSharedStats.Text = ""; ModeBarSync(); return; }
            string s = string.Format("共用区：{0} 个面（面级提示）；逐 texel 独占 {1:0.0}%；面积安全率 {2:0.0}%", shared, tex * 100, area * 100);
            if (!sharedPaintOn) s += " · 共用区不可画（落笔跳过红灯区）";
            lblSharedStats.Text = s;
            if (btnSharedView != null) { btnSharedView.Text = sharedView ? "隐藏共用区" : "显示共用区"; btnSharedView.On = sharedView; btnSharedView.Invalidate(); }
            ModeBarSync();
        }
        void ToggleTheme()
        {
            Th.Light = !Th.Light;
            RebuildUiForTheme();
            SaveSettings();
        }
        void RebuildUiForTheme()
        {
            Panel keepVp = vpHost; Board2D keepBoard = board; StickerStudio keepSticker = sticker;
            try
            {
                SuspendLayout();
                if (keepVp != null && keepVp.Parent != null) keepVp.Parent.Controls.Remove(keepVp);
                if (keepBoard != null && keepBoard.Parent != null) keepBoard.Parent.Controls.Remove(keepBoard);
                if (keepSticker != null && keepSticker.Parent != null) keepSticker.Parent.Controls.Remove(keepSticker);
                if (menuHelp != null) { try { menuHelp.Dispose(); } catch { } }
                Control[] old = new Control[Controls.Count];
                Controls.CopyTo(old, 0);
                Controls.Clear();
                foreach (Control c in old) { try { c.Dispose(); } catch { } }
                BackColor = Th.Bg;
                ForeColor = Th.Text;
                BuildUi();
                // 新界面里创建的画板/视口宿主替换为保留下来的旧实例，保证内核渲染窗口与 2D 画板状态不丢
                if (keepVp != null)
                {
                    try { if (vpHost != null && vpHost != keepVp) { canvasCard.Controls.Remove(vpHost); vpHost.Dispose(); } } catch { }
                    if (board != null && board != keepBoard) { try { canvasCard.Controls.Remove(board); board.Dispose(); } catch { } }
                    vpHost = keepVp; vpHost.BackColor = Th.StageBg;
                    canvasCard.Controls.Add(vpHost);
                    if (keepBoard != null) { board = keepBoard; board.BackColor = Th.StageBg; canvasCard.Controls.Add(board); if (ctx != IntPtr.Zero) board.SetCtx(ctx); }
                }
                if (keepSticker != null) { sticker = keepSticker; Controls.Add(sticker); sticker.RebuildUi(); sticker.Visible = stickerMode; }
                if (savedFolder != "") txtFolder.Text = savedFolder;
                ApplyFonts();
                ResumeLayout(false);
                LayoutUi();
                if (ctx != IntPtr.Zero && HasModel())
                {
                    secModelOpen = false;
                    secModel.Mini = Path.GetFileName(modelPath);
                    txtCanvasStatus.Set("已载入模型 · " + modelName + " · " + Wt.wt_slot_count(ctx) + " 个可画网格" + (string.IsNullOrEmpty(templateName) ? "" : " · 模板 " + templateName));
                    if (board != null) { board.showShared = sharedView; board.LoadSharedOverlay(); }
                    SyncSlots();
                    RefreshLayers(true);
                    RefreshPlaces();
                    SyncUndo();
                    UpdateFootInfo();
                    ApplyPbr();
                }
                Invalidate(true);
            }
            catch (Exception ex) { try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "wt_theme_err.txt"), ex.ToString()); } catch { } }
        }
        void LoadSettingsCore()
        {
            try
            {
                if (!File.Exists(settingsPath)) return;
                foreach (string line in File.ReadAllLines(settingsPath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    int n;
                    if (k == "DdsFormat" && int.TryParse(v, out n)) ddsFormat = Math.Max(0, Math.Min(2, n));
                    else if (k == "BgMode" && int.TryParse(v, out n)) bgMode = Math.Max(0, Math.Min(2, n));
                    else if (k == "WinW" && int.TryParse(v, out n)) prevBounds.Width = n;
                    else if (k == "WinH" && int.TryParse(v, out n)) prevBounds.Height = n;
                    else if (k == "WinX" && int.TryParse(v, out n)) prevBounds.X = n;
                    else if (k == "WinY" && int.TryParse(v, out n)) prevBounds.Y = n;
                    else if (k == "Folder") savedFolder = v;
                    else if (k == "Light" && int.TryParse(v, out n)) Th.Light = n != 0;
                    else if (k == "LightMode" && int.TryParse(v, out n)) savedLightMode = Math.Max(0, Math.Min(2, n));
                    else if (k == "LockRight" && int.TryParse(v, out n)) lockRightMenu = n != 0;
                    else if (k == "SharedPaint" && int.TryParse(v, out n)) sharedPaintOn = n != 0;
                    else if (k == "SymMask" && int.TryParse(v, out n)) symMask = Math.Max(0, Math.Min(7, n));
                    else if (k == "PickAuto" && int.TryParse(v, out n)) pickAutoBack = n != 0;
                    else if (k == "BrushRing" && int.TryParse(v, out n)) showBrushRing = n != 0;
                    else if (k == "GridShow" && int.TryParse(v, out n)) gridShow = n != 0;
                    else if (k == "AutoRotSpeed" && int.TryParse(v, out n)) autoRotSpeed = Math.Max(0, Math.Min(100, n));
                    else if (k == "PenPressure" && int.TryParse(v, out n)) penPressureOn = n != 0;
                    else if (k == "PenCurve" && int.TryParse(v, out n)) penCurve = Math.Max(0, Math.Min(2, n));
                    else if (k == "PenMin" && int.TryParse(v, out n)) penMinPct = Math.Max(0, Math.Min(100, n));
                    else if (k == "PenAlpha" && int.TryParse(v, out n)) penAlphaOn = n != 0;
                    else if (k == "PenEraser" && int.TryParse(v, out n)) penEraser = n != 0;
                    else if (k == "PenReject" && int.TryParse(v, out n)) penRejectTouch = n != 0;
                    else if (k == "DecalScope" && int.TryParse(v, out n)) decalScopeSingle = n != 0;
                    else if (k == "WxRegion" && int.TryParse(v, out n)) wxRegionOnly = n != 0;
                    else if (k == "ExpMip" && int.TryParse(v, out n)) expMip = Math.Max(0, Math.Min(1, n));
                    else if (k == "ExpSize" && int.TryParse(v, out n)) expSize = n;
                    else if (k == "ExpBleed" && int.TryParse(v, out n)) expBleed = Math.Max(0, Math.Min(16, n));
                    else if (k == "ExpSeam" && int.TryParse(v, out n)) expSeam = n != 0;
                    else if (k == "ExpNormal" && int.TryParse(v, out n)) expNormal = n != 0 ? 1 : 0;
                    else if (k == "ExpNormalStr" && int.TryParse(v, out n)) { if (rowExpNormalStr != null) rowExpNormalStr.SetValue(Math.Max(1, Math.Min(6, n)), false); }
                    else if (k == "BlkName") { if (txtBlkName != null) txtBlkName.Text = v; }
                    else if (k == "InnerName") { if (txtInnerName != null) txtInnerName.Text = v; }
                }
                if (cbDds != null) cbDds.SelectedIndex = ddsFormat;
                if (ctx != IntPtr.Zero) { PushDynamics(); PushExportOptions(); PushPenOptions(); Wt.wt_set_pick_auto_back(ctx, pickAutoBack ? 1 : 0); Wt.wt_set_show_brush_ring(ctx, showBrushRing ? 1 : 0); Wt.wt_set_grid(ctx, gridShow ? 1 : 0); }
                SyncSettingLabels(); SyncExportChoiceLabels();
            }
            catch { }
        }
        void SaveSettings()
        {
            try
            {
                Rectangle b = fullscreen ? prevBounds : Bounds;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("DdsFormat=" + ddsFormat);
                sb.AppendLine("BgMode=" + bgMode);
                sb.AppendLine("Light=" + (Th.Light ? 1 : 0));
                sb.AppendLine("LightMode=" + savedLightMode);
                sb.AppendLine("LockRight=" + (lockRightMenu ? 1 : 0));
                sb.AppendLine("SharedPaint=" + (sharedPaintOn ? 1 : 0));
                sb.AppendLine("SymMask=" + symMask);
                sb.AppendLine("PickAuto=" + (pickAutoBack ? 1 : 0));
                sb.AppendLine("BrushRing=" + (showBrushRing ? 1 : 0));
                sb.AppendLine("GridShow=" + (gridShow ? 1 : 0));
                sb.AppendLine("AutoRotSpeed=" + autoRotSpeed);
                sb.AppendLine("PenPressure=" + (penPressureOn ? 1 : 0));
                sb.AppendLine("PenCurve=" + penCurve);
                sb.AppendLine("PenMin=" + penMinPct);
                sb.AppendLine("PenAlpha=" + (penAlphaOn ? 1 : 0));
                sb.AppendLine("PenEraser=" + (penEraser ? 1 : 0));
                sb.AppendLine("PenReject=" + (penRejectTouch ? 1 : 0));
                sb.AppendLine("DecalScope=" + (decalScopeSingle ? 1 : 0));
                sb.AppendLine("WxRegion=" + (wxRegionOnly ? 1 : 0));
                sb.AppendLine("ExpMip=" + expMip);
                sb.AppendLine("ExpSize=" + expSize);
                sb.AppendLine("ExpBleed=" + expBleed);
                sb.AppendLine("ExpSeam=" + (expSeam ? 1 : 0));
                sb.AppendLine("ExpNormal=" + expNormal);
                if (rowExpNormalStr != null) sb.AppendLine("ExpNormalStr=" + (int)Math.Round(rowExpNormalStr.Value));
                if (txtBlkName != null && txtBlkName.Text.Trim() != "") sb.AppendLine("BlkName=" + txtBlkName.Text.Trim());
                if (txtInnerName != null && txtInnerName.Text.Trim() != "") sb.AppendLine("InnerName=" + txtInnerName.Text.Trim());
                if (b.Width > 200 && b.Height > 200)
                {
                    sb.AppendLine("WinX=" + b.X); sb.AppendLine("WinY=" + b.Y);
                    sb.AppendLine("WinW=" + b.Width); sb.AppendLine("WinH=" + b.Height);
                }
                if (txtFolder != null && !string.IsNullOrEmpty(txtFolder.Text)) sb.AppendLine("Folder=" + txtFolder.Text.Trim());
                File.WriteAllText(settingsPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
