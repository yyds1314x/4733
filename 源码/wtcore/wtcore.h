// 战雷涂装工坊 · 原生内核 wtcore.dll 对外 C 接口
// 渲染 / 拾取 / 绘制 / 图层 / 撤销 / DDS 编码 / BLK 导出 全部由 C++/D3D11 内核完成。
#pragma once
#include <stdint.h>

#ifdef WTCORE_EXPORTS
#define WTAPI __declspec(dllexport)
#else
#define WTAPI __declspec(dllimport)
#endif

#ifdef __cplusplus
extern "C" {
#endif

// 工具编号
#define WT_TOOL_BRUSH 0
#define WT_TOOL_ERASER 1
#define WT_TOOL_PICK 2
#define WT_TOOL_LINE 3
#define WT_TOOL_FILL 4
#define WT_TOOL_DECAL 5
#define WT_TOOL_ETCH 6
#define WT_TOOL_BLUR 7
#define WT_TOOL_REGION 8
#define WT_TOOL_SELECT 9

WTAPI int          wt_version(void);
WTAPI const wchar_t* wt_last_error(void);

// 创建内核实例：离屏（测试/渲染）或绑定父窗口的子视口窗口
WTAPI void*        wt_create_offline(int w, int h);
WTAPI void*        wt_create_window(void* parent_hwnd, int x, int y, int w, int h);
WTAPI void         wt_destroy(void* ctx);
WTAPI void         wt_resize(void* ctx, int w, int h);

// 模型 / 模板
WTAPI int          wt_load_glb(void* ctx, const wchar_t* path);
WTAPI int          wt_load_blk_template(void* ctx, const wchar_t* path);
WTAPI int          wt_model_info(void* ctx, int* tris, int* verts, double* sx, double* sy, double* sz);

// 槽位（材质/贴图）
WTAPI int          wt_slot_count(void* ctx);
WTAPI int          wt_slot_info(void* ctx, int idx, wchar_t* name, int name_chars, int* w, int* h);
WTAPI void         wt_slot_select(void* ctx, int idx);
WTAPI int          wt_slot_active(void* ctx);

// 工具与笔刷
WTAPI void         wt_set_tool(void* ctx, int tool);
WTAPI int          wt_get_tool(void* ctx);
WTAPI void         wt_set_color(void* ctx, int r, int g, int b);
WTAPI void         wt_get_color(void* ctx, int* r, int* g, int* b);
WTAPI void         wt_set_brush(void* ctx, float size, float hardness, float opacity);
WTAPI void         wt_get_brush(void* ctx, float* size, float* hardness, float* opacity);
WTAPI void         wt_set_airbrush(void* ctx, int on);   // 喷枪模式：软雾+随机颗粒、低单次覆盖、多层叠加
WTAPI int          wt_get_airbrush(void* ctx);

// 撤销 / 重做
WTAPI void         wt_undo(void* ctx);
WTAPI void         wt_redo(void* ctx);
WTAPI int          wt_can_undo(void* ctx);
WTAPI int          wt_can_redo(void* ctx);

// 当前槽位的图层（0 = 底图，只读）
WTAPI int          wt_layer_count(void* ctx);
WTAPI int          wt_layer_add(void* ctx);
WTAPI int          wt_layer_delete(void* ctx, int idx);
WTAPI int          wt_layer_active(void* ctx);
WTAPI void         wt_layer_select(void* ctx, int idx);
WTAPI int          wt_layer_visible(void* ctx, int idx);
WTAPI void         wt_layer_set_visible(void* ctx, int idx, int vis);
WTAPI float        wt_layer_opacity(void* ctx, int idx);
WTAPI void         wt_layer_set_opacity(void* ctx, int idx, float op);
WTAPI int          wt_layer_painted(void* ctx, int idx);

// 导出
WTAPI int          wt_export_dds(void* ctx, const wchar_t* path, int format); // 0 自动 1 BC1 2 BC3
WTAPI int          wt_write_dds_bgra(const wchar_t* path, const unsigned char* bgra, int w, int h, int format); // 2D 画板直接编码 DDS
WTAPI int          wt_export_folder(void* ctx, const wchar_t* folder_name, const wchar_t* root_dir,
                                    wchar_t* out_dir, int out_chars, int* out_files);
WTAPI int          wt_save_slot_png(void* ctx, int slot, const wchar_t* path);
WTAPI int          wt_save_png(void* ctx, const wchar_t* path);

// 视图
WTAPI void         wt_fit_view(void* ctx);
WTAPI void         wt_set_view(void* ctx, int preset); // 0 默认3/4 1 前 2 顶 3 左 4 右 5 后
WTAPI void         wt_set_wireframe(void* ctx, int on);
WTAPI int          wt_get_wireframe(void* ctx);
WTAPI float        wt_get_fps(void* ctx);

// 状态栏文本
WTAPI int          wt_get_status(void* ctx, wchar_t* buf, int chars);

// 内核桥接（网页界面 + 原生内核视口）：内核只负责渲染，输入转发给宿主，贴图/相机由宿主注入
WTAPI void*        wt_get_hwnd(void* ctx);
WTAPI void         wt_set_bridge(void* ctx, int on);
WTAPI void         wt_set_camera(void* ctx, float ex, float ey, float ez,
                                 float tx, float ty, float tz,
                                 float ux, float uy, float uz, float fov_rad);
WTAPI int          wt_set_slot_texture_rgba(void* ctx, int slot, int w, int h, const uint8_t* rgba, int len);
WTAPI void         wt_reset_slot_texture(void* ctx, int slot);
WTAPI void         wt_set_render_opts(void* ctx, int grid_on, int wire_on);
WTAPI void         wt_set_bg_mode(void* ctx, int mode);
WTAPI void         wt_set_pbr(void* ctx, float roughness, float metalness);
// 把最近一帧（离线渲染结果）读回为 RGBA8（行 0 = 顶部）；返回 1 成功
WTAPI int          wt_grab_rgba(void* ctx, uint8_t* out_rgba, int max_bytes, int* out_w, int* out_h);

// 供测试与 Agent 使用的确定性接口
WTAPI void         wt_render(void* ctx);
WTAPI int          wt_test_pick(void* ctx, int x, int y, float* u, float* v, int* slot);
WTAPI int          wt_test_paint_stroke(void* ctx, float u0, float v0, float u1, float v1);
WTAPI int          wt_test_paint_disk(void* ctx, float u, float v, float radius_uv);
WTAPI int          wt_test_fill(void* ctx);

// ---------------- 原生桌面版 v2 扩展 ----------------
// 显示
WTAPI void         wt_set_white_mode(void* ctx, int on);      // 白模（统一灰白素模）
WTAPI int          wt_get_white_mode(void* ctx);
WTAPI void         wt_set_grid(void* ctx, int on);            // 地面网格
WTAPI int          wt_get_grid(void* ctx);
WTAPI int          wt_get_bg_mode(void* ctx);
// 对称绘制（以 U=0.5 为轴左右镜像）
WTAPI void         wt_set_symmetry(void* ctx, int on);
WTAPI int          wt_get_symmetry(void* ctx);
// 贴花：加载一张 PNG/JPG 作为印章图，使用「贴花」工具在模型上点击盖印
WTAPI int          wt_decal_load(void* ctx, const wchar_t* path);
WTAPI int          wt_decal_has(void* ctx);
WTAPI void         wt_decal_set_rot(void* ctx, float deg);
WTAPI float        wt_decal_get_rot(void* ctx);
// 2D 贴图画板：直接按 UV 坐标在激活槽位的当前图层上绘制（笔刷/橡皮），线段式实时反馈
WTAPI void         wt_stroke_begin(void* ctx);
WTAPI void         wt_stroke_uv(void* ctx, float u0, float v0, float u1, float v1);
WTAPI void         wt_stroke_end(void* ctx);
WTAPI int          wt_stroke_active(void* ctx);
WTAPI void         wt_set_auto_render(void* ctx, int on);     // 0 = 笔画过程中不重绘 3D（供 2D 贴图实时绘制提速）
WTAPI int          wt_layer_thumb_bgra(void* ctx, int idx, uint8_t* out, int tw, int th); // 图层缩略图（BGRA 非预乘，含 alpha；idx 0 = 底图）
WTAPI void         wt_fill_active(void* ctx);                 // 整层填充当前颜色（可撤销）
// 取出当前槽位合成贴图（BGRA，行 0 = v=0，含 alpha）
WTAPI int          wt_grab_slot_bgra(void* ctx, int slot, uint8_t* out, int max_bytes, int* w, int* h);
// 程序化做旧：kind 0 泥尘 / 1 锈迹 / 2 划痕 / 3 流挂雨痕；strength 0..1
WTAPI int          wt_effect(void* ctx, int kind, float strength);
// 图层操作
WTAPI int          wt_layer_duplicate(void* ctx);
WTAPI void         wt_layer_flip(void* ctx, int axis);        // 0 水平翻转 1 垂直翻转（可撤销）

// ---------------- 原生桌面版 v3 扩展（功能全面移植） ----------------
WTAPI int          wt_undo_count(void* ctx);
WTAPI void         wt_orbit(void* ctx, float dyaw, float dpitch);       // 相机环绕（自动旋转/微调）
WTAPI int          wt_layer_move(void* ctx, int idx, int dir);          // 上移 / 下移（+1 靠上层）
WTAPI int          wt_layer_merge_down(void* ctx, int idx);             // 向下合并（无撤销）
WTAPI void         wt_layer_clear(void* ctx, int idx);                  // 清空图层（可撤销）
WTAPI void         wt_layer_set_blend(void* ctx, int idx, int mode);    // 0 正常…10 颜色加深
WTAPI int          wt_layer_get_blend(void* ctx, int idx);
WTAPI void         wt_layer_set_alpha_lock(void* ctx, int idx, int on);
WTAPI int          wt_layer_get_alpha_lock(void* ctx, int idx);
WTAPI void         wt_layer_set_solo(void* ctx, int idx);               // idx<0 关闭
WTAPI int          wt_layer_get_solo(void* ctx);
WTAPI int          wt_layer_blur(void* ctx, float radius_px);           // 模糊当前图层（可撤销）
WTAPI int          wt_import_slot_bgra(void* ctx, int slot, int w, int h, const uint8_t* bgra); // 工程恢复

// ---------------- 原生桌面版 v4 扩展（继续移植） ----------------
WTAPI void         wt_set_brush_shape(void* ctx, int shape);       // 0 圆头 1 方头 2 粉笔
WTAPI int          wt_get_brush_shape(void* ctx);
WTAPI void         wt_set_brush_spacing(void* ctx, float pct);     // 间距（笔刷直径的百分比 2..200）
WTAPI float        wt_get_brush_spacing(void* ctx);
WTAPI void         wt_set_continuous(void* ctx, int on);           // 屏幕平面连续笔刷（跨槽位连续）
WTAPI int          wt_get_continuous(void* ctx);
WTAPI void         wt_decal_set_flip(void* ctx, int fh, int fv);
WTAPI void         wt_decal_get_flip(void* ctx, int* fh, int* fv);
WTAPI void         wt_decal_set_tint(void* ctx, int mode, int r, int g, int b); // mode 0 原色 1 染色
WTAPI int          wt_sel_set_rect(void* ctx, float u0, float v0, float u1, float v1); // UV 矩形选区
WTAPI void         wt_sel_clear(void* ctx);
WTAPI int          wt_sel_has(void* ctx);
WTAPI int          wt_layer_mask_from_sel(void* ctx, int idx);
WTAPI void         wt_layer_mask_enabled(void* ctx, int idx, int on);
WTAPI int          wt_layer_mask_get_enabled(void* ctx, int idx);
WTAPI void         wt_layer_mask_invert(void* ctx, int idx);
WTAPI void         wt_layer_mask_delete(void* ctx, int idx);
WTAPI int          wt_layer_mask_has(void* ctx, int idx);
WTAPI void         wt_set_etch(void* ctx, float depth, float lightX, float lightY); // 刻蚀深度与光源方向
WTAPI int          wt_etch_mask(void* ctx, int mw, int mh, const uint8_t* mask, float u, float v, float widthPx, float rotDeg, float depth); // 刻字/图片浮雕：mask 为 mw*mh 灰度，贴到当前槽位 (u,v) 处
WTAPI int          wt_decal_place_count(void* ctx);
WTAPI int          wt_decal_place_get(void* ctx, int i, float* u, float* v, float* widthPx, float* rotDeg, float* op, int* flags, int* slot);
WTAPI int          wt_decal_place_set(void* ctx, int i, float u, float v, float widthPx, float rotDeg, float op, int flags);
WTAPI void         wt_decal_place_remove(void* ctx, int i);
WTAPI void         wt_decal_place_clear(void* ctx);
WTAPI int          wt_shared_overlay(void* ctx, int slot, int size, uint8_t* outBgra); // 共用区/接缝安全区叠加层：红=UV共用(重叠)区，黄=接缝安全区(共用区外扩2px)

// ---------------- 原生桌面版 v5 扩展（补齐 3D 工具/选项） ----------------
// 对称模式位掩码：bit0(1) = UV X 镜像（U→1-U），bit1(2) = UV Y 镜像（V→1-V），bit2(4) = 3D 左右镜像（世界 X 轴镜像到同槽位）；wt_set_symmetry(1) 等价于 bit0
WTAPI void         wt_set_symmetry_ex(void* ctx, int mask);
WTAPI int          wt_get_symmetry_ex(void* ctx);
// 共用区是否可画（默认 1=可画；0=落笔自动跳过 UV 共用区）
WTAPI void         wt_set_shared_paint(void* ctx, int on);
WTAPI int          wt_get_shared_paint(void* ctx);
// 光照模式：0 默认 1 全方位补光 2 侧向主光
WTAPI void         wt_set_light_mode(void* ctx, int mode);
WTAPI int          wt_get_light_mode(void* ctx);
// 3D 区块选面：wt_set_tool(WT_TOOL_REGION) 后在视口拖框选面；wt_region_fill 用当前颜色填充（可撤销）；wt_region_clear 取消选择
WTAPI int          wt_region_count(void* ctx);
WTAPI int          wt_region_slot_stats(void* ctx, int* activeSlot, int* activeFaces, int* otherFaces, int* outSlots, int* outFaces, int maxN); // 选区按部位统计
WTAPI int          wt_region_fill(void* ctx);
WTAPI void         wt_region_clear(void* ctx);
// 槽位多选导出：只导出给定槽位索引（n<=0 取消过滤，恢复“已绘制槽位全部导出”）
WTAPI void         wt_set_export_filter(void* ctx, const int* slots, int n);
WTAPI void         wt_set_etch_color(void* ctx, int on);   // 刻蚀着色：刻蚀明暗带上当前画笔色的色调
WTAPI int          wt_get_etch_color(void* ctx);
WTAPI int          wt_decal_place_dup(void* ctx, int i);   // 复制一份落点（略微错开），返回新落点索引，失败 -1
WTAPI int          wt_get_hover_uv(void* ctx, float* u, float* v, int* slot); // 最近一次悬停拾取的 UV/槽位

// ===== v6：按原版逐项补齐按钮背后的真实行为 =====
// 笔刷动态：抖动 0..60%，角度 0..180°，平滑 0..80%，marker=1 斜头马克笔（半透明平涂不叠深）
WTAPI void         wt_set_brush_dynamics(void* ctx, float jitterPct, float angleDeg, float smoothPct, int marker);
WTAPI void         wt_get_brush_dynamics(void* ctx, float* jitterPct, float* angleDeg, float* smoothPct, int* marker);
// 吸管取色后自动切回画笔
WTAPI void         wt_set_pick_auto_back(void* ctx, int on);
WTAPI int          wt_get_pick_auto_back(void* ctx);
// 旧化“只作用于当前区块选区”
WTAPI void         wt_set_effect_region_only(void* ctx, int on);
WTAPI int          wt_get_effect_region_only(void* ctx);
// 刻蚀独立颜色（on=1 用 r,g,b；on=0 不着色）
WTAPI void         wt_set_etch_color_rgb(void* ctx, int on, int r, int g, int b);
WTAPI void         wt_get_etch_color_rgb(void* ctx, int* on, int* r, int* g, int* b);
// 最近一次在 3D 模型上左键落点的 UV/槽位与序号（用于刻字/刻图“点模型落字”）
WTAPI int          wt_get_last_click(void* ctx, float* u, float* v, int* slot, int* seq);
WTAPI void         wt_clear_last_click(void* ctx);
// 贴花落点方式：0 共享 UV（默认），1 单面绘制（碰到 UV 共用区直接截掉）
WTAPI void         wt_decal_set_scope(void* ctx, int single);
WTAPI int          wt_decal_get_scope(void* ctx);
// 贴花双色配色：内部色/外部色（按原图主色/描边色自动分配）；on=0 恢复原色。用于之后新落的贴花
WTAPI void         wt_decal_set_tint2(void* ctx, int on, int inR, int inG, int inB, int outR, int outG, int outB);
WTAPI void         wt_decal_get_tint2(void* ctx, int* on, int* inR, int* inG, int* inB, int* outR, int* outG, int* outB);
// 当前贴花原图自动提取的配色（内部/外部）
WTAPI int          wt_decal_palette(void* ctx, int* inR, int* inG, int* inB, int* outR, int* outG, int* outB);
// 对某个已落贴花单独应用/恢复配色
WTAPI int          wt_decal_place_set_tint(void* ctx, int i, int on, int inR, int inG, int inB, int outR, int outG, int outB);
WTAPI int          wt_decal_place_get_tint(void* ctx, int i, int* on, int* inR, int* inG, int* inB, int* outR, int* outG, int* outB);
// 选中落点（3D 选择对象工具 / 落点列表点击）：返回/设置当前选中索引（-1 无）
WTAPI int          wt_decal_place_selected(void* ctx);
WTAPI void         wt_decal_place_select(void* ctx, int i);
// 导出高级选项（对应原版 3D 导出设置）
// ddsFormat: 0 A8R8G8B8 原始 / 1 DXT5 / 2 DXT1；mipMode: 0 完整 Mip 链 / 1 只写一层
// size: 0 按贴图原尺寸 / 256 / 512 / 1024 / 2048 / 4096；bleedPx: 0/2/4/8/16 边缘扩散
// seamFill: 0/1 UV 岛外填充（透明边缘向内扩散）；normalMap: 0/1 生成 _n；normalStrength 0..4
WTAPI void         wt_set_export_options(void* ctx, int ddsFormat, int mipMode, int size, int bleedPx, int seamFill, int normalMap, float normalStrength);
WTAPI void         wt_get_export_options(void* ctx, int* ddsFormat, int* mipMode, int* size, int* bleedPx, int* seamFill, int* normalMap, float* normalStrength);
// BLK 文件名（载具内部名）与 BLK 内 name:t 名称；留空恢复默认
WTAPI void         wt_set_export_names(void* ctx, const wchar_t* blkStem, const wchar_t* innerName);
WTAPI int          wt_get_export_names(void* ctx, wchar_t* blkStem, int stemChars, wchar_t* innerName, int innerChars);
// 重做步数（历史列表显示用）
WTAPI int          wt_redo_count(void* ctx);
// 3D 画笔光标圆环（on=0 时用箭头，on=1 时画笔类工具用十字光标）
WTAPI void         wt_set_show_brush_ring(void* ctx, int on);
WTAPI int          wt_get_show_brush_ring(void* ctx);
// 数位板：pressureOn 笔压、curve 0..3 曲线档、minPct 最小笔径%、alphaOn 笔压影响不透明度、eraserTip 笔尾橡皮、rejectTouch 忽略手指
WTAPI void         wt_set_pen_options(void* ctx, int pressureOn, int curve, int minPct, int alphaOn, int eraserTip, int rejectTouch);
WTAPI void         wt_get_pen_options(void* ctx, int* pressureOn, int* curve, int* minPct, int* alphaOn, int* eraserTip, int* rejectTouch);

// ===== v7：按网页版 perf141 逐项补齐（共用区检测 / 点选区块 / 连通填充 / 3D 共用区显示） =====
// 共用区检测（口径同网页版 ensureShared）：同一网格+材质的面对比，UV 质心落在另一面内则两面都标共用；退化面不参与；
// 独占 texel = 被任意面覆盖且不被任何共用面覆盖。任何一项输出指针可为 nullptr。
WTAPI int          wt_shared_stats(void* ctx, int* totalFaces, int* sharedFaces, int* texCovered, int* texExclusive, double* texelSafeRatio, double* areaSafeRatio);
WTAPI int          wt_slot_coverage(void* ctx, int idx, int* covered, int* exclusive); // 某槽位逐 texel 覆盖/独占像素数
// 3D 视口显示共用区：红色半透明覆盖共用面 + 红色边线（与 2D 叠加层同一份判定结果）
WTAPI void         wt_set_shared_view(void* ctx, int on);
WTAPI int          wt_get_shared_view(void* ctx);
// 3D 区块「点选」：在屏幕坐标 (x,y) 点一块连续曲面片（共边相邻 + 法线夹角 ≤ 78°，同网格同材质；共用区可画=关时跳过共用面）
// mode: 0 替换 / 1 加选(Shift) / 2 减选(Ctrl)；返回选区面数
WTAPI int          wt_region_click(void* ctx, int x, int y, int mode);
WTAPI int          wt_region_paint(void* ctx, int x, int y, int mode); // 单面拖划粒度：0 替换 1 加划 2 减划
// 填充工具（点击处同色连通泛洪，限定在落点所在连续曲面片的 UV 岛内，颜色容差 tol 0..1）；返回填充像素数，0=失败
WTAPI int          wt_flood_fill(void* ctx, int x, int y, float tol);

// ===== v18：贴花选框手柄（对齐网页版 objSel3：四角缩放手柄 + 顶部旋转圆点）=====
// out10 = [nwX,nwY, neX,neY, seX,seY, swX,swY, rotX,rotY]（视口像素坐标）；仅 SELECT 工具且选中可见贴花时返回 1
WTAPI int          wt_decal_overlay_geom(void* ctx, float* out10);
// 自检/测试：从指定手柄（1..4 四角 nw/ne/se/sw，5 旋转圆点）按下并拖动 (dx,dy) 像素，松开；返回 1=成功进入手柄拖拽
WTAPI int          wt_test_decal_click(void* ctx, int x, int y);
WTAPI int          wt_test_decal_handle_drag(void* ctx, int handle, int dx, int dy);

// ===== v24：Agent 全功能扩展（相机读写 / 包围盒 / 面数 / UV 投影 / 贴花落点新增） =====
WTAPI int          wt_get_camera(void* ctx, float* yaw, float* pitch, float* dist, float* fov, float* tx, float* ty, float* tz);
// flags: bit0 yaw bit1 pitch bit2 dist bit3 fov bit4 target(tx,ty,tz)
WTAPI void         wt_set_camera_orbit(void* ctx, float yaw, float pitch, float dist, float fov, float tx, float ty, float tz, int flags);
WTAPI int          wt_model_bbox(void* ctx, float* min3, float* max3);
WTAPI int          wt_slot_faces(void* ctx, int slot);
// 把槽位 slot 上 UV=(u,v) 的模型表面点投影到视口像素坐标；返回 1=该 UV 落在该槽位某个三角面上
WTAPI int          wt_uv_project(void* ctx, int slot, float u, float v, float* outX, float* outY, float* outDepth);
// 以当前贴花图为内容在 (u,v) 新增一个落点（flags 同 wt_decal_place_set：1镜像 2水平翻转 4垂直翻转 8染色 16隐藏 32单面）；返回该落点序号，<0 失败
WTAPI int          wt_decal_place_add(void* ctx, float u, float v, float widthPx, float rotDeg, float op, int flags, int slot);
// 直接把整张 BGRA 写入指定槽位指定绘画图层（可撤销；w/h 必须等于槽位贴图尺寸）
WTAPI int          wt_layer_set_pixels_bgra(void* ctx, int slot, int layer, int w, int h, const uint8_t* bgra);

// ===== v25：Agent 贴图读写 + UV 岛/重叠面查询（对齐 perf141 uv.islands / uv.lookup） =====
// 读取指定槽位指定图层的 BGRA 像素（layer 0 = 底图，>=1 = 绘画图层；未分配像素时输出全透明）。返回 1=成功。
WTAPI int          wt_grab_layer_bgra(void* ctx, int slot, int layer, uint8_t* out, int max_bytes, int* w, int* h);
// 查 UV 岛，返回 JSON 字节数（含结尾 0）；out 为空或容量不足时只返回所需长度；出错返回 -1。
// slot < 0 表示全部槽位；sort = "area" | "u" | "v"；limit 默认 40。
WTAPI int          wt_uv_islands_json(void* ctx, int slot, const char* sort, int limit, char* out, int out_cap);
// 查一个 UV 点命中的所有三角面，返回 JSON 字节数（含结尾 0）；出错返回 -1。slot < 0 表示全部槽位；limit 默认 16。
WTAPI int          wt_uv_lookup_json(void* ctx, int slot, float u, float v, int limit, char* out, int out_cap);

// ===== v26：3D→UV 多视图/多槽位受限投影 + UV 岛溢出清理 + 3D 拾取详情 =====
// 一个视图：PNG/JPG 文件路径 + 世界坐标系中的方向/横纵轴范围；每个三角面按法线点积选视图。
typedef struct WtProjView {
    const wchar_t* path;
    float dir[3];
    int hAxis;            // 0=x 1=y 2=z
    float hMin, hMax;
    int vAxis;
    float vMin, vMax;
    int flipH, flipV;
    float threshold;      // 法线点积下限，默认 0.15
    int priority;         // 0=按传入顺序；越大越优先
    int sample;           // 0=bilinear 1=nearest
} WtProjView;
typedef struct WtIslandSel { int slot; int islandId; } WtIslandSel;
// slotFilter: -1=所有槽位；否则只投影该槽位。sels 非空时只写选中 UV 岛（slot=-1 表示套用到 slotFilter）。
// triList 非空时再限制到指定全局三角序号。applyLayer=0 用各槽位当前活动绘画层。
// dryRun=1 只统计不写入。返回 JSON：每槽位覆盖/写入/跳过统计，spillPx 恒为 0（结构上只写目标岛/面）。
WTAPI int          wt_project_views(void* ctx, int slotFilter, const WtProjView* views, int nViews,
                                    int hasBase, int br, int bg, int bb, int dryRun,
                                    const WtIslandSel* sels, int nSels, const int* triList, int nTris,
                                    int applyLayer, float minIslandAreaPct, float minTriArea,
                                    char* outJson, int outCap);
// 把指定槽位图层中“不属于选中 UV 岛”的已改动像素恢复为底图色（dryRun=1 只统计溢出像素数，不写入）。
WTAPI int          wt_restore_outside_islands(void* ctx, int slot, int layer,
                                              const WtIslandSel* sels, int nSels, int dryRun,
                                              char* outJson, int outCap);
// 屏幕点拾取的 3D 详情：返回槽位/三角序号/UV 岛/UV；返回 1=命中。
WTAPI int          wt_pick_info(void* ctx, int x, int y, int* slot, int* triIndex, int* islandId, float* u, float* v);

// 返回各槽位每个 UV 岛的 3D 几何信息（世界包围盒/面积/面积加权法线/面数/贴图占比），用于 3D+多贴图选岛。
WTAPI int          wt_island_geo_json(void* ctx, int slot, char* outJson, int outCap);

#ifdef __cplusplus
}
#endif