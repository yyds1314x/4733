// 战雷涂装工坊 · 原生内核内部头
#pragma once
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi.h>
#include <wincodec.h>
#include <DirectXMath.h>
#include <vector>
#include <string>
#include <functional>
#include <map>
#include <unordered_map>
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdarg>
#include "wtcore.h"

using namespace DirectX;

struct WtLayer {
    std::vector<uint8_t> px;   // BGRA, 直通 alpha（第 0 层为空，用 base）
    bool visible = true;
    float opacity = 1.0f;
    bool painted = false;
    int blend = 0;             // 0 正常 1 正片叠底 2 滤色 3 叠加 4 柔光 5 强光 6 变亮 7 变暗 8 差值 9 颜色减淡 10 颜色加深 11 相加
    bool alphaLock = false;    // 锁透明：只改已有像素的颜色/透明度，不新增透明区域
    std::vector<uint8_t> mask; // 图层蒙版（W*H，0..255 乘到图层 alpha）
    bool maskOn = true;
};

struct WtDecalPlace {
    int layer = 1;
    float cx = 0, cy = 0, widthPx = 0, rotRad = 0, op = 1.0f;
    bool mirror = false, flipH = false, flipV = false, tintOn = false, hidden = false;
    bool singleScope = false;        // 该落点按“单面绘制”生成（避开 UV 共用区）
    float tint[3] = { 1, 1, 1 };      // 内部色
    float tintOut[3] = { 0.07f, 0.07f, 0.07f }; // 外部色
    float palIn[3] = { 1, 1, 1 }, palOut[3] = { 0.07f, 0.07f, 0.07f }; // 原图自动提取的主色/描边色
    int iw = 0, ih = 0;
    std::vector<uint8_t> px;
    std::vector<int> islandTris;     // 单面绘制：落点所在连续曲面片的三角形序号（全局 k）
};
struct WtSlot {
    std::wstring name;         // 贴图槽文件名主干，如 su_100_body_c
    int W = 0, H = 0;
    std::vector<uint8_t> base;     // BGRA
    std::vector<WtLayer> layers;   // [0] 底图（只读）
    int active = 1;
    int solo = -1;                 // 独奏图层（>=1 生效）
    std::vector<uint8_t> sel;      // 选区（W*H，0/255），空=无选区
    std::vector<uint8_t> comp;     // BGRA 合成结果
    std::vector<WtDecalPlace> decals;      // 贴花落点列表（可编辑）
    std::vector<uint8_t> decalBasePx;      // 贴花前的图层像素快照
    int decalBaseLayer = 0;
    bool decalBaseValid = false;
    int dirtyX0 = 0, dirtyY0 = 0, dirtyX1 = 0, dirtyY1 = 0; bool hasDirty = false;
    ID3D11Texture2D* tex = nullptr;
    ID3D11ShaderResourceView* srv = nullptr;
    std::vector<uint8_t> sharedMask; bool sharedMaskBuilt = false; // 1=UV 共用/禁画 texel（非独占）
    std::vector<uint8_t> covMask;      // 1=被任意三角面覆盖的 texel
    std::vector<uint8_t> exclMask;     // 1=独占（可画）texel = cov && !被共用面覆盖
    // 与网页版 sharedStats 同口径的每槽位统计
    int stFaces = 0, stSharedFaces = 0, stCovered = 0, stExclusive = 0;
    double stAreaTotal = 0, stAreaSafe = 0;
    // 桥接模式：贴图由外部（界面层绘制结果）注入，尺寸可以与原始贴图不同
    bool extTex = false;
    int extW = 0, extH = 0;
};

struct WtUndo {
    int slot = 0, layer = 0;
    int x0 = 0, y0 = 0, x1 = 0, y1 = 0;
    std::vector<uint8_t> oldPx, newPx;
};

struct WtPrim { int idxStart = 0, idxCount = 0, slot = 0; };
struct WtVertex { float px, py, pz, nx, ny, nz, u, v; };

struct WtModel {
    std::vector<WtVertex> verts;
    std::vector<uint32_t> indices;
    std::vector<WtPrim> prims;
    std::vector<WtSlot> slots;
    float minb[3] = {0,0,0}, maxb[3] = {0,0,0};
    float cx = 0, cy = 0, cz = 0, radius = 1;
    std::wstring name;       // 模型文件名主干
    std::wstring path;
    int tris = 0;
    std::vector<uint8_t> triShared;      // 每个三角形 k 是否共用面（UV 质心落在同组另一面内，双向）
    std::vector<uint8_t> triDegenerate;  // UV 退化面（不参与共用判定）
    bool sharedBuilt = false;
    int totalFaceCount = 0, sharedFaceCount = 0;
    double texelSafeRatio = 1.0, areaSafeRatio = 1.0;
};

struct WtCtx {
    bool offline = false;
    HWND hwnd = nullptr;
    HWND parent = nullptr;
    int W = 0, H = 0;
    ID3D11Device* dev = nullptr;
    ID3D11DeviceContext* dc = nullptr;
    IDXGISwapChain* sc = nullptr;
    ID3D11Texture2D* texMsaa = nullptr;
    ID3D11RenderTargetView* rtvMsaa = nullptr;
    ID3D11Texture2D* texResolve = nullptr;
    ID3D11RenderTargetView* rtvResolve = nullptr;
    ID3D11Texture2D* texDepth = nullptr;
    ID3D11DepthStencilView* dsv = nullptr;
    // 拾取
    ID3D11Texture2D* texPick = nullptr;
    ID3D11RenderTargetView* rtvPick = nullptr;
    ID3D11Texture2D* texPickDepth = nullptr;
    ID3D11DepthStencilView* dsvPick = nullptr;
    ID3D11Texture2D* texPickStaging = nullptr;
    // 状态
    ID3D11RasterizerState* rsSolid = nullptr;
    ID3D11RasterizerState* rsWire = nullptr;
    ID3D11DepthStencilState* dsOn = nullptr;
    ID3D11DepthStencilState* dsOff = nullptr;
    ID3D11DepthStencilState* dsNoWrite = nullptr;
    ID3D11BlendState* bsOpaque = nullptr;
    ID3D11BlendState* bsAlpha = nullptr;
    ID3D11SamplerState* samp = nullptr;
    // 着色器
    ID3D11VertexShader* vsBg = nullptr; ID3D11PixelShader* psBg = nullptr;
    ID3D11VertexShader* vsMesh = nullptr; ID3D11PixelShader* psMesh = nullptr;
    ID3D11VertexShader* vsWire = nullptr;
    ID3D11VertexShader* vsUnlit = nullptr; ID3D11PixelShader* psUnlit = nullptr;
    ID3D11VertexShader* vsPick = nullptr; ID3D11PixelShader* psPick = nullptr;
    ID3D11InputLayout* ilMesh = nullptr;
    ID3D11Buffer* cbMesh = nullptr;
    ID3D11Buffer* cbGrid = nullptr;
    ID3D11Buffer* cbPick = nullptr;
    ID3D11Buffer* cbBg = nullptr;
    // 屏幕空间 2D 叠加（贴花选框四角/旋转圆点，v18）
    ID3D11VertexShader* vs2d = nullptr; ID3D11PixelShader* ps2d = nullptr;
    ID3D11InputLayout* il2d = nullptr; ID3D11Buffer* cb2d = nullptr; ID3D11Buffer* vb2d = nullptr; int vb2dCap = 0;
    ID3D11Buffer* gridVB = nullptr; int gridCount = 0;
    // 模型 GPU 资源
    ID3D11Buffer* vb = nullptr; ID3D11Buffer* ib = nullptr;
    WtModel model;
    bool hasModel = false;
    std::wstring blkTemplatePath, blkTemplateText;
    // 相机
    float yaw = 0.62f, pitch = 0.36f, dist = 10.0f, fov = 0.62f;
    float tx = 0, ty = 0, tz = 0;
    // 工具
    int tool = WT_TOOL_BRUSH;
    float color[3] = {0.78f, 0.17f, 0.13f};
    float brushSize = 64.0f, brushHard = 0.6f, brushOp = 0.9f;
    int brushShape = 0;        // 0 圆头 1 方头 2 噪点 3 条纹 4 贴花笔尖
    float brushJitter = 0.0f;  // 抖动 0..0.6
    float brushAngle = 0.0f;   // 角度 0..180 度
    float brushSmooth = 0.0f;  // 平滑 0..0.8
    bool brushMarker = false;  // 马克笔预设：斜头半透明平涂不叠深
    float smoothU = 0, smoothV = 0; bool smoothValid = false;
    unsigned int stampSeq = 0;
    bool pickAutoBack = false; // 吸管取色后自动切回画笔
    bool effectRegionOnly = false; // 旧化只作用于当前区块选区
    float etchColorRGB[3] = { 1, 1, 1 }; // 刻蚀独立颜色
    float decalTintIn[3] = { 1, 1, 1 }, decalTintOut[3] = { 0.07f, 0.07f, 0.07f };
    float decalPalIn[3] = { 1, 1, 1 }, decalPalOut[3] = { 0.07f, 0.07f, 0.07f };
    bool decalSingleScope = false;
    // 最近一次 3D 落点（刻字/刻图点模型落字）
    float clickU = 0, clickV = 0; int clickSlot = -1; int clickSeq = 0;
    // 3D 选择对象（贴花落点选中/拖动）
    int selPlace = -1, selPlaceSlot = -1;
    bool placeDrag = false; float dragLastU = 0, dragLastV = 0;
    // 贴花选框手柄（v18）：1..4 四角缩放（nw/ne/se/sw），5 旋转圆点
    int selHandle = 0;
    float selDragCx = 0, selDragCy = 0, selDragDist = 1, selDragAngle = 0, selDragW = 0, selDragRot = 0;
    // 区块选区叠加模式：0 替换 1 Shift 加选 2 Ctrl 减选
    int regionMode = 0; std::vector<int> regionBase;
    // 导出高级选项
    int expDdsFormat = 0, expMipMode = 0, expSize = 0, expBleed = 4, expSeamFill = 1, expNormal = 0;
    float expNormalStrength = 1.0f;
    std::wstring expBlkStem, expInnerName;
    bool showBrushRing = true;
    int penPressureOn = 1, penCurve = 1, penMinPct = 15, penAlphaOn = 1, penEraserTip = 1, penRejectTouch = 1;
    float penPressure = 1.0f;
    float etchDepth = 1.0f;    // 刻蚀深度 0.3..3
    float etchLightX = -0.6f, etchLightY = -0.6f; // 刻蚀光源方向
    float brushSpacing = 0.11f; // 间距（相对笔刷直径的比例）
    bool continuousPaint = true; // 跨槽位连续绘制
    int decalTintMode = 0;     // 0 原色 1 染色
    float decalTint[3] = { 1, 1, 1 };
    bool decalFlipH = false, decalFlipV = false;
    bool wireframe = false;
    bool autoRender = true; // 2D 贴图实时绘制时暂停 3D 渲染，避免每帧白跑一遍 3D
    // 输入
    bool ldown = false, rdown = false, mdown = false, shift = false, ctrl = false, alt = false;
    int lastX = 0, lastY = 0, downX = 0, downY = 0;
    bool haveUv = false; float lastU = 0, lastV = 0; int lastSlot = -1;
    bool strokeActive = false;
    std::vector<uint8_t> strokeOld;
    int strokeLayer = 0, strokeSlot = 0;
    int sdX0 = 0, sdY0 = 0, sdX1 = 0, sdY1 = 0; bool sdHas = false;
    bool lineMode = false; float lineU0 = 0, lineV0 = 0;
    int hovering = 0; float hoverU = 0, hoverV = 0;
    int activeSlotIndex = 0;
    float lastU0 = 0, lastV0 = 0;
    // 撤销
    std::vector<WtUndo> undoStack, redoStack;
    // 杂项
    std::wstring lastError;
    LARGE_INTEGER fpsT0{}; int fpsFrames = 0; float fps = 0;
    float renderMs = 0;
    // 桥接模式（原生视口叠在网页界面上：内核只负责 D3D11 渲染，输入事件转发给宿主窗口）
    bool bridge = false;
    bool trackingMouse = false;
    bool extCam = false;
    float camEye[3] = {0, 0, 0};
    float camTarget[3] = {0, 0, 0};
    float camUp[3] = {0, 1, 0};
    float camFov = 0.663f;   // 垂直视场角（弧度）
    bool showGrid = true;
    int bgMode = 0;            // 0 深黑 / 1 工业灰 / 2 浅灰（与界面「背景」按钮对齐）
    bool whiteMode = false;    // 白模模式
    bool symmetry = false;     // U=0.5 镜像对称绘制（兼容旧字段）
    int symMask = 0;           // bit0 UV X 镜像, bit1 UV Y 镜像
    bool sharedPaint = true;   // 共用区可画（false=落笔跳过共用区）
    bool showShared3D = false; // 3D 视口显示共用区（红色覆盖共用面 + 红线）
    ID3D11Buffer* sharedFillVB = nullptr; int sharedFillVerts = 0;
    ID3D11Buffer* sharedWireVB = nullptr; int sharedWireVerts = 0;
    bool sharedVBBuilt = false;
    int contPrevX = 0, contPrevY = 0; // 屏幕平面笔刷上一个采样点
    int lightMode = 0;         // 0 默认 1 全方位补光 2 侧向主光
    bool etchColor = false;    // 刻蚀着色
    std::vector<int> exportSlots; // 槽位多选导出过滤（空=不过滤）
    std::vector<int> regionTris;  // 3D 选中的三角形序号（全局 indices 的第 k 个三角形）
    bool regionDrag = false; int regX0 = 0, regY0 = 0, regX1 = 0, regY1 = 0;
    int regionPrevX = 0, regionPrevY = 0;   // 区块拖划选面上一采样点（每 1px 补射线）
    bool regionHideOverlay = false;         // 填充后临时隐藏线框和高亮（下次改选区恢复）
    ID3D11Buffer* regionGridVB = nullptr; int regionGridVerts = 0; // 区块全车网格（去重边，单独 VB，避免叠画发亮）
    ID3D11Buffer* regionVB = nullptr; int regionVerts = 0;
    ID3D11Buffer* regionEdgeVB = nullptr; int regionEdgeVerts = 0;
    bool airBrush = false;                  // 喷枪：软雾 + 随机颗粒（与网页版 drawDotAt('air') 同算法）
    // 贴花图（BGRA，贴图原始像素）
    int decalW = 0, decalH = 0;
    std::vector<uint8_t> decalPx;
    float decalRotDeg = 0.0f;
    float pbrRough = -1.0f;    // <0 表示用内核默认高光；否则由界面层按材质/白模传入
    float pbrMetal = 0.0f;
    // 桥接模式读回（离线渲染到 texResolve 后拷给界面层显示）
    ID3D11Texture2D* texGrab = nullptr;
    int grabW = 0, grabH = 0;
};

// 桥接输入转发：内核视口窗口收到鼠标/键盘事件后 PostMessage 给父窗口
// 消息号 WM_APP + 0x60，wParam 低 8 位事件号（见 WT_EV_*），次 4 位修饰键，高 16 位滚轮增量；lParam 低/高 16 位为 x/y
#define WT_BRIDGE_MSG (WM_APP + 0x60)
#define WT_EV_LDOWN   1
#define WT_EV_MDOWN   2
#define WT_EV_RDOWN   3
#define WT_EV_LUP     4
#define WT_EV_MUP     5
#define WT_EV_RUP     6
#define WT_EV_MOVE    7
#define WT_EV_WHEEL   8
#define WT_EV_DBLCLK  9
#define WT_EV_LEAVE   10
#define WT_EV_KEYDOWN 11
#define WT_EV_KEYUP   12
#define WT_EV_CANCEL  13

// util
std::wstring Utf8ToWide(const std::string& s);
std::string WideToUtf8(const std::wstring& s);
std::wstring LowerExt(const std::wstring& path);
std::wstring FileStem(const std::wstring& path);
std::wstring FileName(const std::wstring& path);
void WtLog(const wchar_t* fmt, ...);
void WtSetError(WtCtx* c, const wchar_t* fmt, ...);
bool WicDecode(const uint8_t* data, size_t len, int& W, int& H, std::vector<uint8_t>& bgra);
bool WicSavePng(const wchar_t* path, const uint8_t* bgra, int W, int H, int stride);
bool ReadWholeFile(const wchar_t* path, std::vector<uint8_t>& out);
bool LoadGlbIntoModel(const wchar_t* path, WtModel& m, std::wstring& err);
bool WriteDdsFile(const wchar_t* path, const std::vector<uint8_t>& bgra, int W, int H, int format, std::wstring& err);
bool WriteDdsFileEx(const wchar_t* path, const std::vector<uint8_t>& bgra, int W, int H, int format, int mipMode, std::wstring& err);
std::wstring BuildBlkText(const std::wstring& tmpl, const std::vector<std::wstring>& paintedSlots);
bool WriteTextFileUtf8(const wchar_t* path, const std::wstring& text);
bool MakeDirs(const std::wstring& dir);
std::wstring JoinPath(const std::wstring& a, const std::wstring& b);
bool FileExistsW(const std::wstring& p);

// render / paint (wtcore_render.cpp)
void ComposeSlotRect(WtSlot& s, int x0, int y0, int x1, int y1);
void WtBuildSharedInfo(WtModel& m);
void ComposeSlotAll(WtSlot& s);
void EnsureSlotGpu(WtCtx* c, WtSlot& s);
void FlushSlotDirty(WtCtx* c, WtSlot& s);
void UploadSlotRect(WtCtx* c, WtSlot& s, int x0, int y0, int x1, int y1);
void StampDisk(WtCtx* c, WtSlot& s, WtLayer& L, float cx, float cy, float radius, float hard, float op, bool eraser);
void PaintStrokeUV(WtCtx* c, float u0, float v0, float u1, float v1);
void BeginStroke(WtCtx* c);
void EndStroke(WtCtx* c);
void PushUndoFromSnapshot(WtCtx* c, int slotIdx);
void RenderFrame(WtCtx* c);
void FitView(WtCtx* c);
void SetViewPreset(WtCtx* c, int preset);
void UpdateStatus(WtCtx* c);
std::wstring GetStatusText(WtCtx* c);