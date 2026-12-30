// 战雷涂装工坊 · 原生内核：D3D11 渲染器、GPU 拾取、绘制/图层/撤销、导出、窗口与交互
#include "wtcore_internal.h"
#include <functional>
#include <cstring>
#include <array>
#include <unordered_set>

static std::wstring g_lastError;
static const wchar_t* kWndClass = L"WtViewportNative";
static ID3D11PixelShader* g_psWire = nullptr;
static ID3D11VertexShader* g_vsWire = nullptr;
static void RebuildRegionGrid(WtCtx* c);

// ---------------- 着色器源码 ----------------
static const char* kBgHlsl = R"(
cbuffer BgCB : register(b0) {
    float4 gBgTop;
    float4 gBgBot;
};
struct VSOut { float4 pos : SV_POSITION; float t : TEXCOORD0; };
VSOut VSBg(uint id : SV_VertexID) {
    VSOut o;
    float2 p[3] = { float2(-1,-1), float2(3,-1), float2(-1,3) };
    o.pos = float4(p[id], 1, 1);
    o.t = p[id].y * 0.5 + 0.5;
    return o;
}
float4 PSBg(VSOut i) : SV_Target {
    float3 c = lerp(gBgBot.rgb, gBgTop.rgb, saturate(i.t));
    return float4(c, 1);
}
)";

static const char* k2dHlsl = R"(
cbuffer Cb2D : register(b0) {
    float4 gScreen;
};
struct VSIn { float2 pos : POSITION; float4 col : COLOR0; };
struct VSOut { float4 pos : SV_POSITION; float4 col : COLOR0; };
VSOut VS2D(VSIn i) {
    VSOut o;
    o.pos = float4((i.pos.x / gScreen.x) * 2.0 - 1.0, 1.0 - (i.pos.y / gScreen.y) * 2.0, 0, 1);
    o.col = i.col;
    return o;
}
float4 PS2D(VSOut i) : SV_Target { return i.col; }
)";

struct V2D { float x, y; float r, g, b, a; };

static const char* kMeshHlsl = R"(
cbuffer CB : register(b0) {
    float4x4 mWorld;
    float4x4 mViewProj;
    float4 vCam;
    float4 vLightKey;
    float4 vLightFill;
    float4 vParams;
    float4 vMisc; /* x>0：共用区显示时整车半透明 alpha（0.32），让内部共用面显示出来 */
};
struct VSIn { float3 pos : POSITION; float3 nrm : NORMAL; float2 uv : TEXCOORD0; };
struct VSOut { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; };
VSOut VSMesh(VSIn i) {
    VSOut o;
    float4 p = mul(float4(i.pos, 1), mWorld);
    o.wp = p.xyz;
    o.pos = mul(p, mViewProj);
    o.n = mul(i.nrm, (float3x3)mWorld);
    o.uv = i.uv;
    return o;
}
VSOut VSWire(VSIn i) {
    VSOut o;
    float4 p = mul(float4(i.pos, 1), mWorld);
    o.wp = p.xyz;
    o.pos = mul(p, mViewProj);
    /* 线框叠加往相机方向偏一点深度，避免与已画三角面同深度被剔除 */
    o.pos.z -= 0.0012 * o.pos.w;
    o.n = mul(i.nrm, (float3x3)mWorld);
    o.uv = i.uv;
    return o;
}
Texture2D tex0 : register(t0);
SamplerState samp0 : register(s0);
float4 PSMesh(VSOut i) : SV_Target {
    float4 t = tex0.Sample(samp0, i.uv);
    float3 alb = pow(saturate(t.rgb), 2.2);
    if (vParams.z > 0.5) alb = float3(0.52, 0.53, 0.55); // 白模（素模）
    float3 n = normalize(i.n);
    float hemi = n.y * 0.5 + 0.5;
    float3 lk = normalize(vLightKey.xyz);
    float3 lf = normalize(vLightFill.xyz);
    float ambK = 1.0, keyW = vLightKey.w, fillW = vLightFill.w;
    float3 extra = float3(0, 0, 0);
    if (vParams.w > 1.5) {
        /* 侧向主光：主光从左侧低位打过来，环境光压低、明暗对比更强 */
        lk = normalize(float3(-0.86, 0.34, 0.26));
        ambK = 0.68; keyW = vLightKey.w * 1.25; fillW = vLightFill.w * 0.45;
    } else if (vParams.w > 0.5) {
        /* 全方位补光：环境光抬高 + 三向补光，暗部不再死黑 */
        ambK = 1.42; keyW = vLightKey.w * 0.78; fillW = vLightFill.w * 1.15;
        float d3 = saturate(dot(n, normalize(float3(-lk.x, 0.55, -lk.z))));
        extra = float3(0.85, 0.88, 0.95) * d3 * 0.42;
    }
    float3 amb = lerp(float3(0.15, 0.17, 0.20), float3(0.44, 0.48, 0.54), hemi) * ambK;
    float d1 = saturate(dot(n, lk));
    float d2 = saturate(dot(n, lf));
    float3 col = alb * (amb + d1 * keyW * float3(1.0, 0.97, 0.92) + d2 * fillW * float3(0.60, 0.68, 0.86) + extra);
    float3 v = normalize(vCam.xyz - i.wp);
    float3 h = normalize(v + lk);
    float specExp = 42.0, specK = 0.18;
    if (vParams.x >= 0.0) {
        /* 界面「材质」预设 / 白模：粗糙度越大高光越暗越散，金属度提高高光强度 */
        float r = saturate(vParams.x);
        specExp = exp2(lerp(6.6, 3.0, r));
        specK = lerp(0.34, 0.04, r) * (1.0 + 1.2 * saturate(vParams.y));
    }
    float spec = pow(saturate(dot(n, h)), specExp) * specK * d1;
    col += spec;
    float rim = pow(1.0 - saturate(dot(n, v)), 3.0) * 0.10;
    col += rim * float3(0.75, 0.82, 1.0);
    col = (col * (2.51 * col + 0.03)) / (col * (2.43 * col + 0.59) + 0.14);
    col = saturate(col);
    col = pow(col, 1.0 / 2.2);
    float outA = 1.0; /* 载具保持不透明：不做透明载具 */
    return float4(col, outA);
}
float4 PSWire(VSOut i) : SV_Target {
    if (vParams.w > 6.5) return float4(0.616, 1.0, 0.812, 0.35); // 区块填充后：选区描边调淡（同网页版 hideRegionOverlaysAfterFill）
    if (vParams.w > 5.5) return float4(0.616, 1.0, 0.812, 0.90); // 区块选区描边（网页版 0x9dffcf / 0.9）
    if (vParams.w > 4.5) return float4(1.0, 0.22, 0.16, 0.95);  // 共用面红色边线
    if (vParams.w > 3.5) return float4(0.345, 0.784, 1.0, 0.11); // 区块工具：全车三角网格（去重边 + 外扩，降低叠线噪声，观感更干净）
    if (vParams.w > 2.5) return float4(1.0, 0.16, 0.12, 0.40);  // 3D 共用区：红玻璃覆盖共用面
    if (vParams.w > 1.5) return float4(0.176, 1.0, 0.69, 0.36); // 3D 选中的区块面高亮（网页版 0x2dffb0 / 0.36）
    return float4(0.87, 0.91, 0.96, 0.55);
}
)";

static const char* kUnlitHlsl = R"(
cbuffer CB : register(b0) {
    float4x4 gViewProj;
    float4 gColor;
    float4 gParams;
};
struct VSIn { float3 pos : POSITION; };
struct VSOut { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; };
VSOut VSUnlit(VSIn i) {
    VSOut o;
    o.wp = i.pos;
    o.pos = mul(float4(i.pos, 1), gViewProj);
    return o;
}
float4 PSUnlit(VSOut i) : SV_Target {
    float d = length(i.wp.xz - gParams.xz) / max(gParams.y, 0.001);
    float a = saturate(1.0 - d) * gColor.a;
    return float4(gColor.rgb, a);
}
)";

static const char* kPickHlsl = R"(
cbuffer CB : register(b0) {
    float4x4 pWorld;
    float4x4 pViewProj;
    float4 pParams;
};
struct VSIn { float3 pos : POSITION; float3 nrm : NORMAL; float2 uv : TEXCOORD0; };
struct VSOut { float4 pos : SV_POSITION; float3 uvs : TEXCOORD0; };
VSOut VSPick(VSIn i) {
    VSOut o;
    float4 p = mul(float4(i.pos, 1), pWorld);
    o.pos = mul(p, pViewProj);
    o.uvs = float3(i.uv, pParams.x);
    return o;
}
float4 PSPick(VSOut i) : SV_Target {
    return float4(i.uvs, 1);
}
)";

// ---------------- 常量缓冲结构 ----------------
struct CbMesh { XMFLOAT4X4 world, vp; XMFLOAT4 cam, lkey, lfill, params, misc; };
struct CbGrid { XMFLOAT4X4 vp; XMFLOAT4 color, params; };
struct CbPick { XMFLOAT4X4 world, vp; XMFLOAT4 params; };

static bool CompileStage(const char* src, const char* entry, const char* target, ID3DBlob** out) {
    ID3DBlob* err = nullptr;
    HRESULT hr = D3DCompile(src, strlen(src), nullptr, nullptr, nullptr, entry, target, D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, out, &err);
    if (FAILED(hr)) {
        if (err) {
            WtLog(L"shader %hs/%hs error: %hs", entry, target, (const char*)err->GetBufferPointer());
            err->Release();
        }
        return false;
    }
    if (err) err->Release();
    return true;
}
static ID3D11VertexShader* MakeVS(ID3D11Device* dev, const char* src, const char* entry, ID3DBlob** blobOut = nullptr) {
    ID3DBlob* blob = nullptr;
    if (!CompileStage(src, entry, "vs_5_0", &blob)) return nullptr;
    ID3D11VertexShader* vs = nullptr;
    dev->CreateVertexShader(blob->GetBufferPointer(), blob->GetBufferSize(), nullptr, &vs);
    if (blobOut) *blobOut = blob; else blob->Release();
    return vs;
}
static ID3D11PixelShader* MakePS(ID3D11Device* dev, const char* src, const char* entry) {
    ID3DBlob* blob = nullptr;
    if (!CompileStage(src, entry, "ps_5_0", &blob)) return nullptr;
    ID3D11PixelShader* ps = nullptr;
    dev->CreatePixelShader(blob->GetBufferPointer(), blob->GetBufferSize(), nullptr, &ps);
    blob->Release();
    return ps;
}

static void SetErrorGlobal(const std::wstring& e) { g_lastError = e; }

// ---------------- 尺寸相关目标 ----------------
static void ReleaseSizeTargets(WtCtx* c) {
    auto rel = [](auto*& p) { if (p) { p->Release(); p = nullptr; } };
    rel(c->rtvMsaa); rel(c->texMsaa); rel(c->rtvResolve); rel(c->texResolve);
    rel(c->dsv); rel(c->texDepth);
    rel(c->rtvPick); rel(c->texPick); rel(c->dsvPick); rel(c->texPickDepth); rel(c->texPickStaging);
}
static UINT GetMsaaCount(WtCtx* c) {
    UINT q = 0;
    if (SUCCEEDED(c->dev->CheckMultisampleQualityLevels(DXGI_FORMAT_B8G8R8A8_UNORM, 4, &q)) && q > 0) return 4;
    return 1;
}
static bool CreateSizeTargets(WtCtx* c, int w, int h) {
    if (w < 1) w = 1; if (h < 1) h = 1;
    ReleaseSizeTargets(c);
    c->W = w; c->H = h;
    UINT samples = GetMsaaCount(c);
    // MSAA color
    D3D11_TEXTURE2D_DESC td{}; td.Width = w; td.Height = h; td.MipLevels = 1; td.ArraySize = 1;
    td.Format = DXGI_FORMAT_B8G8R8A8_UNORM; td.SampleDesc.Count = samples; td.Usage = D3D11_USAGE_DEFAULT;
    td.BindFlags = D3D11_BIND_RENDER_TARGET;
    if (FAILED(c->dev->CreateTexture2D(&td, nullptr, &c->texMsaa))) return false;
    if (FAILED(c->dev->CreateRenderTargetView(c->texMsaa, nullptr, &c->rtvMsaa))) return false;
    // depth
    D3D11_TEXTURE2D_DESC dd{}; dd.Width = w; dd.Height = h; dd.MipLevels = 1; dd.ArraySize = 1;
    dd.Format = DXGI_FORMAT_D24_UNORM_S8_UINT; dd.SampleDesc.Count = samples; dd.Usage = D3D11_USAGE_DEFAULT;
    dd.BindFlags = D3D11_BIND_DEPTH_STENCIL;
    if (FAILED(c->dev->CreateTexture2D(&dd, nullptr, &c->texDepth))) return false;
    if (FAILED(c->dev->CreateDepthStencilView(c->texDepth, nullptr, &c->dsv))) return false;
    // resolve / offline target
    D3D11_TEXTURE2D_DESC rd{}; rd.Width = w; rd.Height = h; rd.MipLevels = 1; rd.ArraySize = 1;
    rd.Format = DXGI_FORMAT_B8G8R8A8_UNORM; rd.SampleDesc.Count = 1; rd.Usage = D3D11_USAGE_DEFAULT;
    rd.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
    if (FAILED(c->dev->CreateTexture2D(&rd, nullptr, &c->texResolve))) return false;
    if (FAILED(c->dev->CreateRenderTargetView(c->texResolve, nullptr, &c->rtvResolve))) return false;
    // pick
    D3D11_TEXTURE2D_DESC pd{}; pd.Width = w; pd.Height = h; pd.MipLevels = 1; pd.ArraySize = 1;
    pd.Format = DXGI_FORMAT_R32G32B32A32_FLOAT; pd.SampleDesc.Count = 1; pd.Usage = D3D11_USAGE_DEFAULT;
    pd.BindFlags = D3D11_BIND_RENDER_TARGET;
    if (FAILED(c->dev->CreateTexture2D(&pd, nullptr, &c->texPick))) return false;
    if (FAILED(c->dev->CreateRenderTargetView(c->texPick, nullptr, &c->rtvPick))) return false;
    D3D11_TEXTURE2D_DESC pdd = dd; pdd.Format = DXGI_FORMAT_D24_UNORM_S8_UINT; pdd.SampleDesc.Count = 1;
    if (FAILED(c->dev->CreateTexture2D(&pdd, nullptr, &c->texPickDepth))) return false;
    if (FAILED(c->dev->CreateDepthStencilView(c->texPickDepth, nullptr, &c->dsvPick))) return false;
    pd.Usage = D3D11_USAGE_STAGING; pd.BindFlags = 0; pd.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    if (FAILED(c->dev->CreateTexture2D(&pd, nullptr, &c->texPickStaging))) return false;
    return true;
}

static bool CreateDeviceAndPipeline(WtCtx* c, HWND hwnd) {
    D3D_FEATURE_LEVEL fls[2] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
    D3D_FEATURE_LEVEL got{};
    HRESULT hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                                   fls, 2, D3D11_SDK_VERSION, &c->dev, &got, &c->dc);
    if (FAILED(hr)) {
        hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                               fls, 2, D3D11_SDK_VERSION, &c->dev, &got, &c->dc);
        if (FAILED(hr)) { WtSetError(c, L"D3D11 设备创建失败 hr=0x%08X", (unsigned)hr); return false; }
        WtLog(L"D3D11: using WARP fallback");
    }
    IDXGIDevice* dxgiDev = nullptr; IDXGIAdapter* adapter = nullptr; IDXGIFactory* fac = nullptr;
    if (SUCCEEDED(c->dev->QueryInterface(IID_PPV_ARGS(&dxgiDev)))) {
        if (SUCCEEDED(dxgiDev->GetAdapter(&adapter))) {
            DXGI_ADAPTER_DESC ad{}; adapter->GetDesc(&ad);
            WtLog(L"D3D11 adapter: %s (VRAM %.0f MB)", ad.Description, ad.DedicatedVideoMemory / 1048576.0);
            adapter->Release();
        }
        dxgiDev->Release();
    }
    if (!c->offline && hwnd) {
        if (FAILED(c->dev->QueryInterface(IID_PPV_ARGS(&fac))) || !fac) {
            // 通过 CreateDXGIFactory 获取
            if (FAILED(CreateDXGIFactory(IID_PPV_ARGS(&fac)))) { WtSetError(c, L"DXGI 工厂创建失败"); return false; }
        }
        RECT rc{}; GetClientRect(hwnd, &rc);
        int w = std::max(1, (int)(rc.right - rc.left)), h = std::max(1, (int)(rc.bottom - rc.top));
        DXGI_SWAP_CHAIN_DESC sd{};
        sd.BufferDesc.Width = w; sd.BufferDesc.Height = h; sd.BufferDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        sd.SampleDesc.Count = 1; sd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT; sd.BufferCount = 2;
        sd.OutputWindow = hwnd; sd.Windowed = TRUE; sd.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;
        hr = fac->CreateSwapChain(c->dev, &sd, &c->sc);
        fac->Release();
        if (FAILED(hr) || !c->sc) { WtSetError(c, L"交换链创建失败 hr=0x%08X", (unsigned)hr); return false; }
    }
    // 着色器
    ID3DBlob* meshBlob = nullptr;
    c->vsBg = MakeVS(c->dev, kBgHlsl, "VSBg");
    c->psBg = MakePS(c->dev, kBgHlsl, "PSBg");
    ID3DBlob* blob2d = nullptr;
    c->vs2d = MakeVS(c->dev, k2dHlsl, "VS2D", &blob2d);
    c->ps2d = MakePS(c->dev, k2dHlsl, "PS2D");
    if (c->vs2d && blob2d) {
        D3D11_INPUT_ELEMENT_DESC ied2[2] = {
            { "POSITION", 0, DXGI_FORMAT_R32G32_FLOAT, 0, 0, D3D11_INPUT_PER_VERTEX_DATA, 0 },
            { "COLOR", 0, DXGI_FORMAT_R32G32B32A32_FLOAT, 0, 8, D3D11_INPUT_PER_VERTEX_DATA, 0 },
        };
        c->dev->CreateInputLayout(ied2, 2, blob2d->GetBufferPointer(), blob2d->GetBufferSize(), &c->il2d);
    }
    if (blob2d) blob2d->Release();
    c->vsMesh = MakeVS(c->dev, kMeshHlsl, "VSMesh", &meshBlob);
    c->psMesh = MakePS(c->dev, kMeshHlsl, "PSMesh");
    c->psUnlit = nullptr;
    c->vsUnlit = MakeVS(c->dev, kUnlitHlsl, "VSUnlit");
    c->psUnlit = MakePS(c->dev, kUnlitHlsl, "PSUnlit");
    c->vsPick = MakeVS(c->dev, kPickHlsl, "VSPick");
    c->psPick = MakePS(c->dev, kPickHlsl, "PSPick");
    // 线框叠加着色器复用 Mesh 的源码：VSWire（带深度偏移）/ PSWire
    ID3D11PixelShader* psWire = MakePS(c->dev, kMeshHlsl, "PSWire");
    c->vsWire = MakeVS(c->dev, kMeshHlsl, "VSWire");
    if (!c->vsBg || !c->psBg || !c->vsMesh || !c->psMesh || !psWire || !c->vsWire || !c->vsUnlit || !c->psUnlit || !c->vsPick || !c->psPick) {
        WtSetError(c, L"着色器编译失败");
        if (meshBlob) meshBlob->Release();
        if (psWire) psWire->Release();
        if (c->vsWire) { c->vsWire->Release(); c->vsWire = nullptr; }
        return false;
    }
    // 线框叠加用的着色器（单 UI 线程，静态保存）
    g_psWire = psWire;
    g_vsWire = c->vsWire;
    // 输入布局
    D3D11_INPUT_ELEMENT_DESC ied[3] = {
        { "POSITION", 0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 0, D3D11_INPUT_PER_VERTEX_DATA, 0 },
        { "NORMAL", 0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 12, D3D11_INPUT_PER_VERTEX_DATA, 0 },
        { "TEXCOORD", 0, DXGI_FORMAT_R32G32_FLOAT, 0, 24, D3D11_INPUT_PER_VERTEX_DATA, 0 },
    };
    hr = c->dev->CreateInputLayout(ied, 3, meshBlob->GetBufferPointer(), meshBlob->GetBufferSize(), &c->ilMesh);
    meshBlob->Release();
    if (FAILED(hr)) { WtSetError(c, L"输入布局创建失败"); return false; }
    // 状态
    D3D11_RASTERIZER_DESC rd{}; rd.FillMode = D3D11_FILL_SOLID; rd.CullMode = D3D11_CULL_NONE; rd.DepthClipEnable = TRUE; rd.MultisampleEnable = TRUE;
    c->dev->CreateRasterizerState(&rd, &c->rsSolid);
    rd.FillMode = D3D11_FILL_WIREFRAME; rd.MultisampleEnable = FALSE;
    c->dev->CreateRasterizerState(&rd, &c->rsWire);
    D3D11_DEPTH_STENCIL_DESC dsd{}; dsd.DepthEnable = TRUE; dsd.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ALL; dsd.DepthFunc = D3D11_COMPARISON_LESS;
    c->dev->CreateDepthStencilState(&dsd, &c->dsOn);
    dsd.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ZERO; /* 深度测试开、不写深度：共用区显示时透明车体不遮挡内部共用面 */
    c->dev->CreateDepthStencilState(&dsd, &c->dsNoWrite);
    dsd.DepthEnable = FALSE; dsd.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ZERO;
    c->dev->CreateDepthStencilState(&dsd, &c->dsOff);
    D3D11_BLEND_DESC bd{}; bd.RenderTarget[0].RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL;
    c->dev->CreateBlendState(&bd, &c->bsOpaque);
    bd.RenderTarget[0].BlendEnable = TRUE;
    bd.RenderTarget[0].SrcBlend = D3D11_BLEND_SRC_ALPHA; bd.RenderTarget[0].DestBlend = D3D11_BLEND_INV_SRC_ALPHA;
    bd.RenderTarget[0].BlendOp = D3D11_BLEND_OP_ADD;
    bd.RenderTarget[0].SrcBlendAlpha = D3D11_BLEND_ONE; bd.RenderTarget[0].DestBlendAlpha = D3D11_BLEND_INV_SRC_ALPHA;
    bd.RenderTarget[0].BlendOpAlpha = D3D11_BLEND_OP_ADD;
    c->dev->CreateBlendState(&bd, &c->bsAlpha);
    D3D11_SAMPLER_DESC sm{}; sm.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR;
    sm.AddressU = D3D11_TEXTURE_ADDRESS_WRAP; sm.AddressV = D3D11_TEXTURE_ADDRESS_WRAP; sm.AddressW = D3D11_TEXTURE_ADDRESS_WRAP;
    sm.MaxLOD = D3D11_FLOAT32_MAX;
    c->dev->CreateSamplerState(&sm, &c->samp);
    // 常量缓冲
    auto mkcb = [&](UINT sz) -> ID3D11Buffer* {
        D3D11_BUFFER_DESC b{}; b.ByteWidth = sz; b.Usage = D3D11_USAGE_DYNAMIC; b.BindFlags = D3D11_BIND_CONSTANT_BUFFER; b.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
        ID3D11Buffer* buf = nullptr; c->dev->CreateBuffer(&b, nullptr, &buf); return buf;
    };
    c->cbMesh = mkcb(sizeof(CbMesh));
    c->cbGrid = mkcb(sizeof(CbGrid));
    c->cbPick = mkcb(sizeof(CbPick));
    c->cbBg = mkcb(32);
    c->cb2d = mkcb(16);
    if (c->cb2d) {
        c->vb2dCap = 4096;
        D3D11_BUFFER_DESC vbd{};
        vbd.ByteWidth = (UINT)(sizeof(V2D) * c->vb2dCap);
        vbd.Usage = D3D11_USAGE_DYNAMIC;
        vbd.BindFlags = D3D11_BIND_VERTEX_BUFFER;
        vbd.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
        c->dev->CreateBuffer(&vbd, nullptr, &c->vb2d);
    }
    return true;
}

// ---------------- 贴图 GPU ----------------
void EnsureSlotGpu(WtCtx* c, WtSlot& s) {
    if (s.tex && s.srv) return;
    D3D11_TEXTURE2D_DESC td{}; td.Width = s.W; td.Height = s.H; td.MipLevels = 1; td.ArraySize = 1;
    td.Format = DXGI_FORMAT_B8G8R8A8_UNORM; td.SampleDesc.Count = 1; td.Usage = D3D11_USAGE_DEFAULT;
    td.BindFlags = D3D11_BIND_SHADER_RESOURCE;
    if (FAILED(c->dev->CreateTexture2D(&td, nullptr, &s.tex))) { WtSetError(c, L"创建槽位纹理失败"); return; }
    c->dev->CreateShaderResourceView(s.tex, nullptr, &s.srv);
    c->dc->UpdateSubresource(s.tex, 0, nullptr, s.comp.data(), s.W * 4, 0);
}
void UploadSlotRect(WtCtx* c, WtSlot& s, int x0, int y0, int x1, int y1) {
    if (!s.tex) return;
    D3D11_BOX box{}; box.left = x0; box.top = y0; box.right = x1; box.bottom = y1; box.front = 0; box.back = 1;
    const uint8_t* src = s.comp.data() + ((size_t)y0 * s.W + x0) * 4;
    c->dc->UpdateSubresource(s.tex, 0, &box, src, s.W * 4, 0);
}
void ComposeSlotRect(WtSlot& s, int x0, int y0, int x1, int y1) {
    x0 = std::max(0, x0); y0 = std::max(0, y0); x1 = std::min(s.W, x1); y1 = std::min(s.H, y1);
    if (x1 <= x0 || y1 <= y0) return;
    int W = s.W, nL = (int)s.layers.size();
    for (int y = y0; y < y1; ++y) {
        for (int x = x0; x < x1; ++x) {
            size_t o = ((size_t)y * W + x) * 4;
            bool showBase = nL == 0 || s.layers[0].visible;
            float b = showBase ? s.base[o] / 255.f : 0.f, g = showBase ? s.base[o + 1] / 255.f : 0.f, r = showBase ? s.base[o + 2] / 255.f : 0.f, a = showBase ? s.base[o + 3] / 255.f : 0.f;
            for (int li = 1; li < nL; ++li) {
                const WtLayer& L = s.layers[li];
                if (s.solo >= 1 && li != s.solo) continue;
                if (!L.visible || L.px.empty() || L.opacity <= 0.0001f) continue;
                const uint8_t* p = &L.px[o];
                float la = (p[3] / 255.f) * L.opacity;
                if (!L.mask.empty() && L.maskOn && L.mask.size() * 4 == L.px.size()) {
                    float mm = L.mask[o >> 2] / 255.f;
                    la *= mm;
                }
                if (la <= 0.0001f) continue;
                float lb = p[0] / 255.f, lg = p[1] / 255.f, lr = p[2] / 255.f;
                if (L.blend != 0) {
                    // 混合模式：先把源色与底色按模式混合，再做正常叠加
                    auto bf = [&](float cb, float cs) -> float {
                        switch (L.blend) {
                        case 1: return cb * cs;
                        case 2: return 1.f - (1.f - cb) * (1.f - cs);
                        case 3: return cb < 0.5f ? 2.f * cb * cs : 1.f - 2.f * (1.f - cb) * (1.f - cs);
                        case 4: return (1.f - 2.f * cs) * cb * cb + 2.f * cs * cb;
                        case 5: return cs < 0.5f ? 2.f * cb * cs : 1.f - 2.f * (1.f - cb) * (1.f - cs);
                        case 6: return std::max(cb, cs);
                        case 7: return std::min(cb, cs);
                        case 8: return fabsf(cb - cs);
                        case 9: return cs >= 0.999f ? 1.f : std::min(1.f, cb / (1.f - cs));
                        case 10: return cs <= 0.001f ? 0.f : 1.f - std::min(1.f, (1.f - cb) / cs);
                        case 11: return std::min(1.f, cb + cs); // 相加（lighter，对应网页版「相加」）
                        default: return cs;
                        }
                    };
                    lr = std::min(1.f, std::max(0.f, bf(r, lr)));
                    lg = std::min(1.f, std::max(0.f, bf(g, lg)));
                    lb = std::min(1.f, std::max(0.f, bf(b, lb)));
                }
                float nA = la + a * (1.f - la);
                if (nA <= 0.0001f) { a = 0; r = g = b = 0; continue; }
                r = (lr * la + r * a * (1.f - la)) / nA;
                g = (lg * la + g * a * (1.f - la)) / nA;
                b = (lb * la + b * a * (1.f - la)) / nA;
                a = nA;
            }
            s.comp[o] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, b)) * 255.f);
            s.comp[o + 1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, g)) * 255.f);
            s.comp[o + 2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, r)) * 255.f);
            s.comp[o + 3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, a)) * 255.f);
        }
    }
}
void ComposeSlotAll(WtSlot& s) { ComposeSlotRect(s, 0, 0, s.W, s.H); }
static void MarkSlotDirty(WtSlot& s, int x0, int y0, int x1, int y1) {
    x0 = std::max(0, x0); y0 = std::max(0, y0); x1 = std::min(s.W, x1); y1 = std::min(s.H, y1);
    if (x1 <= x0 || y1 <= y0) return;
    if (!s.hasDirty) { s.dirtyX0 = x0; s.dirtyY0 = y0; s.dirtyX1 = x1; s.dirtyY1 = y1; s.hasDirty = true; }
    else {
        s.dirtyX0 = std::min(s.dirtyX0, x0); s.dirtyY0 = std::min(s.dirtyY0, y0);
        s.dirtyX1 = std::max(s.dirtyX1, x1); s.dirtyY1 = std::max(s.dirtyY1, y1);
    }
}
void FlushSlotDirty(WtCtx* c, WtSlot& s) {
    if (!s.hasDirty) return;
    if (!s.tex) EnsureSlotGpu(c, s);
    ComposeSlotRect(s, s.dirtyX0, s.dirtyY0, s.dirtyX1, s.dirtyY1);
    UploadSlotRect(c, s, s.dirtyX0, s.dirtyY0, s.dirtyX1, s.dirtyY1);
    s.hasDirty = false;
}

// ---------------- 绘制 ----------------
static WtSlot* ActiveSlot(WtCtx* c, int* outIdx = nullptr) {
    if (!c->hasModel || c->model.slots.empty()) return nullptr;
    int idx = std::max(0, std::min((int)c->model.slots.size() - 1, c->activeSlotIndex));
    if (outIdx) *outIdx = idx;
    return &c->model.slots[idx];
}
static void EnsureLayerPx(WtSlot& s, int li) {
    if (li < 1) return;
    if ((int)s.layers.size() <= li) s.layers.resize(li + 1);
    if (s.layers[li].px.size() != (size_t)s.W * s.H * 4) s.layers[li].px.assign((size_t)s.W * s.H * 4, 0);
}

// ---------------- 共用区检测（口径同网页版 perf141 ensureShared） ----------------
// 1) 只跟「同一网格 + 同一材质」（同一 prim）的面互相比；
// 2) 判据是「面的 UV 质心是否落在同组另一面的 UV 三角形内」，压中就双向标记（两边都算共用面）；
// 3) UV 退化三角形（UV 面积 < 1e-9）不参与判定；
// 4) texel 掩码：cov = 被任意面覆盖；shrCover = 被共用面覆盖；独占 exclMask = cov && !shrCover；
// 5) 面积安全率按每个面的 3D 面积 × 面内独占 texel 占比加权。
static inline float WrapUV01(float v) {
    const float eps = 1e-3f;
    if (v > 1.0f + eps || v < -eps) v -= floorf(v);
    return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v);
}
struct WtFaceInfo { int k = 0, prim = 0, slot = 0; float u[3] = { 0, 0, 0 }, v[3] = { 0, 0, 0 }; float area3d = 0; bool deg = false, cross = false; };
static inline bool UvInTri(float pu, float pv, const float* u, const float* v) {
    float d1 = (pu - u[1]) * (v[0] - v[1]) - (u[0] - u[1]) * (pv - v[1]);
    float d2 = (pu - u[2]) * (v[1] - v[2]) - (u[1] - u[2]) * (pv - v[2]);
    float d3 = (pu - u[0]) * (v[2] - v[0]) - (u[2] - u[0]) * (pv - v[0]);
    bool neg = (d1 < 0) || (d2 < 0) || (d3 < 0);
    bool pos = (d1 > 0) || (d2 > 0) || (d3 > 0);
    return !(neg && pos);
}
template<class F> static void RasterFaceTexels(const WtFaceInfo& f, int W, int H, F cb) {
    if (W < 1 || H < 1) return;
    /* 与网页版 perf141 eachFaceTexel 同口径：0..1 外平铺按 tile 平移（最多 ±8）；
       画布坐标 y=1-v；只认三角形严格内部像素中心（w>1e-7），共享边不会被相邻面重复认领。 */
    float u0 = std::min(f.u[0], std::min(f.u[1], f.u[2])), u1 = std::max(f.u[0], std::max(f.u[1], f.u[2]));
    float v0 = std::min(f.v[0], std::min(f.v[1], f.v[2])), v1 = std::max(f.v[0], std::max(f.v[1], f.v[2]));
    int ou0 = std::max(-8, (int)floorf(u0)), ou1 = std::min(8, (int)ceilf(u1));
    int ov0 = std::max(-8, (int)floorf(v0)), ov1 = std::min(8, (int)ceilf(v1));
    for (int ov = ov0; ov <= ov1; ++ov) {
        for (int ou = ou0; ou <= ou1; ++ou) {
            /* 纹理行与桌面绘制坐标一致用 y=v*H（与网页版 y=1-v 整体上下翻转，覆盖/重叠计数完全等价） */
            float ax = (f.u[0] - ou) * W, ay = (f.v[0] - ov) * H;
            float bx = (f.u[1] - ou) * W, by = (f.v[1] - ov) * H;
            float cx = (f.u[2] - ou) * W, cy = (f.v[2] - ov) * H;
            int bx0 = std::max(0, (int)floorf(std::min(ax, std::min(bx, cx))));
            int bx1 = std::min(W - 1, (int)ceilf(std::max(ax, std::max(bx, cx))));
            int by0 = std::max(0, (int)floorf(std::min(ay, std::min(by, cy))));
            int by1 = std::min(H - 1, (int)ceilf(std::max(ay, std::max(by, cy))));
            if (bx1 < bx0 || by1 < by0) continue;
            float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            if (fabsf(area) < 1e-12f) continue;
            float inv = 1.0f / area;
            float dB = (cy - ay) * inv, dC = -(by - ay) * inv, dA = -(dB + dC);
            for (int py = by0; py <= by1; ++py) {
                float y = py + 0.5f;
                float cB = (-ax * (cy - ay) - (y - ay) * (cx - ax)) * inv;
                float cC = ((bx - ax) * (y - ay) + (by - ay) * ax) * inv;
                float cA = 1.0f - cB - cC;
                for (int px = bx0; px <= bx1; ++px) {
                    float x = px + 0.5f;
                    float wA = dA * x + cA, wB = dB * x + cB, wC = dC * x + cC;
                    if (wA > 1e-7f && wB > 1e-7f && wC > 1e-7f) cb(py * W + px);
                }
            }
        }
    }
}
static void BuildSharedInfo(WtModel& m) {
    if (m.sharedBuilt) return;
    m.sharedBuilt = true;
    size_t nt = m.indices.size() / 3;
    m.triShared.assign(nt, 0);
    m.triDegenerate.assign(nt, 0);
    m.totalFaceCount = 0; m.sharedFaceCount = 0;
    m.texelSafeRatio = 1.0; m.areaSafeRatio = 1.0;
    size_t nv = m.verts.size();
    std::vector<WtFaceInfo> faces;
    faces.reserve(m.prims.size() * 64);
    for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi];
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            int k = (pr.idxStart + i) / 3;
            if (k < 0 || (size_t)k >= nt) continue;
            uint32_t ia = m.indices[(size_t)pr.idxStart + i], ib = m.indices[(size_t)pr.idxStart + i + 1], id = m.indices[(size_t)pr.idxStart + i + 2];
            if (ia >= nv || ib >= nv || id >= nv) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[id];
            WtFaceInfo f{}; f.k = k; f.prim = pi; f.slot = pr.slot;
            f.u[0] = A.u; f.v[0] = A.v; f.u[1] = B.u; f.v[1] = B.v; f.u[2] = D.u; f.v[2] = D.v;
            float uvA = fabsf((f.u[1] - f.u[0]) * (f.v[2] - f.v[0]) - (f.v[1] - f.v[0]) * (f.u[2] - f.u[0])) * 0.5f;
            f.deg = uvA < 1e-9f;
            float e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
            float e2x = D.px - A.px, e2y = D.py - A.py, e2z = D.pz - A.pz;
            float nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
            f.area3d = 0.5f * sqrtf(nx * nx + ny * ny + nz * nz);
            float minU = std::min(f.u[0], std::min(f.u[1], f.u[2])), maxU = std::max(f.u[0], std::max(f.u[1], f.u[2]));
            float minV = std::min(f.v[0], std::min(f.v[1], f.v[2])), maxV = std::max(f.v[0], std::max(f.v[1], f.v[2]));
            f.cross = (minU < 1e-6f || maxU > 1.0f - 1e-6f || minV < 1e-6f || maxV > 1.0f - 1e-6f);
            faces.push_back(f);
            ++m.totalFaceCount; /* 与网页版 sharedStats().total=faceList.length 一致：退化面也计入总面数（不标共用） */
            if (f.deg) m.triDegenerate[k] = 1;
        }
    }
    const int UC = 64;
    std::unordered_map<long long, std::vector<int>> buckets;
    for (int i = 0; i < (int)faces.size(); ++i) {
        const WtFaceInfo& f = faces[i];
        if (f.deg) continue;
        float minU = std::min(f.u[0], std::min(f.u[1], f.u[2])), maxU = std::max(f.u[0], std::max(f.u[1], f.u[2]));
        float minV = std::min(f.v[0], std::min(f.v[1], f.v[2])), maxV = std::max(f.v[0], std::max(f.v[1], f.v[2]));
        auto addBox = [&](float u0, float v0, float u1, float v1) {
            int gx0 = std::max(0, std::min(UC - 1, (int)floorf(u0 * UC))), gx1 = std::max(0, std::min(UC - 1, (int)floorf(u1 * UC)));
            int gy0 = std::max(0, std::min(UC - 1, (int)floorf(v0 * UC))), gy1 = std::max(0, std::min(UC - 1, (int)floorf(v1 * UC)));
            for (int gx = gx0; gx <= gx1; ++gx) for (int gy = gy0; gy <= gy1; ++gy) {
                auto& vv = buckets[((long long)f.prim << 24) | (long long)(gy * UC + gx)];
                if (vv.empty() || vv.back() != i) vv.push_back(i);
            }
        };
        addBox(minU, minV, maxU, maxV);
        float wu[3] = { WrapUV01(f.u[0]), WrapUV01(f.u[1]), WrapUV01(f.u[2]) };
        float wv[3] = { WrapUV01(f.v[0]), WrapUV01(f.v[1]), WrapUV01(f.v[2]) };
        float wminU = std::min(wu[0], std::min(wu[1], wu[2])), wmaxU = std::max(wu[0], std::max(wu[1], wu[2]));
        float wminV = std::min(wv[0], std::min(wv[1], wv[2])), wmaxV = std::max(wv[0], std::max(wv[1], wv[2]));
        if (f.cross && wmaxU - wminU < 0.5f && wmaxV - wminV < 0.5f) addBox(wminU, wminV, wmaxU, wmaxV);
    }
    std::vector<uint8_t> shr(faces.size(), 0);
    for (int i = 0; i < (int)faces.size(); ++i) {
        const WtFaceInfo& f = faces[i];
        if (f.deg) continue;
        float u = WrapUV01((f.u[0] + f.u[1] + f.u[2]) / 3.0f);
        float v = WrapUV01((f.v[0] + f.v[1] + f.v[2]) / 3.0f);
        int gx = std::max(0, std::min(UC - 1, (int)floorf(u * UC))), gy = std::max(0, std::min(UC - 1, (int)floorf(v * UC)));
        auto it = buckets.find(((long long)f.prim << 24) | (long long)(gy * UC + gx));
        if (it == buckets.end()) continue;
        int h = 0;
        for (int j : it->second) {
            if (j == i) continue;
            const WtFaceInfo& g = faces[j];
            if (g.prim != f.prim || g.deg) continue;
            bool inside = false;
            if (!g.cross) inside = UvInTri(u, v, g.u, g.v);
            else {
                for (int ku = -1; ku <= 1 && !inside; ++ku) for (int kv = -1; kv <= 1 && !inside; ++kv)
                    if (UvInTri(u + ku, v + kv, g.u, g.v)) inside = true;
            }
            if (inside) { shr[j] = 1; if (++h >= 64) break; }
        }
        if (h >= 1) shr[i] = 1;
    }
    int sharedTotal = 0;
    for (int i = 0; i < (int)faces.size(); ++i) if (shr[i] && !faces[i].deg) { m.triShared[faces[i].k] = 1; ++sharedTotal; }
    m.sharedFaceCount = sharedTotal;
    long long sumCov = 0, sumExcl = 0; double sumAreaT = 0, sumAreaS = 0;
    /* 与旧版 ensureShared 同口径：所有贴图分组都在同一 SZ=2048 的工作画布上栅格化并统计，
       否则小贴图（256/1024）会因像素数少被低权重，逐 texel 独占率与旧版明显不一致。 */
    const int SZ = 2048;
    for (int si = 0; si < (int)m.slots.size(); ++si) {
        WtSlot& s = m.slots[si];
        int W = s.W, H = s.H;
        s.sharedMaskBuilt = true;
        s.stFaces = 0; s.stSharedFaces = 0; s.stCovered = 0; s.stExclusive = 0; s.stAreaTotal = 0; s.stAreaSafe = 0;
        if (W < 1 || H < 1) { s.covMask.clear(); s.exclMask.clear(); s.sharedMask.clear(); continue; }
        size_t nsz = (size_t)SZ * SZ;
        std::vector<uint8_t> cov(nsz, 0), shrCover(nsz, 0), excl(nsz, 0);
        for (int i = 0; i < (int)faces.size(); ++i) {
            const WtFaceInfo& f = faces[i];
            if (f.slot != si) continue;
            ++s.stFaces;
            if (f.deg) continue;
            bool isShr = shr[i] != 0;
            if (isShr) ++s.stSharedFaces;
            RasterFaceTexels(f, SZ, SZ, [&](int idx) { cov[idx] = 1; if (isShr) shrCover[idx] = 1; });
        }
        for (size_t i = 0; i < nsz; ++i) {
            if (cov[i] && !shrCover[i]) excl[i] = 1;
            if (cov[i]) ++s.stCovered;
            if (excl[i]) ++s.stExclusive;
        }
        for (int i = 0; i < (int)faces.size(); ++i) {
            const WtFaceInfo& f = faces[i];
            if (f.slot != si) continue;
            s.stAreaTotal += f.area3d;
            if (f.deg) continue;
            int c = 0, e = 0;
            RasterFaceTexels(f, SZ, SZ, [&](int idx) { ++c; if (!shrCover[idx]) ++e; });
            if (c > 0 && f.area3d > 0) s.stAreaSafe += (double)f.area3d * ((double)e / (double)c);
        }
        /* 统计用 2048 工作画布；落笔掩码按比例采样回本槽位实际贴图尺寸。 */
        size_t np = (size_t)W * H;
        s.covMask.assign(np, 0); s.exclMask.assign(np, 0); s.sharedMask.assign(np, 1);
        for (int y = 0; y < H; ++y) {
            int sy = std::min(SZ - 1, (int)((long long)y * SZ / H));
            for (int x = 0; x < W; ++x) {
                int sx = std::min(SZ - 1, (int)((long long)x * SZ / W));
                size_t j = (size_t)sy * SZ + sx;
                size_t k = (size_t)y * W + x;
                s.covMask[k] = cov[j];
                s.exclMask[k] = excl[j];
                s.sharedMask[k] = excl[j] ? 0 : 1;
            }
        }
        sumCov += s.stCovered; sumExcl += s.stExclusive; sumAreaT += s.stAreaTotal; sumAreaS += s.stAreaSafe;
    }
    m.texelSafeRatio = sumCov > 0 ? (double)sumExcl / (double)sumCov : 1.0;
    m.areaSafeRatio = sumAreaT > 0 ? sumAreaS / sumAreaT : 1.0;
}
static void EnsureSharedMask(WtModel& m, int slotIdx) { (void)slotIdx; BuildSharedInfo(m); }
static void EnsureSharedModel(WtCtx* c) { if (c && c->hasModel) BuildSharedInfo(c->model); }
void WtBuildSharedInfo(WtModel& m) { BuildSharedInfo(m); }

void StampDisk(WtCtx* c, WtSlot& s, WtLayer& L, float cx, float cy, float radius, float hard, float op, bool eraser) {
    int x0 = std::max(0, (int)floorf(cx - radius)), x1 = std::min(s.W - 1, (int)ceilf(cx + radius));
    int y0 = std::max(0, (int)floorf(cy - radius)), y1 = std::min(s.H - 1, (int)ceilf(cy + radius));
    if (x1 < x0 || y1 < y0) return;
    hard = std::max(0.0f, std::min(0.98f, hard));
    float cr = c->color[0] * 255.f, cg = c->color[1] * 255.f, cb = c->color[2] * 255.f;
    bool hasShared = !c->sharedPaint && s.sharedMask.size() == (size_t)s.W * s.H;
    float ang = c->brushAngle * 3.14159265f / 180.0f;
    float ca = cosf(ang), sa = sinf(ang);
    bool marker = c->brushMarker && !eraser;
    for (int y = y0; y <= y1; ++y) {
        for (int x = x0; x <= x1; ++x) {
            size_t pixi = (size_t)y * s.W + x;
            if (!s.sel.empty() && pixi < s.sel.size() && s.sel[pixi] == 0) continue;
            if (hasShared && s.sharedMask[pixi]) continue;
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
            float rlx = dx * ca + dy * sa, rly = -dx * sa + dy * ca;
            float d;
            if (marker) d = sqrtf(rlx * rlx + (rly * 2.35f) * (rly * 2.35f));
            else if (c->brushShape == 1) d = std::max(fabsf(rlx), fabsf(rly));
            else d = sqrtf(dx * dx + dy * dy);
            if (d > radius) continue;
            float t = d / radius;
            float fall = 1.0f;
            if (t > hard) { float k = (t - hard) / (1.0f - hard); fall = 1.0f - k * k * (3.0f - 2.0f * k); }
            if (c->brushShape == 2) {
                uint32_t hsh = (uint32_t)(x * 73856093) ^ (uint32_t)(y * 19349663) ^ (uint32_t)(c->strokeActive ? 0 : 12345);
                float sp = (float)((hsh >> 8) & 255) / 255.f;
                if (sp < 0.18f) continue;
                fall *= 0.55f + 0.45f * sp;
            } else if (c->brushShape == 3) {
                /* 条纹笔尖：斜向条带（随笔刷角度旋转），边缘柔化 */
                float wave = 0.5f + 0.5f * sinf((rlx + rly) * 0.62f);
                fall *= 0.30f + 0.70f * wave;
            }
            float a = op * fall;
            if (a <= 0.001f) continue;
            uint8_t* p = &L.px[((size_t)y * s.W + x) * 4];
            if (marker && !L.alphaLock && !eraser) {
                /* 马克笔：斜头半透明平涂，同一笔内不叠深 */
                float oldA = p[3] / 255.f;
                float na = std::max(oldA, a);
                if (na <= 0.0001f) continue;
                float wgt = a / std::max(na, 0.0001f);
                if (oldA > a) wgt = 0.0f;
                p[0] = (uint8_t)std::lround(std::min(1.f, (cb / 255.f) * wgt + (p[0] / 255.f) * (1.f - wgt)) * 255.f);
                p[1] = (uint8_t)std::lround(std::min(1.f, (cg / 255.f) * wgt + (p[1] / 255.f) * (1.f - wgt)) * 255.f);
                p[2] = (uint8_t)std::lround(std::min(1.f, (cr / 255.f) * wgt + (p[2] / 255.f) * (1.f - wgt)) * 255.f);
                p[3] = (uint8_t)std::lround(std::min(1.f, na) * 255.f);
                L.painted = true;
                MarkSlotDirty(s, x, y, x + 1, y + 1);
                if (c->strokeActive) {
                    if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdX1 = x + 1; c->sdY1 = y + 1; c->sdHas = true; }
                    else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
                }
                continue;
            }
            if (L.alphaLock) {
                uint8_t oldA8 = p[3];
                if (oldA8 == 0) continue;
                if (eraser) continue; // 锁透明时橡皮不改变透明度
                /* 锁透明 = 网页画布 source-atop：outRGB = src*a + dst*(1-a)，alpha 保持原值 */
                float nr = (cr / 255.f) * a + (p[2] / 255.f) * (1.0f - a);
                float ng = (cg / 255.f) * a + (p[1] / 255.f) * (1.0f - a);
                float nb = (cb / 255.f) * a + (p[0] / 255.f) * (1.0f - a);
                p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
                p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
                p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
                L.painted = true;
                MarkSlotDirty(s, x, y, x + 1, y + 1);
                if (c->strokeActive) {
                    if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdX1 = x + 1; c->sdY1 = y + 1; c->sdHas = true; }
                    else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
                }
                continue;
            }
            if (eraser) {
                p[3] = (uint8_t)(p[3] * (1.0f - a));
            } else {
                float oldA = p[3] / 255.f;
                float newA = a + oldA * (1.0f - a);
                if (newA <= 0.0001f) continue;
                float nr = ((cr / 255.f) * a + (p[2] / 255.f) * oldA * (1.0f - a)) / newA;
                float ng = ((cg / 255.f) * a + (p[1] / 255.f) * oldA * (1.0f - a)) / newA;
                float nb = ((cb / 255.f) * a + (p[0] / 255.f) * oldA * (1.0f - a)) / newA;
                p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
                p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
                p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
                p[3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, newA)) * 255.f);
            }
            L.painted = true;
            MarkSlotDirty(s, x, y, x + 1, y + 1);
            if (c->strokeActive) {
                if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdX1 = x + 1; c->sdY1 = y + 1; c->sdHas = true; }
                else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
            }
        }
    }
}

static inline float AirRand(uint32_t seed, int i) {
    uint32_t h = seed * 2654435761u ^ (uint32_t)(i * 2246822519u) ^ 0x9e3779b9u;
    h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
    return (float)(h & 0xffffffu) / 16777216.0f;
}
/* 喷枪印章：对齐网页版 perf141 three3d.js drawDotAt('air')：
   一层很淡的软雾（中心 0.30 / 0.5 处 0.14 / 0.82 处 0.04 / 边缘 0）乘以不透明度，
   再洒随机颗粒（数量 min(140, 10 + r*0.9)，颗粒半径 0.5~1.7px，外围更淡）。
   单次落笔只盖住一部分，来回喷才慢慢变实。 */
void StampAir(WtCtx* c, WtSlot& s, WtLayer& L, float cx, float cy, float radius, float op) {
    if (radius < 0.5f || op <= 0.0005f) return;
    int x0 = std::max(0, (int)floorf(cx - radius)), x1 = std::min(s.W - 1, (int)ceilf(cx + radius));
    int y0 = std::max(0, (int)floorf(cy - radius)), y1 = std::min(s.H - 1, (int)ceilf(cy + radius));
    if (x1 < x0 || y1 < y0) return;
    float cr = c->color[0] * 255.f, cg = c->color[1] * 255.f, cb = c->color[2] * 255.f;
    bool hasShared = !c->sharedPaint && s.sharedMask.size() == (size_t)s.W * s.H;
    uint32_t seed = (++c->stampSeq) * 2654435761u + 0x51ed270bu;
    auto blendPixel = [&](int x, int y, float a) {
        if (a <= 0.0004f) return;
        size_t pixi = (size_t)y * s.W + x;
        if (!s.sel.empty() && pixi < s.sel.size() && s.sel[pixi] == 0) return;
        if (hasShared && s.sharedMask[pixi]) return;
        uint8_t* p = &L.px[pixi * 4];
        if (L.alphaLock) {
            if (p[3] == 0) return;
            /* 锁透明 = 网页画布 source-atop：outRGB = src*a + dst*(1-a)，alpha 保持原值 */
            float nr = (cr / 255.f) * a + (p[2] / 255.f) * (1.0f - a);
            float ng = (cg / 255.f) * a + (p[1] / 255.f) * (1.0f - a);
            float nb = (cb / 255.f) * a + (p[0] / 255.f) * (1.0f - a);
            p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
            p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
            p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
        } else {
            float oldA = p[3] / 255.f;
            float newA = a + oldA * (1.0f - a);
            if (newA <= 0.0001f) return;
            float nr = ((cr / 255.f) * a + (p[2] / 255.f) * oldA * (1.0f - a)) / newA;
            float ng = ((cg / 255.f) * a + (p[1] / 255.f) * oldA * (1.0f - a)) / newA;
            float nb = ((cb / 255.f) * a + (p[0] / 255.f) * oldA * (1.0f - a)) / newA;
            p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
            p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
            p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
            p[3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, newA)) * 255.f);
        }
        L.painted = true;
        MarkSlotDirty(s, x, y, x + 1, y + 1);
        if (c->strokeActive) {
            if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdX1 = x + 1; c->sdY1 = y + 1; c->sdHas = true; }
            else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
        }
    };
    /* 软雾 */
    for (int y = y0; y <= y1; ++y) {
        float dy = y + 0.5f - cy;
        for (int x = x0; x <= x1; ++x) {
            float dx = x + 0.5f - cx;
            float d = sqrtf(dx * dx + dy * dy);
            if (d > radius) continue;
            float t = d / radius;
            float prof;
            if (t <= 0.5f) prof = 0.30f + (0.14f - 0.30f) * (t / 0.5f);
            else if (t <= 0.82f) prof = 0.14f + (0.04f - 0.14f) * ((t - 0.5f) / 0.32f);
            else prof = 0.04f * (1.0f - (t - 0.82f) / 0.18f);
            blendPixel(x, y, op * prof);
        }
    }
    /* 随机颗粒 */
    int specks = std::min(140, (int)std::lround(10.0f + radius * 0.9f));
    float speckR = std::max(0.5f, std::min(1.7f, radius * 0.045f));
    for (int i = 0; i < specks; ++i) {
        float ang = AirRand(seed, i * 8 + 1) * 6.2831853f;
        float rad = sqrtf(AirRand(seed, i * 8 + 2)) * radius * 0.96f;
        float sx = cx + cosf(ang) * rad, sy = cy + sinf(ang) * rad;
        float a = op * (0.10f + AirRand(seed, i * 8 + 3) * 0.35f) * (1.0f - rad / (radius * 1.05f) * 0.55f);
        float rr = speckR * (0.6f + AirRand(seed, i * 8 + 4) * 0.9f);
        int bx0 = std::max(x0, (int)floorf(sx - rr)), bx1 = std::min(x1, (int)ceilf(sx + rr));
        int by0 = std::max(y0, (int)floorf(sy - rr)), by1 = std::min(y1, (int)ceilf(sy + rr));
        for (int y = by0; y <= by1; ++y) {
            for (int x = bx0; x <= bx1; ++x) {
                float dx = x + 0.5f - sx, dy = y + 0.5f - sy;
                float d = sqrtf(dx * dx + dy * dy);
                if (d > rr) continue;
                float edge = d > rr - 0.6f ? (rr - d) / 0.6f : 1.0f;
                blendPixel(x, y, a * std::max(0.0f, std::min(1.0f, edge)));
            }
        }
    }
}
static void StampDecalEx(WtCtx* c, WtSlot& s, WtLayer& L, const uint8_t* img, int iw, int ih, float cx, float cy, float widthPx, float rotRad, float op, bool mirror, bool flipH, bool flipV, bool tintOn, const float* tintIn, const float* tintOut, const float* palIn, const float* palOut, bool singleScope, const std::vector<int>* islandTris = nullptr) {
    if (iw < 1 || ih < 1 || !img || op <= 0.001f) return;
    float sc = std::max(2.0f, widthPx) / (float)iw;
    float dw = iw * sc, dh = ih * sc;
    float rad = 0.5f * sqrtf(dw * dw + dh * dh);
    int x0 = std::max(0, (int)floorf(cx - rad)), x1 = std::min(s.W - 1, (int)ceilf(cx + rad));
    int y0 = std::max(0, (int)floorf(cy - rad)), y1 = std::min(s.H - 1, (int)ceilf(cy + rad));
    if (x1 < x0 || y1 < y0) return;
    float cs = cosf(rotRad), sn = sinf(rotRad);
    // 单面绘制：截断在落点所在的连续曲面片 UV 岛外（片外像素直接不印）
    std::vector<uint8_t> scopeMask;
    if (singleScope && islandTris && !islandTris->empty()) {
        scopeMask.assign((size_t)s.W * s.H, 0);
        size_t nv2 = c->model.verts.size(), ni2 = c->model.indices.size();
        for (int k : *islandTris) {
            if (k < 0 || (size_t)k * 3 + 2 >= ni2) continue;
            uint32_t ia = c->model.indices[(size_t)k * 3], ib = c->model.indices[(size_t)k * 3 + 1], id = c->model.indices[(size_t)k * 3 + 2];
            if (ia >= nv2 || ib >= nv2 || id >= nv2) continue;
            const WtVertex& A = c->model.verts[ia]; const WtVertex& B = c->model.verts[ib]; const WtVertex& D = c->model.verts[id];
            WtFaceInfo f{}; f.u[0] = A.u; f.v[0] = A.v; f.u[1] = B.u; f.v[1] = B.v; f.u[2] = D.u; f.v[2] = D.v;
            RasterFaceTexels(f, s.W, s.H, [&](int idx) { scopeMask[(size_t)idx] = 1; });
        }
    }
    bool hasScope = !scopeMask.empty();
    /* 与旧版一致：单面绘制模式只保留落点所在连续曲面片；没有曲面片掩码时直接不印，
       不能回退到共用区掩码（旧版单面模式只截掉共享面，不看 sharedPaint）。 */
    if (singleScope && !hasScope) return;
    bool hasShared = !c->sharedPaint && s.sharedMask.size() == (size_t)s.W * s.H;
    for (int y = y0; y <= y1; ++y) {
        for (int x = x0; x <= x1; ++x) {
            if (hasShared && s.sharedMask[(size_t)y * s.W + x]) continue;
            if (hasScope && !scopeMask[(size_t)y * s.W + x]) continue;
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
            float lx = dx * cs + dy * sn, ly = -dx * sn + dy * cs;
            float u = lx / sc + iw * 0.5f, v = ly / sc + ih * 0.5f;
            if (u < 0 || v < 0 || u >= iw || v >= ih) continue;
            int ix = (int)u, iy = (int)v;
            if (flipH) ix = iw - 1 - ix;
            if (flipV) iy = ih - 1 - iy;
            if (!s.sel.empty() && (size_t)y * s.W + x < s.sel.size() && s.sel[(size_t)y * s.W + x] == 0) continue;
            const uint8_t* q = &img[((size_t)iy * iw + ix) * 4];
            float a = (q[3] / 255.f) * op;
            if (a <= 0.002f) continue;
            float sr = q[2] / 255.f, sg = q[1] / 255.f, sb = q[0] / 255.f;
            if (tintOn && tintIn && tintOut && palIn && palOut) {
                /* 原版双色配色：按“离原图内部主色近还是离外轮廓色近”分配 t，再平滑映射到新内部/外部色 */
                float dIn = sqrtf((sr - palIn[0]) * (sr - palIn[0]) + (sg - palIn[1]) * (sg - palIn[1]) + (sb - palIn[2]) * (sb - palIn[2]));
                float dOut = sqrtf((sr - palOut[0]) * (sr - palOut[0]) + (sg - palOut[1]) * (sg - palOut[1]) + (sb - palOut[2]) * (sb - palOut[2]));
                float sum = dIn + dOut;
                float tt = sum < 0.004f ? 1.0f : dOut / sum;
                tt = std::max(0.0f, std::min(1.0f, tt));
                tt = tt * tt * (3.0f - 2.0f * tt);
                sr = tintOut[0] + (tintIn[0] - tintOut[0]) * tt;
                sg = tintOut[1] + (tintIn[1] - tintOut[1]) * tt;
                sb = tintOut[2] + (tintIn[2] - tintOut[2]) * tt;
            }
            uint8_t* p = &L.px[((size_t)y * s.W + x) * 4];
            if (L.alphaLock && p[3] == 0) continue;
            float oldA = p[3] / 255.f;
            float newA = a + oldA * (1.f - a);
            if (newA <= 0.0001f) continue;
            float nr = (sr * a + (p[2] / 255.f) * oldA * (1.f - a)) / newA;
            float ng = (sg * a + (p[1] / 255.f) * oldA * (1.f - a)) / newA;
            float nb = (sb * a + (p[0] / 255.f) * oldA * (1.f - a)) / newA;
            p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
            p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
            p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
            p[3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, newA)) * 255.f);
            L.painted = true;
            MarkSlotDirty(s, x, y, x + 1, y + 1);
            if (c->strokeActive) {
                if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdX1 = x + 1; c->sdY1 = y + 1; c->sdHas = true; }
                else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
            }
        }
    }
}
static void StampDecal(WtCtx* c, WtSlot& s, WtLayer& L, float cx, float cy, float widthPx, float rotRad, float op, bool mirror) {
    StampDecalEx(c, s, L, c->decalPx.data(), c->decalW, c->decalH, cx, cy, widthPx, rotRad, op, mirror, c->decalFlipH, c->decalFlipV, c->decalTintMode == 1, c->decalTintIn, c->decalTintOut, c->decalPalIn, c->decalPalOut, c->decalSingleScope);
}
// 刻蚀：沿笔刷圆盘按高度坡度做方向光浮雕（左上光照时左上亮、右下暗，中间为凹槽）
static void StampEtch(WtCtx* c, WtSlot& s, WtLayer& L, float cx, float cy, float radius, float op) {
    int x0 = std::max(0, (int)floorf(cx - radius)), x1 = std::min(s.W - 1, (int)ceilf(cx + radius));
    int y0 = std::max(0, (int)floorf(cy - radius)), y1 = std::min(s.H - 1, (int)ceilf(cy + radius));
    if (x1 < x0 || y1 < y0) return;
    float depth = std::max(-3.0f, std::min(3.0f, c->etchDepth));
    if (fabsf(depth) < 0.2f) depth = depth < 0 ? -0.2f : 0.2f;
    float lx = c->etchLightX, ly = c->etchLightY;
    float ll = sqrtf(lx * lx + ly * ly); if (ll > 0.001f) { lx /= ll; ly /= ll; }
    bool hasBase = s.base.size() == (size_t)s.W * s.H * 4;
    bool hasShared = !c->sharedPaint && s.sharedMask.size() == (size_t)s.W * s.H;
    for (int y = y0; y <= y1; ++y) {
        for (int x = x0; x <= x1; ++x) {
            size_t pixi = (size_t)y * s.W + x;
            if (!s.sel.empty() && pixi < s.sel.size() && s.sel[pixi] == 0) continue;
            if (hasShared && s.sharedMask[pixi]) continue;
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
            float d = sqrtf(dx * dx + dy * dy);
            if (d > radius) continue;
            float t = d / radius;
            float a = op * (1.0f - t * t * t);
            if (a <= 0.002f) continue;
            uint8_t* p = &L.px[pixi * 4];
            float sr = 0, sg = 0, sb = 0;
            if (hasBase) { const uint8_t* b = &s.base[pixi * 4]; sb = b[0] / 255.f; sg = b[1] / 255.f; sr = b[2] / 255.f; }
            if (p[3] > 0) { float la = p[3] / 255.f; sr = sr * (1 - la) + (p[2] / 255.f) * la; sg = sg * (1 - la) + (p[1] / 255.f) * la; sb = sb * (1 - la) + (p[0] / 255.f) * la; }
            // 凹槽轮廓：边缘坡度 + 方向光
            float nx2 = dx / radius, ny2 = dy / radius;
            float band = expf(-powf((t - 0.72f) / 0.26f, 2.0f));
            float lit = (nx2 * lx + ny2 * ly);
            float mul = 1.0f + band * lit * 1.25f * depth - (1.0f - band) * 0.16f * depth;
            mul = std::max(0.22f, std::min(1.9f, mul));
            float tr = std::min(1.f, sr * mul), tg = std::min(1.f, sg * mul), tb = std::min(1.f, sb * mul);
            if (c->etchColor) {
                float lum = 0.30f * tr + 0.59f * tg + 0.11f * tb;
                tr = tr * 0.35f + std::min(1.f, c->etchColorRGB[0] * lum * 1.55f) * 0.65f;
                tg = tg * 0.35f + std::min(1.f, c->etchColorRGB[1] * lum * 1.55f) * 0.65f;
                tb = tb * 0.35f + std::min(1.f, c->etchColorRGB[2] * lum * 1.55f) * 0.65f;
            }
            float oldA = p[3] / 255.f;
            float newA = a + oldA * (1.f - a);
            if (newA <= 0.0001f) continue;
            float nr = (tr * a + (p[2] / 255.f) * oldA * (1.f - a)) / newA;
            float ng = (tg * a + (p[1] / 255.f) * oldA * (1.f - a)) / newA;
            float nb = (tb * a + (p[0] / 255.f) * oldA * (1.f - a)) / newA;
            p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
            p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
            p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
            p[3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, newA)) * 255.f);
            L.painted = true;
            MarkSlotDirty(s, x, y, x + 1, y + 1);
            if (c->strokeActive) {
                if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdX1 = x + 1; c->sdY1 = y + 1; c->sdHas = true; }
                else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
            }
        }
    }
}
static void RestoreBaseAndStampDecals(WtCtx* c, WtSlot& s) {
    if (!s.decalBaseValid || s.decalBaseLayer < 1) return;
    EnsureLayerPx(s, s.decalBaseLayer);
    WtLayer& L = s.layers[s.decalBaseLayer];
    if (L.px.size() == s.decalBasePx.size()) L.px = s.decalBasePx;
    for (auto& pl : s.decals) {
        if (pl.layer != s.decalBaseLayer || pl.hidden) continue;
        StampDecalEx(c, s, L, pl.px.data(), pl.iw, pl.ih, pl.cx, pl.cy, pl.widthPx, pl.rotRad, pl.op, pl.mirror, pl.flipH, pl.flipV, pl.tintOn, pl.tint, pl.tintOut, pl.palIn, pl.palOut, pl.singleScope, &pl.islandTris);
    }
    MarkSlotDirty(s, 0, 0, s.W, s.H);
    if (c->strokeActive) { c->sdX0 = 0; c->sdY0 = 0; c->sdX1 = s.W; c->sdY1 = s.H; c->sdHas = true; }
}
static void InvalidateDecals(WtSlot& s) { s.decals.clear(); s.decalBasePx.clear(); s.decalBaseLayer = 0; s.decalBaseValid = false; }

// 贴花笔尖：用当前贴花图的 alpha 作为笔尖形状，颜色用当前画笔色
static void StampTipColor(WtCtx* c, WtSlot& s, WtLayer& L, float cx, float cy, float widthPx, float op) {
    if (c->decalW < 1 || c->decalH < 1 || c->decalPx.empty() || op <= 0.001f) return;
    int iw = c->decalW, ih = c->decalH;
    float sc = std::max(2.0f, widthPx) / (float)iw;
    float dw = iw * sc, dh = ih * sc;
    float rad = 0.5f * sqrtf(dw * dw + dh * dh);
    int x0 = std::max(0, (int)floorf(cx - rad)), x1 = std::min(s.W - 1, (int)ceilf(cx + rad));
    int y0 = std::max(0, (int)floorf(cy - rad)), y1 = std::min(s.H - 1, (int)ceilf(cy + rad));
    if (x1 < x0 || y1 < y0) return;
    bool hasShared = !c->sharedPaint && s.sharedMask.size() == (size_t)s.W * s.H;
    float cr = c->color[0], cg = c->color[1], cb = c->color[2];
    for (int y = y0; y <= y1; ++y) {
        for (int x = x0; x <= x1; ++x) {
            float lx = x + 0.5f - cx, ly = y + 0.5f - cy;
            float u = lx / sc + iw * 0.5f, v = ly / sc + ih * 0.5f;
            if (u < 0 || v < 0 || u >= iw || v >= ih) continue;
            int ix = (int)u, iy = (int)v;
            if (c->decalFlipH) ix = iw - 1 - ix;
            if (c->decalFlipV) iy = ih - 1 - iy;
            size_t pixi = (size_t)y * s.W + x;
            if (!s.sel.empty() && pixi < s.sel.size() && s.sel[pixi] == 0) continue;
            if (hasShared && s.sharedMask[pixi]) continue;
            const uint8_t* q = &c->decalPx[((size_t)iy * iw + ix) * 4];
            float a = (q[3] / 255.f) * op;
            if (a <= 0.002f) continue;
            uint8_t* p = &L.px[pixi * 4];
            if (L.alphaLock) {
                if (p[3] == 0) continue;
                /* 锁透明 = 网页画布 source-atop：outRGB = src*a + dst*(1-a)，alpha 保持原值 */
                p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, cb * a + (p[0] / 255.f) * (1.f - a))) * 255.f);
                p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, cg * a + (p[1] / 255.f) * (1.f - a))) * 255.f);
                p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, cr * a + (p[2] / 255.f) * (1.f - a))) * 255.f);
            } else {
                float oldA = p[3] / 255.f;
                float newA = a + oldA * (1.f - a);
                if (newA <= 0.0001f) continue;
                p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, (cb * a + (p[0] / 255.f) * oldA * (1.f - a)) / newA)) * 255.f);
                p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, (cg * a + (p[1] / 255.f) * oldA * (1.f - a)) / newA)) * 255.f);
                p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, (cr * a + (p[2] / 255.f) * oldA * (1.f - a)) / newA)) * 255.f);
                p[3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, newA)) * 255.f);
            }
            L.painted = true;
            MarkSlotDirty(s, x, y, x + 1, y + 1);
            if (c->strokeActive) {
                if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdX1 = x + 1; c->sdY1 = y + 1; c->sdHas = true; }
                else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
            }
        }
    }
}
// 局部模糊笔刷 v23：对齐网页版 blurAt —— 预乘 alpha 高斯模糊（半径 = 笔刷半径*0.12，1..24px）、
// 只替换颜色不动 alpha（不向外扩散、不把透明像素压黑）、没画过的像素不参与不写、
// 圆盘内前 65% 全额后 35% 线性羽化（原来是盒式模糊+alpha 一起糊，透明层会扩边变色）。
static void BlurPatch(WtCtx* c, WtSlot& s, WtLayer& L, float cx, float cy, float radius, float op) {
    if (L.px.size() != (size_t)s.W * s.H * 4) return;
    float r = std::max(1.0f, std::min(180.0f, radius));
    float sigma = std::max(1.0f, std::min(24.0f, r * 0.12f));
    int kR = std::max(1, (int)ceilf(sigma * 2.2f));
    int pad = kR + 1;
    int x0 = std::max(0, (int)floorf(cx - r) - pad), x1 = std::min(s.W - 1, (int)ceilf(cx + r) + pad);
    int y0 = std::max(0, (int)floorf(cy - r) - pad), y1 = std::min(s.H - 1, (int)ceilf(cy + r) + pad);
    if (x1 < x0 || y1 < y0) return;
    int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
    std::vector<float> kern((size_t)(2 * kR + 1));
    float inv = 1.0f / (sigma * sqrtf(6.2831853f));
    for (int i = -kR; i <= kR; ++i) kern[(size_t)(i + kR)] = inv * expf(-(float)(i * i) / (2.0f * sigma * sigma));
    std::vector<float> src((size_t)bw * bh * 4), tmp((size_t)bw * bh * 4), dst((size_t)bw * bh * 4);
    for (int y = 0; y < bh; ++y) {
        const uint8_t* line = &L.px[((size_t)(y0 + y) * s.W + x0) * 4];
        for (int x = 0; x < bw; ++x) {
            float a = line[(size_t)x * 4 + 3] / 255.f;
            float* q = &src[((size_t)y * bw + x) * 4];
            q[0] = line[(size_t)x * 4 + 0] * a; q[1] = line[(size_t)x * 4 + 1] * a; q[2] = line[(size_t)x * 4 + 2] * a; q[3] = a; // alpha 用 0..1 预乘，后面 q[0]/q[3] 才是正确颜色
        }
    }
    for (int y = 0; y < bh; ++y) {
        for (int x = 0; x < bw; ++x) {
            float a0 = 0, a1 = 0, a2 = 0, a3 = 0;
            for (int k = -kR; k <= kR; ++k) {
                int sx = std::max(0, std::min(bw - 1, x + k));
                const float* p = &src[((size_t)y * bw + (size_t)sx) * 4];
                float w = kern[(size_t)(k + kR)];
                a0 += p[0] * w; a1 += p[1] * w; a2 += p[2] * w; a3 += p[3] * w;
            }
            float* q = &tmp[((size_t)y * bw + x) * 4];
            q[0] = a0; q[1] = a1; q[2] = a2; q[3] = a3;
        }
    }
    for (int y = 0; y < bh; ++y) {
        for (int x = 0; x < bw; ++x) {
            float a0 = 0, a1 = 0, a2 = 0, a3 = 0;
            for (int k = -kR; k <= kR; ++k) {
                int sy = std::max(0, std::min(bh - 1, y + k));
                const float* p = &tmp[((size_t)sy * bw + (size_t)x) * 4];
                float w = kern[(size_t)(k + kR)];
                a0 += p[0] * w; a1 += p[1] * w; a2 += p[2] * w; a3 += p[3] * w;
            }
            float* q = &dst[((size_t)y * bw + x) * 4];
            q[0] = a0; q[1] = a1; q[2] = a2; q[3] = a3;
        }
    }
    bool hasShared = !c->sharedPaint && s.sharedMask.size() == (size_t)s.W * s.H;
    float feather = std::max(1.0f, r * 0.35f);
    float opf = std::max(0.1f, std::min(1.0f, op));
    for (int y = y0; y <= y1; ++y) {
        float dy = (float)y - cy;
        for (int x = x0; x <= x1; ++x) {
            float dx = (float)x - cx;
            float dist = sqrtf(dx * dx + dy * dy);
            if (dist > r) continue;
            size_t pixi = (size_t)y * s.W + x;
            if (!s.sel.empty() && pixi < s.sel.size() && s.sel[pixi] == 0) continue;
            if (hasShared && s.sharedMask[pixi]) continue;
            uint8_t* p = &L.px[pixi * 4];
            if (p[3] == 0) continue; // 没画过的像素不参与、也不被写：模糊不会把笔迹外扩
            float w = std::min(1.0f, (r - dist) / feather) * opf;
            if (w <= 0.0f) continue;
            const float* q = &dst[((size_t)(y - y0) * bw + (size_t)(x - x0)) * 4];
            float ba = q[3];
            float bb = ba > 0.001f ? q[0] / ba : (float)p[0];
            float bg = ba > 0.001f ? q[1] / ba : (float)p[1];
            float br = ba > 0.001f ? q[2] / ba : (float)p[2];
            p[0] = (uint8_t)std::lround(std::max(0.f, std::min(255.f, p[0] * (1.0f - w) + bb * w)));
            p[1] = (uint8_t)std::lround(std::max(0.f, std::min(255.f, p[1] * (1.0f - w) + bg * w)));
            p[2] = (uint8_t)std::lround(std::max(0.f, std::min(255.f, p[2] * (1.0f - w) + br * w)));
            L.painted = true;
            MarkSlotDirty(s, x, y, x + 1, y + 1);
            if (c->strokeActive) {
                if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdY1 = y + 1; c->sdX1 = x + 1; c->sdHas = true; }
                else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
            }
        }
    }
}

// 3D 左右镜像：UV(px,py) → 模型空间点 → 关于包围盒 X 中线镜像 → 同一槽位上的 UV
static bool UvToWorld(WtModel& m, int slotIdx, float u, float v, float& wx, float& wy, float& wz) {
    for (auto& pr : m.prims) {
        if (pr.slot != slotIdx) continue;
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            uint32_t ia = m.indices[pr.idxStart + i], ib = m.indices[pr.idxStart + i + 1], id = m.indices[pr.idxStart + i + 2];
            if (ia >= m.verts.size() || ib >= m.verts.size() || id >= m.verts.size()) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[id];
            float x0 = A.u, y0 = A.v, x1 = B.u, y1 = B.v, x2 = D.u, y2 = D.v;
            float den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2);
            if (fabsf(den) < 1e-12f) continue;
            float w0 = ((y1 - y2) * (u - x2) + (x2 - x1) * (v - y2)) / den;
            float w1 = ((y2 - y0) * (u - x2) + (x0 - x2) * (v - y2)) / den;
            float w2 = 1.0f - w0 - w1;
            if (w0 >= -0.002f && w1 >= -0.002f && w2 >= -0.002f) {
                wx = w0 * A.px + w1 * B.px + w2 * D.px;
                wy = w0 * A.py + w1 * B.py + w2 * D.py;
                wz = w0 * A.pz + w1 * B.pz + w2 * D.pz;
                return true;
            }
        }
    }
    return false;
}
static bool WorldToUv(WtModel& m, int slotIdx, float px, float py, float pz, float& outU, float& outV) {
    float best = 1e30f; bool found = false;
    for (auto& pr : m.prims) {
        if (pr.slot != slotIdx) continue;
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            uint32_t ia = m.indices[pr.idxStart + i], ib = m.indices[pr.idxStart + i + 1], id = m.indices[pr.idxStart + i + 2];
            if (ia >= m.verts.size() || ib >= m.verts.size() || id >= m.verts.size()) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[id];
            float e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
            float e2x = D.px - A.px, e2y = D.py - A.py, e2z = D.pz - A.pz;
            float nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
            float nn = nx * nx + ny * ny + nz * nz;
            if (nn < 1e-12f) continue;
            float vx = px - A.px, vy = py - A.py, vz = pz - A.pz;
            float t = (vx * nx + vy * ny + vz * nz) / nn;
            float qx = px - nx * t, qy = py - ny * t, qz = pz - nz * t;
            // 面积法重心坐标
            float b1x = B.px - A.px, b1y = B.py - A.py, b1z = B.pz - A.pz;
            float b2x = D.px - A.px, b2y = D.py - A.py, b2z = D.pz - A.pz;
            float q1x = qx - A.px, q1y = qy - A.py, q1z = qz - A.pz;
            float d00 = b1x * b1x + b1y * b1y + b1z * b1z;
            float d01 = b1x * b2x + b1y * b2y + b1z * b2z;
            float d11 = b2x * b2x + b2y * b2y + b2z * b2z;
            float d20 = q1x * b1x + q1y * b1y + q1z * b1z;
            float d21 = q1x * b2x + q1y * b2y + q1z * b2z;
            float den = d00 * d11 - d01 * d01;
            if (fabsf(den) < 1e-14f) continue;
            float wb = (d11 * d20 - d01 * d21) / den;
            float wd = (d00 * d21 - d01 * d20) / den;
            float wa = 1.0f - wb - wd;
            if (wa < -0.01f || wb < -0.01f || wd < -0.01f) continue;
            float dist = fabsf(t) * sqrtf(nn);
            if (dist < best) {
                best = dist;
                outU = wa * A.u + wb * B.u + wd * D.u;
                outV = wa * A.v + wb * B.v + wd * D.v;
                found = true;
            }
        }
    }
    return found && best < (m.radius * 0.25f + 1.0f);
}
void PaintStrokeUV(WtCtx* c, float u0, float v0, float u1, float v1) {
    if (!c->hasModel) return;
    int idx = 0;
    WtSlot* sp = ActiveSlot(c, &idx);
    if (!sp) return;
    WtSlot& s = *sp;
    if (s.active < 1) s.active = 1;
    EnsureLayerPx(s, s.active);
    WtLayer& L = s.layers[s.active];
    if (!c->sharedPaint) EnsureSharedMask(c->model, idx);
    float rad = std::max(1.0f, c->brushSize * 0.5f);
    float effOp = c->brushOp;
    if (c->penPressureOn) {
        float p = std::max(0.0f, std::min(1.0f, c->penPressure));
        float f = p;
        if (c->penCurve == 1) f = p * p * (3.0f - 2.0f * p);
        else if (c->penCurve == 2) f = std::max(0.0f, std::min(1.0f, p * 1.6f));
        float mn = std::max(0.0f, std::min(1.0f, c->penMinPct * 0.01f));
        rad *= mn + (1.0f - mn) * f;
        rad = std::max(0.8f, rad);
        if (c->penAlphaOn) effOp *= 0.15f + 0.85f * f;
    }
    float x0 = u0 * s.W, y0 = v0 * s.H, x1 = u1 * s.W, y1 = v1 * s.H;
    float dist = sqrtf((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
    bool isAir = (c->tool == WT_TOOL_BRUSH && c->airBrush);
    float step = isAir ? std::max(2.0f, c->brushSize * 0.16f)
                       : std::max(0.7f, rad * 2.0f * std::max(0.02f, c->brushSpacing));
    int n = std::max(1, (int)ceilf(dist / step));
    bool eraser = (c->tool == WT_TOOL_ERASER);
    int sym = c->symMask;
    float mcx = (c->model.minb[0] + c->model.maxb[0]) * 0.5f;
    auto stampAt = [&](float px, float py) {
        if (c->brushJitter > 0.0001f && (c->tool == WT_TOOL_BRUSH || eraser)) {
            ++c->stampSeq;
            uint32_t hs = (c->stampSeq * 2654435761u) ^ 0x9e3779b9u;
            uint32_t hs2 = (c->stampSeq * 2246822519u) ^ 0x85ebca6bu;
            float hx = (float)((hs >> 8) & 0xffffu) / 65535.0f, hy = (float)((hs2 >> 8) & 0xffffu) / 65535.0f;
            px += (hx - 0.5f) * 2.0f * rad * c->brushJitter;
            py += (hy - 0.5f) * 2.0f * rad * c->brushJitter;
        }
        if (c->tool == WT_TOOL_ETCH) StampEtch(c, s, L, px, py, rad, effOp);
        else if (c->tool == WT_TOOL_BLUR) BlurPatch(c, s, L, px, py, rad, effOp);
        else if (c->tool == WT_TOOL_BRUSH && isAir) StampAir(c, s, L, px, py, rad, effOp);
        else if (c->tool == WT_TOOL_BRUSH && c->brushShape == 4 && c->decalW > 0 && c->decalH > 0) StampTipColor(c, s, L, px, py, rad * 2.0f, effOp);
        else StampDisk(c, s, L, px, py, rad, c->brushHard, effOp, eraser);
    };
    for (int i = 0; i <= n; ++i) {
        float t = (float)i / (float)n;
        float px = x0 + (x1 - x0) * t, py = y0 + (y1 - y0) * t;
        stampAt(px, py);
        if (sym & 1) stampAt((float)s.W - px, py);   // UV X 镜像
        if (sym & 2) stampAt(px, (float)s.H - py);   // UV Y 镜像
        if ((sym & 3) == 3) stampAt((float)s.W - px, (float)s.H - py);
        if (sym & 4) {                                // 3D 左右镜像（世界 X 轴镜像到同槽位）
            float wx, wy, wz;
            if (UvToWorld(c->model, idx, px / s.W, py / s.H, wx, wy, wz)) {
                float mu, mv;
                if (WorldToUv(c->model, idx, 2.0f * mcx - wx, wy, wz, mu, mv)) stampAt(mu * s.W, mv * s.H);
            }
        }
    }
}
void BeginStroke(WtCtx* c) {
    int idx = 0;
    WtSlot* sp = ActiveSlot(c, &idx);
    if (!sp) return;
    WtSlot& s = *sp;
    if (!c->sharedPaint) EnsureSharedMask(c->model, idx);
    if (c->tool != WT_TOOL_DECAL) InvalidateDecals(s);
    if (s.active < 1) s.active = 1;
    EnsureLayerPx(s, s.active);
    c->strokeSlot = idx;
    c->strokeLayer = s.active;
    c->strokeOld = s.layers[s.active].px;
    c->strokeActive = true;
    c->sdHas = false;
}
void PushUndoFromSnapshot(WtCtx* c, int slotIdx) {
    if (!c->sdHas || !c->strokeActive) return;
    WtSlot& s = c->model.slots[c->strokeSlot];
    WtUndo u; u.slot = c->strokeSlot; u.layer = c->strokeLayer;
    u.x0 = c->sdX0; u.y0 = c->sdY0; u.x1 = c->sdX1; u.y1 = c->sdY1;
    int w = u.x1 - u.x0, h = u.y1 - u.y0;
    if (w <= 0 || h <= 0) return;
    u.oldPx.resize((size_t)w * h * 4); u.newPx.resize((size_t)w * h * 4);
    for (int y = 0; y < h; ++y) {
        size_t srcOff = ((size_t)(u.y0 + y) * s.W + u.x0) * 4;
        memcpy(&u.oldPx[(size_t)y * w * 4], &c->strokeOld[srcOff], (size_t)w * 4);
        memcpy(&u.newPx[(size_t)y * w * 4], &s.layers[u.layer].px[srcOff], (size_t)w * 4);
    }
    c->undoStack.push_back(std::move(u));
    if (c->undoStack.size() > 80) c->undoStack.erase(c->undoStack.begin());
    c->redoStack.clear();
}
void EndStroke(WtCtx* c) {
    if (!c->strokeActive) return;
    WtLog(L"EndStroke slot=%d layer=%d dirty=%d bbox=(%d,%d)-(%d,%d)", c->strokeSlot, c->strokeLayer, (int)c->sdHas, c->sdX0, c->sdY0, c->sdX1, c->sdY1);
    PushUndoFromSnapshot(c, c->strokeSlot);
    c->strokeActive = false;
    c->sdHas = false;
    c->strokeOld.clear(); c->strokeOld.shrink_to_fit();
    WtSlot& s = c->model.slots[c->strokeSlot];
    FlushSlotDirty(c, s);
}
static void ApplyUndoStep(WtCtx* c, WtUndo& u, bool useOld) {
    if (u.slot < 0 || u.slot >= (int)c->model.slots.size()) return;
    WtSlot& s = c->model.slots[u.slot];
    if (u.layer < 1 || u.layer >= (int)s.layers.size()) return;
    EnsureLayerPx(s, u.layer);
    const std::vector<uint8_t>& srcv = useOld ? u.oldPx : u.newPx;
    int w = u.x1 - u.x0, h = u.y1 - u.y0;
    for (int y = 0; y < h; ++y) {
        size_t dstOff = ((size_t)(u.y0 + y) * s.W + u.x0) * 4;
        memcpy(&s.layers[u.layer].px[dstOff], &srcv[(size_t)y * w * 4], (size_t)w * 4);
    }
    MarkSlotDirty(s, u.x0, u.y0, u.x1, u.y1);
    FlushSlotDirty(c, s);
}

// ---------------- 相机 ----------------
static void GetCamera(WtCtx* c, XMFLOAT3& eye, XMMATRIX& view, XMMATRIX& proj) {
    if (c->extCam) {
        eye = XMFLOAT3(c->camEye[0], c->camEye[1], c->camEye[2]);
        XMVECTOR e = XMLoadFloat3(&eye), t = XMVectorSet(c->camTarget[0], c->camTarget[1], c->camTarget[2], 1),
                 up = XMVectorSet(c->camUp[0], c->camUp[1], c->camUp[2], 0);
        float aspect = (float)std::max(1, c->W) / (float)std::max(1, c->H);
        float dist = XMVectorGetX(XMVector3Length(XMVectorSubtract(t, e)));
        float nearZ = std::max(0.05f, std::min(dist, c->model.radius * 10.f + 10.f) * 0.004f);
        float farZ = dist + c->model.radius * 40.f + 2000.f;
        view = XMMatrixLookAtRH(e, t, up);
        proj = XMMatrixPerspectiveFovRH(std::max(0.05f, std::min(3.0f, c->camFov)), aspect, nearZ, farZ);
        return;
    }
    float cp = cosf(c->pitch), sp = sinf(c->pitch);
    eye = XMFLOAT3(c->tx + c->dist * cp * sinf(c->yaw), c->ty + c->dist * sp, c->tz + c->dist * cp * cosf(c->yaw));
    XMVECTOR e = XMLoadFloat3(&eye), t = XMVectorSet(c->tx, c->ty, c->tz, 1), up = XMVectorSet(0, 1, 0, 0);
    view = XMMatrixLookAtRH(e, t, up);
    float aspect = (float)std::max(1, c->W) / (float)std::max(1, c->H);
    float nearZ = std::max(0.02f, c->dist * 0.004f), farZ = c->dist * 40.f + c->model.radius * 20.f + 100.f;
    proj = XMMatrixPerspectiveFovRH(c->fov, aspect, nearZ, farZ);
}
void FitView(WtCtx* c) {
    c->tx = c->model.cx; c->ty = c->model.cy; c->tz = c->model.cz;
    c->dist = c->model.radius / sinf(c->fov * 0.5f) * 0.80f;
}
void SetViewPreset(WtCtx* c, int preset) {
    switch (preset) {
    case 1: c->yaw = 0.0f; c->pitch = 0.0f; break;            // 前
    case 2: c->yaw = 0.0f; c->pitch = 1.5f; break;            // 顶
    case 3: c->yaw = -1.5708f; c->pitch = 0.05f; break;       // 左
    case 4: c->yaw = 1.5708f; c->pitch = 0.05f; break;        // 右
    case 5: c->yaw = 3.14159f; c->pitch = 0.0f; break;        // 后
    case 6: c->yaw = 0.0f; c->pitch = -1.5f; break;           // 底
    case 7:                                                    // 座舱（贴近车体顶部向前看）
        c->yaw = 0.0f; c->pitch = 0.02f;
        FitView(c);
        c->ty = c->model.maxb[1] - c->model.radius * 0.10f;
        c->tz = c->model.cz + c->model.radius * 0.05f;
        c->dist = std::max(0.05f, c->model.radius * 0.16f);
        c->fov = 1.05f;
        return;
    default: c->yaw = 0.62f; c->pitch = 0.36f; break;          // 默认 3/4
    }
    FitView(c);
}

// ---------------- 网格 ----------------
static void BuildGrid(WtCtx* c) {
    if (c->gridVB) { c->gridVB->Release(); c->gridVB = nullptr; c->gridCount = 0; }
    if (!c->hasModel) return;
    float radius = c->model.radius;
    float target = std::max(4.0f, radius * 2.0f);
    float step = powf(10.0f, floorf(log10f(target / 20.0f)));
    if (target / 20.0f / step > 4.0f) step *= 5.0f;
    else if (target / 20.0f / step > 1.8f) step *= 2.0f;
    int half = 20;
    float ext = step * half;
    float gy = c->model.minb[1] - radius * 0.005f;
    std::vector<float> v;
    for (int i = -half; i <= half; ++i) {
        float o = i * step;
        v.push_back(-ext); v.push_back(gy); v.push_back(o); v.push_back(ext); v.push_back(gy); v.push_back(o);
        v.push_back(o); v.push_back(gy); v.push_back(-ext); v.push_back(o); v.push_back(gy); v.push_back(ext);
    }
    D3D11_BUFFER_DESC bd{}; bd.ByteWidth = (UINT)(v.size() * 4); bd.Usage = D3D11_USAGE_IMMUTABLE; bd.BindFlags = D3D11_BIND_VERTEX_BUFFER;
    D3D11_SUBRESOURCE_DATA sd{}; sd.pSysMem = v.data();
    c->dev->CreateBuffer(&bd, &sd, &c->gridVB);
    c->gridCount = (int)(v.size() / 3);
}

// ---------------- 渲染 ----------------
static void RenderPickPass(WtCtx* c, XMMATRIX view, XMMATRIX proj) {
    if (!c->rtvPick || !c->dsvPick || !c->texPick) return;
    c->dc->OMSetRenderTargets(1, &c->rtvPick, c->dsvPick);
    D3D11_VIEWPORT vp{}; vp.Width = (float)c->W; vp.Height = (float)c->H; vp.MaxDepth = 1;
    c->dc->RSSetViewports(1, &vp);
    float clr[4] = { -1, -1, -1, -1 };
    c->dc->ClearRenderTargetView(c->rtvPick, clr);
    c->dc->ClearDepthStencilView(c->dsvPick, D3D11_CLEAR_DEPTH, 1.0f, 0);
    if (!c->hasModel || !c->vb || !c->ib) return;
    c->dc->RSSetState(c->rsSolid);
    c->dc->OMSetDepthStencilState(c->dsOn, 0);
    c->dc->OMSetBlendState(c->bsOpaque, nullptr, 0xFFFFFFFF);
    c->dc->IASetInputLayout(c->ilMesh);
    c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    UINT stride = sizeof(WtVertex), offset = 0;
    ID3D11Buffer* vb = c->vb;
    c->dc->IASetVertexBuffers(0, 1, &vb, &stride, &offset);
    c->dc->IASetIndexBuffer(c->ib, DXGI_FORMAT_R32_UINT, 0);
    c->dc->VSSetShader(c->vsPick, nullptr, 0);
    c->dc->PSSetShader(c->psPick, nullptr, 0);
    ID3D11Buffer* cb = c->cbPick;
    c->dc->VSSetConstantBuffers(0, 1, &cb);
    XMMATRIX vpM = XMMatrixTranspose(view * proj);
    for (auto& prim : c->model.prims) {
        D3D11_MAPPED_SUBRESOURCE ms{};
        if (SUCCEEDED(c->dc->Map(c->cbPick, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) {
            CbPick cbv{}; XMStoreFloat4x4(&cbv.world, XMMatrixTranspose(XMMatrixIdentity())); XMStoreFloat4x4(&cbv.vp, vpM);
            cbv.params = XMFLOAT4((float)prim.slot, 0, 0, 0);
            memcpy(ms.pData, &cbv, sizeof(cbv));
            c->dc->Unmap(c->cbPick, 0);
        }
        c->dc->DrawIndexed(prim.idxCount, prim.idxStart, 0);
    }
}

static void ReleaseSharedVBs(WtCtx* c) {
    if (c->sharedFillVB) { c->sharedFillVB->Release(); c->sharedFillVB = nullptr; }
    if (c->sharedWireVB) { c->sharedWireVB->Release(); c->sharedWireVB = nullptr; }
    c->sharedFillVerts = 0; c->sharedWireVerts = 0; c->sharedVBBuilt = false;
}
static void BuildSharedVBs(WtCtx* c) {
    ReleaseSharedVBs(c);
    c->sharedVBBuilt = true;
    if (!c->hasModel || !c->dev || !c->dc) return;
    BuildSharedInfo(c->model);
    WtModel& m = c->model;
    if (m.sharedFaceCount <= 0) return;
    std::vector<WtVertex> fill, lines;
    fill.reserve((size_t)m.sharedFaceCount * 3); lines.reserve((size_t)m.sharedFaceCount * 6);
    size_t nv = m.verts.size();
    for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi];
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            int k = (pr.idxStart + i) / 3;
            if (k < 0 || (size_t)k >= m.triShared.size() || !m.triShared[k]) continue;
            uint32_t ia = m.indices[(size_t)pr.idxStart + i], ib = m.indices[(size_t)pr.idxStart + i + 1], id = m.indices[(size_t)pr.idxStart + i + 2];
            if (ia >= nv || ib >= nv || id >= nv) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[id];
            fill.push_back(A); fill.push_back(B); fill.push_back(D);
            lines.push_back(A); lines.push_back(B); lines.push_back(B); lines.push_back(D); lines.push_back(D); lines.push_back(A);
        }
    }
    auto makeVB = [&](std::vector<WtVertex>& v, ID3D11Buffer** out, int* outN) {
        if (v.empty()) return;
        D3D11_BUFFER_DESC bd{}; bd.ByteWidth = (UINT)(v.size() * sizeof(WtVertex)); bd.Usage = D3D11_USAGE_IMMUTABLE; bd.BindFlags = D3D11_BIND_VERTEX_BUFFER;
        D3D11_SUBRESOURCE_DATA sd{}; sd.pSysMem = v.data();
        if (SUCCEEDED(c->dev->CreateBuffer(&bd, &sd, out))) *outN = (int)v.size();
    };
    makeVB(fill, &c->sharedFillVB, &c->sharedFillVerts);
    makeVB(lines, &c->sharedWireVB, &c->sharedWireVerts);
}

static void DrawDecalHandles(WtCtx* c);
static void RenderMain(WtCtx* c, XMMATRIX view, XMMATRIX proj, XMFLOAT3 eye) {
    c->dc->OMSetRenderTargets(1, &c->rtvMsaa, c->dsv);
    D3D11_VIEWPORT vp{}; vp.Width = (float)c->W; vp.Height = (float)c->H; vp.MaxDepth = 1;
    c->dc->RSSetViewports(1, &vp);
    float clr[4] = { 0.06f, 0.07f, 0.09f, 1 };
    c->dc->ClearRenderTargetView(c->rtvMsaa, clr);
    c->dc->ClearDepthStencilView(c->dsv, D3D11_CLEAR_DEPTH, 1.0f, 0);
    // 背景（按界面「背景」按钮：深黑 / 工业灰 / 浅灰，颜色与原网页视口 clearColor 对齐）
    c->dc->IASetInputLayout(nullptr);
    c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    c->dc->RSSetState(c->rsSolid);
    c->dc->OMSetDepthStencilState(c->dsOff, 0);
    c->dc->OMSetBlendState(c->bsOpaque, nullptr, 0xFFFFFFFF);
    if (c->cbBg) {
        float bg[3] = { 0.031f, 0.039f, 0.055f };       // #080a0e 深黑
        if (c->bgMode == 1) { bg[0] = 0.149f; bg[1] = 0.169f; bg[2] = 0.204f; }        // #262b34 工业灰
        else if (c->bgMode == 2) { bg[0] = 0.361f; bg[1] = 0.396f; bg[2] = 0.447f; }   // #5c6572 浅灰
        D3D11_MAPPED_SUBRESOURCE ms{};
        if (SUCCEEDED(c->dc->Map(c->cbBg, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) {
            float* p = (float*)ms.pData;
            p[0] = bg[0]; p[1] = bg[1]; p[2] = bg[2]; p[3] = 1;
            p[4] = bg[0]; p[5] = bg[1]; p[6] = bg[2]; p[7] = 1;
            c->dc->Unmap(c->cbBg, 0);
        }
        ID3D11Buffer* bcb = c->cbBg;
        c->dc->VSSetConstantBuffers(0, 1, &bcb);
        c->dc->PSSetConstantBuffers(0, 1, &bcb);
    }
    c->dc->VSSetShader(c->vsBg, nullptr, 0);
    c->dc->PSSetShader(c->psBg, nullptr, 0);
    c->dc->Draw(3, 0);
    if (!c->hasModel || !c->vb || !c->ib) return;
    XMMATRIX vpM = XMMatrixTranspose(view * proj);
    // 网格
    if (c->showGrid && c->gridVB && c->gridCount > 0) {
        D3D11_MAPPED_SUBRESOURCE ms{};
        if (SUCCEEDED(c->dc->Map(c->cbGrid, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) {
            CbGrid g{}; XMStoreFloat4x4(&g.vp, vpM);
            g.color = XMFLOAT4(0.42f, 0.48f, 0.58f, 0.55f);
            float ext = c->model.radius * 2.2f;
            g.params = XMFLOAT4(c->tx, ext, c->tz, 0);
            memcpy(ms.pData, &g, sizeof(g));
            c->dc->Unmap(c->cbGrid, 0);
        }
        UINT stride = 12, offset = 0;
        ID3D11Buffer* gvb = c->gridVB;
        c->dc->IASetInputLayout(nullptr);
        c->dc->IASetVertexBuffers(0, 1, &gvb, &stride, &offset);
        c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_LINELIST);
        c->dc->VSSetShader(c->vsUnlit, nullptr, 0);
        c->dc->PSSetShader(c->psUnlit, nullptr, 0);
        ID3D11Buffer* gcb = c->cbGrid;
        c->dc->VSSetConstantBuffers(0, 1, &gcb);
        c->dc->PSSetConstantBuffers(0, 1, &gcb);
        c->dc->OMSetDepthStencilState(c->dsOn, 0);
        c->dc->OMSetBlendState(c->bsAlpha, nullptr, 0xFFFFFFFF);
        c->dc->Draw(c->gridCount, 0);
    }
    // 模型
    c->dc->IASetInputLayout(c->ilMesh);
    c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    UINT stride = sizeof(WtVertex), offset = 0;
    ID3D11Buffer* vb = c->vb;
    c->dc->IASetVertexBuffers(0, 1, &vb, &stride, &offset);
    c->dc->IASetIndexBuffer(c->ib, DXGI_FORMAT_R32_UINT, 0);
    c->dc->OMSetDepthStencilState(c->dsOn, 0);
    c->dc->OMSetBlendState(c->bsOpaque, nullptr, 0xFFFFFFFF);
    c->dc->RSSetState(c->rsSolid);
    c->dc->VSSetShader(c->vsMesh, nullptr, 0);
    ID3D11Buffer* cb = c->cbMesh;
    c->dc->VSSetConstantBuffers(0, 1, &cb);
    c->dc->PSSetConstantBuffers(0, 1, &cb);
    c->dc->PSSetSamplers(0, 1, &c->samp);
    for (auto& prim : c->model.prims) {
        if (prim.slot < 0 || prim.slot >= (int)c->model.slots.size()) continue;
        WtSlot& s = c->model.slots[prim.slot];
        if (!s.srv) continue;
        D3D11_MAPPED_SUBRESOURCE ms{};
        if (SUCCEEDED(c->dc->Map(c->cbMesh, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) {
            CbMesh m{}; XMStoreFloat4x4(&m.world, XMMatrixTranspose(XMMatrixIdentity())); XMStoreFloat4x4(&m.vp, vpM);
            m.cam = XMFLOAT4(eye.x, eye.y, eye.z, 1);
            m.lkey = XMFLOAT4(0.42f, 0.78f, 0.52f, 1.25f);
            m.lfill = XMFLOAT4(-0.55f, 0.18f, -0.62f, 0.55f);
            m.params = XMFLOAT4(c->pbrRough, c->pbrMetal, c->whiteMode ? 1.0f : 0.0f, (float)c->lightMode);
            m.misc = XMFLOAT4(0, 0, 0, 0);
            memcpy(ms.pData, &m, sizeof(m));
            c->dc->Unmap(c->cbMesh, 0);
        }
        c->dc->PSSetShader(c->psMesh, nullptr, 0);
        c->dc->PSSetShaderResources(0, 1, &s.srv);
        c->dc->DrawIndexed(prim.idxCount, prim.idxStart, 0);
    }
    if (c->showShared3D) { c->dc->OMSetBlendState(c->bsOpaque, nullptr, 0xFFFFFFFF); c->dc->OMSetDepthStencilState(c->dsOn, 0); }
    // 线框叠加（白色线框：带深度偏移的顶点着色器 + 半透明白线）
    if (c->wireframe && g_psWire && g_vsWire) {
        {
            D3D11_MAPPED_SUBRESOURCE ms{};
            if (SUCCEEDED(c->dc->Map(c->cbMesh, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) {
                CbMesh m{}; XMStoreFloat4x4(&m.world, XMMatrixTranspose(XMMatrixIdentity())); XMStoreFloat4x4(&m.vp, vpM);
                m.cam = XMFLOAT4(eye.x, eye.y, eye.z, 1);
                m.lkey = XMFLOAT4(0.42f, 0.78f, 0.52f, 1.25f);
                m.lfill = XMFLOAT4(-0.55f, 0.18f, -0.62f, 0.55f);
                m.params = XMFLOAT4(0, 0, 0, 0);
                memcpy(ms.pData, &m, sizeof(m));
                c->dc->Unmap(c->cbMesh, 0);
            }
        }
        c->dc->IASetInputLayout(c->ilMesh);
        c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11Buffer* wvb = c->vb;
        c->dc->IASetVertexBuffers(0, 1, &wvb, &stride, &offset);
        c->dc->IASetIndexBuffer(c->ib, DXGI_FORMAT_R32_UINT, 0);
        ID3D11Buffer* wcb = c->cbMesh;
        c->dc->VSSetConstantBuffers(0, 1, &wcb);
        c->dc->PSSetConstantBuffers(0, 1, &wcb);
        c->dc->VSSetShader(g_vsWire, nullptr, 0);
        c->dc->RSSetState(c->rsWire);
        c->dc->PSSetShader(g_psWire, nullptr, 0);
        c->dc->OMSetBlendState(c->bsAlpha, nullptr, 0xFFFFFFFF);
        c->dc->OMSetDepthStencilState(c->dsOn, 0);
        for (auto& prim : c->model.prims) {
            if (prim.slot < 0 || prim.slot >= (int)c->model.slots.size()) continue;
            WtSlot& s = c->model.slots[prim.slot];
            if (!s.srv) continue;
            c->dc->DrawIndexed(prim.idxCount, prim.idxStart, 0);
        }
        c->dc->RSSetState(c->rsSolid);
        c->dc->OMSetBlendState(c->bsOpaque, nullptr, 0xFFFFFFFF);
    }
    // 叠加层：区块工具全车三角网格（淡）/ 3D 共用区（红玻璃 + 红边线）
    if (g_psWire && g_vsWire) {
        if (c->showShared3D && !c->sharedVBBuilt) BuildSharedVBs(c);
        auto setOverlayParams = [&](float mode) {
            D3D11_MAPPED_SUBRESOURCE ms{};
            if (SUCCEEDED(c->dc->Map(c->cbMesh, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) {
                CbMesh m{}; XMStoreFloat4x4(&m.world, XMMatrixTranspose(XMMatrixIdentity())); XMStoreFloat4x4(&m.vp, vpM);
                m.cam = XMFLOAT4(eye.x, eye.y, eye.z, 1);
                m.lkey = XMFLOAT4(0.42f, 0.78f, 0.52f, 1.25f);
                m.lfill = XMFLOAT4(-0.55f, 0.18f, -0.62f, 0.55f);
                m.params = XMFLOAT4(0, 0, 0, mode);
                memcpy(ms.pData, &m, sizeof(m));
                c->dc->Unmap(c->cbMesh, 0);
            }
        };
        // 区块工具：铺全车三角网格（去重边单独 VB + 沿法线外扩，干净不糊成一团）
        if (c->tool == WT_TOOL_REGION && !c->regionHideOverlay && !c->wireframe) {
            if (c->regionGridVerts == 0) RebuildRegionGrid(c);
            if (c->regionGridVB && c->regionGridVerts > 0) {
                setOverlayParams(4.0f);
                c->dc->IASetInputLayout(c->ilMesh);
                c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_LINELIST);
                ID3D11Buffer* gvb0 = c->regionGridVB; c->dc->IASetVertexBuffers(0, 1, &gvb0, &stride, &offset);
                c->dc->IASetIndexBuffer(nullptr, DXGI_FORMAT_R32_UINT, 0);
                ID3D11Buffer* gcb0 = c->cbMesh;
                c->dc->VSSetConstantBuffers(0, 1, &gcb0); c->dc->PSSetConstantBuffers(0, 1, &gcb0);
                c->dc->VSSetShader(g_vsWire, nullptr, 0);
                c->dc->RSSetState(c->rsSolid);
                c->dc->PSSetShader(g_psWire, nullptr, 0);
                c->dc->OMSetBlendState(c->bsAlpha, nullptr, 0xFFFFFFFF);
                c->dc->OMSetDepthStencilState(c->dsOn, 0);
                c->dc->Draw(c->regionGridVerts, 0);
                c->dc->RSSetState(c->rsSolid);
                c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            }
        }
        if (c->showShared3D && c->sharedFillVB && c->sharedFillVerts > 0) {
            setOverlayParams(3.0f);
            c->dc->IASetInputLayout(c->ilMesh);
            c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            ID3D11Buffer* svb = c->sharedFillVB; c->dc->IASetVertexBuffers(0, 1, &svb, &stride, &offset);
            c->dc->IASetIndexBuffer(nullptr, DXGI_FORMAT_R32_UINT, 0);
            ID3D11Buffer* scb = c->cbMesh;
            c->dc->VSSetConstantBuffers(0, 1, &scb); c->dc->PSSetConstantBuffers(0, 1, &scb);
            c->dc->VSSetShader(g_vsWire, nullptr, 0);
            c->dc->RSSetState(c->rsSolid);
            c->dc->PSSetShader(g_psWire, nullptr, 0);
            c->dc->OMSetBlendState(c->bsAlpha, nullptr, 0xFFFFFFFF);
            c->dc->OMSetDepthStencilState(c->dsOn, 0);
            c->dc->Draw(c->sharedFillVerts, 0);
        }
        if (c->showShared3D && c->sharedWireVB && c->sharedWireVerts > 0) {
            setOverlayParams(5.0f);
            c->dc->IASetInputLayout(c->ilMesh);
            c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_LINELIST);
            ID3D11Buffer* svb2 = c->sharedWireVB; c->dc->IASetVertexBuffers(0, 1, &svb2, &stride, &offset);
            c->dc->IASetIndexBuffer(nullptr, DXGI_FORMAT_R32_UINT, 0);
            ID3D11Buffer* scb2 = c->cbMesh;
            c->dc->VSSetConstantBuffers(0, 1, &scb2); c->dc->PSSetConstantBuffers(0, 1, &scb2);
            c->dc->VSSetShader(g_vsWire, nullptr, 0);
            c->dc->RSSetState(c->rsSolid);
            c->dc->PSSetShader(g_psWire, nullptr, 0);
            c->dc->OMSetBlendState(c->bsAlpha, nullptr, 0xFFFFFFFF);
            c->dc->OMSetDepthStencilState(c->dsOn, 0);
            c->dc->Draw(c->sharedWireVerts, 0);
        }
        // 复原主通道状态
        c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        c->dc->RSSetState(c->rsSolid);
        c->dc->OMSetBlendState(c->bsOpaque, nullptr, 0xFFFFFFFF);
        ID3D11Buffer* mvb = c->vb; c->dc->IASetVertexBuffers(0, 1, &mvb, &stride, &offset);
        c->dc->IASetIndexBuffer(c->ib, DXGI_FORMAT_R32_UINT, 0);
        ID3D11Buffer* mcb = c->cbMesh; c->dc->VSSetConstantBuffers(0, 1, &mcb); c->dc->PSSetConstantBuffers(0, 1, &mcb);
        c->dc->OMSetDepthStencilState(c->dsOn, 0);
    }
    // 3D 区块选面高亮（网页版同款：0x2dffb0 半透明 0.36 填充 + 0x9dffcf 0.9 轮廓描边）
    if (c->regionVB && c->regionVerts > 0 && !c->regionHideOverlay && g_vsWire && g_psWire) {
        D3D11_MAPPED_SUBRESOURCE ms{};
        if (SUCCEEDED(c->dc->Map(c->cbMesh, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) {
            CbMesh m{}; XMStoreFloat4x4(&m.world, XMMatrixTranspose(XMMatrixIdentity())); XMStoreFloat4x4(&m.vp, vpM);
            m.cam = XMFLOAT4(eye.x, eye.y, eye.z, 1);
            m.lkey = XMFLOAT4(0.42f, 0.78f, 0.52f, 1.25f);
            m.lfill = XMFLOAT4(-0.55f, 0.18f, -0.62f, 0.55f);
            m.params = XMFLOAT4(0, 0, 0, 2);
            memcpy(ms.pData, &m, sizeof(m));
            c->dc->Unmap(c->cbMesh, 0);
        }
        c->dc->IASetInputLayout(c->ilMesh);
        c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11Buffer* rvb = c->regionVB;
        c->dc->IASetVertexBuffers(0, 1, &rvb, &stride, &offset);
        c->dc->IASetIndexBuffer(nullptr, DXGI_FORMAT_R32_UINT, 0);
        ID3D11Buffer* rcb = c->cbMesh;
        c->dc->VSSetConstantBuffers(0, 1, &rcb);
        c->dc->PSSetConstantBuffers(0, 1, &rcb);
        c->dc->VSSetShader(g_vsWire, nullptr, 0);
        c->dc->PSSetShader(g_psWire, nullptr, 0);
        c->dc->RSSetState(c->rsSolid);
        c->dc->OMSetBlendState(c->bsAlpha, nullptr, 0xFFFFFFFF);
        c->dc->OMSetDepthStencilState(c->dsOn, 0);
        c->dc->Draw(c->regionVerts, 0);
        c->dc->OMSetBlendState(c->bsOpaque, nullptr, 0xFFFFFFFF);
        c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    }
    // 区块选区轮廓线（只画选区边界 + 折角 > 22° 的棱，同网页版 EdgesGeometry(geo,22°)）
    if (c->regionEdgeVB && c->regionEdgeVerts > 0 && g_vsWire && g_psWire) {
        D3D11_MAPPED_SUBRESOURCE ms{};
        if (SUCCEEDED(c->dc->Map(c->cbMesh, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) {
            CbMesh m{}; XMStoreFloat4x4(&m.world, XMMatrixTranspose(XMMatrixIdentity())); XMStoreFloat4x4(&m.vp, vpM);
            m.cam = XMFLOAT4(eye.x, eye.y, eye.z, 1);
            m.lkey = XMFLOAT4(0.42f, 0.78f, 0.52f, 1.25f);
            m.lfill = XMFLOAT4(-0.55f, 0.18f, -0.62f, 0.55f);
            m.params = XMFLOAT4(0, 0, 0, c->regionHideOverlay ? 7.0f : 6.0f);
            memcpy(ms.pData, &m, sizeof(m));
            c->dc->Unmap(c->cbMesh, 0);
        }
        c->dc->IASetInputLayout(c->ilMesh);
        c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_LINELIST);
        ID3D11Buffer* evb = c->regionEdgeVB;
        c->dc->IASetVertexBuffers(0, 1, &evb, &stride, &offset);
        c->dc->IASetIndexBuffer(nullptr, DXGI_FORMAT_R32_UINT, 0);
        ID3D11Buffer* ecb = c->cbMesh;
        c->dc->VSSetConstantBuffers(0, 1, &ecb);
        c->dc->PSSetConstantBuffers(0, 1, &ecb);
        c->dc->VSSetShader(g_vsWire, nullptr, 0);
        c->dc->PSSetShader(g_psWire, nullptr, 0);
        c->dc->RSSetState(c->rsSolid);
        c->dc->OMSetBlendState(c->bsAlpha, nullptr, 0xFFFFFFFF);
        c->dc->OMSetDepthStencilState(c->dsOn, 0);
        c->dc->Draw(c->regionEdgeVerts, 0);
        c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        c->dc->OMSetBlendState(c->bsOpaque, nullptr, 0xFFFFFFFF);
    }
    // 贴花选框手柄（屏幕空间 2D：四角缩放圆点 + 顶部旋转圆点，同网页版 objSel3）
    DrawDecalHandles(c);
}

void RenderFrame(WtCtx* c) {
    if (!c->dev || c->W < 1 || c->H < 1) return;
    LARGE_INTEGER f, t0, t1; QueryPerformanceFrequency(&f); QueryPerformanceCounter(&t0);
    // 刷新脏贴图（桥接模式下贴图由外部注入，不做内核合成）
    if (c->hasModel && !c->bridge) for (auto& s : c->model.slots) if (s.hasDirty) FlushSlotDirty(c, s);
    XMFLOAT3 eye{}; XMMATRIX view, proj;
    GetCamera(c, eye, view, proj);
    // 拾取通道（在主通道前，输出到 pick RT）；桥接模式拾取在界面层完成，省掉这一趟
    if (!c->bridge) RenderPickPass(c, view, proj);
    // 主通道
    RenderMain(c, view, proj, eye);
    if (c->offline) {
        c->dc->ResolveSubresource(c->texResolve, 0, c->texMsaa, 0, DXGI_FORMAT_B8G8R8A8_UNORM);
    } else if (c->sc) {
        ID3D11Texture2D* bb = nullptr;
        if (SUCCEEDED(c->sc->GetBuffer(0, IID_PPV_ARGS(&bb))) && bb) {
            c->dc->ResolveSubresource(bb, 0, c->texMsaa, 0, DXGI_FORMAT_B8G8R8A8_UNORM);
            bb->Release();
        }
        c->sc->Present(1, 0);
    }
    QueryPerformanceCounter(&t1);
    double ms = (double)(t1.QuadPart - t0.QuadPart) * 1000.0 / (double)f.QuadPart;
    c->renderMs = (float)ms;
    if (c->fpsT0.QuadPart == 0) c->fpsT0 = t1;
    ++c->fpsFrames;
    double el = (double)(t1.QuadPart - c->fpsT0.QuadPart) / (double)f.QuadPart;
    if (el >= 0.5) { c->fps = (float)(c->fpsFrames / el); c->fpsFrames = 0; c->fpsT0 = t1; }
    // 解绑 RT
    ID3D11RenderTargetView* nullRtv = nullptr;
    c->dc->OMSetRenderTargets(1, &nullRtv, nullptr);
}

// ---------------- 像素拾取 ----------------
static bool PickPixel(WtCtx* c, int x, int y, float& u, float& v, int& slot) {
    if (!c->hasModel || !c->texPick || !c->texPickStaging) return false;
    if (x < 0 || y < 0 || x >= c->W || y >= c->H) return false;
    D3D11_BOX box{}; box.left = x; box.top = y; box.right = x + 1; box.bottom = y + 1; box.front = 0; box.back = 1;
    c->dc->CopySubresourceRegion(c->texPickStaging, 0, 0, 0, 0, c->texPick, 0, &box);
    D3D11_MAPPED_SUBRESOURCE ms{};
    if (FAILED(c->dc->Map(c->texPickStaging, 0, D3D11_MAP_READ, 0, &ms))) return false;
    float p[4]; memcpy(p, ms.pData, 16);
    c->dc->Unmap(c->texPickStaging, 0);
    if (p[0] < -0.5f || p[1] < -0.5f) return false;
    if (p[0] < -0.05f || p[0] > 1.05f || p[1] < -0.05f || p[1] > 1.05f) return false;
    u = std::max(0.0f, p[0]); v = std::max(0.0f, p[1]);
    u = std::min(0.99999f, u); v = std::min(0.99999f, v);
    slot = (int)std::lround(p[2]);
    if (slot < 0 || slot >= (int)c->model.slots.size()) return false;
    return true;
}

// ---------------- 交互 ----------------
static void FlushAndRender(WtCtx* c) { RenderFrame(c); }
static void UploadWireBuffer(WtCtx* c, ID3D11Buffer*& vb, const std::vector<WtVertex>& vs) {
    if (vb) { vb->Release(); vb = nullptr; }
    if (vs.empty() || !c->dev || !c->dc) return;
    D3D11_BUFFER_DESC bd{}; bd.ByteWidth = (UINT)(vs.size() * sizeof(WtVertex)); bd.Usage = D3D11_USAGE_DYNAMIC; bd.BindFlags = D3D11_BIND_VERTEX_BUFFER; bd.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
    if (SUCCEEDED(c->dev->CreateBuffer(&bd, nullptr, &vb))) {
        D3D11_MAPPED_SUBRESOURCE ms{};
        if (SUCCEEDED(c->dc->Map(vb, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) {
            memcpy(ms.pData, vs.data(), vs.size() * sizeof(WtVertex));
            c->dc->Unmap(vb, 0);
        } else { vb->Release(); vb = nullptr; }
    }
}
static WtVertex OffsetVertexTowardEye(const WtVertex& v, const XMFLOAT3& eye, float off) {
    WtVertex q = v;
    float nx = v.nx, ny = v.ny, nz = v.nz;
    float nl = sqrtf(nx * nx + ny * ny + nz * nz);
    if (nl < 1e-8f) { nx = 0; ny = 1; nz = 0; nl = 1.0f; }
    nx /= nl; ny /= nl; nz /= nl;
    if (nx * (eye.x - v.px) + ny * (eye.y - v.py) + nz * (eye.z - v.pz) < 0) { nx = -nx; ny = -ny; nz = -nz; }
    q.px += nx * off; q.py += ny * off; q.pz += nz * off;
    return q;
}
static void RebuildRegionGrid(WtCtx* c) {
    if (c->regionGridVB) { c->regionGridVB->Release(); c->regionGridVB = nullptr; }
    c->regionGridVerts = 0;
    if (!c->hasModel || !c->dev || !c->dc) return;
    WtModel& m = c->model;
    size_t ni = m.indices.size();
    if (ni < 3 || m.verts.empty()) return;
    XMFLOAT3 eye{}; XMMATRIX view, proj; GetCamera(c, eye, view, proj);
    float off = std::max(0.0015f, c->dist * 0.0018f);
    std::unordered_set<uint64_t> seen;
    seen.reserve(ni / 2);
    std::vector<WtVertex> vs;
    vs.reserve(ni * 2);
    for (size_t t = 0; t * 3 + 2 < ni; ++t) {
        uint32_t ids[3] = { m.indices[t * 3], m.indices[t * 3 + 1], m.indices[t * 3 + 2] };
        if (ids[0] >= m.verts.size() || ids[1] >= m.verts.size() || ids[2] >= m.verts.size()) continue;
        if (ids[0] == ids[1] || ids[1] == ids[2] || ids[0] == ids[2]) continue;
        for (int e = 0; e < 3; ++e) {
            uint32_t a = ids[e], b = ids[(e + 1) % 3];
            uint32_t lo = std::min(a, b), hi = std::max(a, b);
            uint64_t key = ((uint64_t)lo << 32) | (uint64_t)hi;
            if (!seen.emplace(key).second) continue; // 共用边只画一次，避免网格叠亮糊成一片
            vs.push_back(OffsetVertexTowardEye(m.verts[a], eye, off));
            vs.push_back(OffsetVertexTowardEye(m.verts[b], eye, off));
        }
    }
    if (vs.empty()) return;
    UploadWireBuffer(c, c->regionGridVB, vs);
    c->regionGridVerts = (int)vs.size();
}
static void RebuildRegionVB(WtCtx* c) {
    if (c->regionVB) { c->regionVB->Release(); c->regionVB = nullptr; }
    if (c->regionEdgeVB) { c->regionEdgeVB->Release(); c->regionEdgeVB = nullptr; }
    c->regionVerts = 0; c->regionEdgeVerts = 0;
    if (c->regionTris.empty() || !c->hasModel || !c->dev || !c->dc) return;
    std::vector<WtVertex> vs;
    vs.reserve(c->regionTris.size() * 3);
    WtModel& m = c->model;
    XMFLOAT3 eye{}; XMMATRIX view, proj; GetCamera(c, eye, view, proj);
    float off = std::max(0.002f, c->dist * 0.0024f);
    size_t nt = m.indices.size() / 3;
    std::vector<uint8_t> inReg(nt, 0);
    std::vector<int> valid;
    for (int tri : c->regionTris) {
        size_t b = (size_t)tri * 3;
        if (tri < 0 || (size_t)tri >= nt || b + 2 >= m.indices.size()) continue;
        if (inReg[tri]) continue;
        uint32_t ia = m.indices[b], ib = m.indices[b + 1], ic = m.indices[b + 2];
        if (ia >= m.verts.size() || ib >= m.verts.size() || ic >= m.verts.size()) continue;
        if (ia == ib || ib == ic || ia == ic) continue;
        inReg[tri] = 1; valid.push_back(tri);
        const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[ic];
        float e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
        float e2x = D.px - A.px, e2y = D.py - A.py, e2z = D.pz - A.pz;
        float nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
        float nl = sqrtf(nx * nx + ny * ny + nz * nz); if (nl < 1e-12f) { nx = 0; ny = 1; nz = 0; nl = 1.0f; }
        nx /= nl; ny /= nl; nz /= nl;
        float cx3 = (A.px + B.px + D.px) / 3.0f, cy3 = (A.py + B.py + D.py) / 3.0f, cz3 = (A.pz + B.pz + D.pz) / 3.0f;
        if (nx * (eye.x - cx3) + ny * (eye.y - cy3) + nz * (eye.z - cz3) < 0) { nx = -nx; ny = -ny; nz = -nz; }
        WtVertex qa = A, qb = B, qd = D;
        qa.px += nx * off; qa.py += ny * off; qa.pz += nz * off;
        qb.px += nx * off; qb.py += ny * off; qb.pz += nz * off;
        qd.px += nx * off; qd.py += ny * off; qd.pz += nz * off;
        vs.push_back(qa); vs.push_back(qb); vs.push_back(qd);
    }
    if (vs.empty()) return;
    UploadWireBuffer(c, c->regionVB, vs);
    c->regionVerts = (int)vs.size();
    // 轮廓线：选区边界边（只出现 1 次）+ 折角 > 22° 的硬边（同网页版 EdgesGeometry(geo, 22°)）
    std::unordered_map<uint64_t, std::array<int, 3>> edges; // key -> {count, tri0, tri1}
    edges.reserve(valid.size() * 3);
    for (int tri : valid) {
        size_t b = (size_t)tri * 3;
        uint32_t ids[3] = { m.indices[b], m.indices[b + 1], m.indices[b + 2] };
        for (int e = 0; e < 3; ++e) {
            uint32_t a = ids[e], c2 = ids[(e + 1) % 3];
            uint32_t lo = std::min(a, c2), hi = std::max(a, c2);
            uint64_t key = ((uint64_t)lo << 32) | (uint64_t)hi;
            auto& er = edges[key];
            if (er[0] == 0) { er[0] = 1; er[1] = tri; er[2] = -1; }
            else { er[0]++; if (er[2] < 0) er[2] = tri; }
        }
    }
    auto triNormal = [&](int t) -> XMFLOAT3 {
        size_t tb = (size_t)t * 3;
        const WtVertex& P0 = m.verts[m.indices[tb]]; const WtVertex& P1 = m.verts[m.indices[tb + 1]]; const WtVertex& P2 = m.verts[m.indices[tb + 2]];
        float ax = P1.px - P0.px, ay = P1.py - P0.py, az = P1.pz - P0.pz;
        float bx = P2.px - P0.px, by = P2.py - P0.py, bz = P2.pz - P0.pz;
        float cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
        float l = sqrtf(cx * cx + cy * cy + cz * cz); if (l < 1e-12f) return XMFLOAT3(0, 0, 0);
        return XMFLOAT3(cx / l, cy / l, cz / l);
    };
    const float cos22 = cosf(22.0f * 3.14159265f / 180.0f);
    std::vector<WtVertex> evs;
    evs.reserve(edges.size() * 2);
    for (auto& kv : edges) {
        bool keep = false;
        if (kv.second[0] == 1) keep = true;
        else if (kv.second[0] == 2 && kv.second[2] >= 0) {
            XMFLOAT3 n1 = triNormal(kv.second[1]), n2 = triNormal(kv.second[2]);
            if (n1.x * n2.x + n1.y * n2.y + n1.z * n2.z < cos22) keep = true;
        }
        if (keep) {
            uint32_t a = (uint32_t)(kv.first >> 32), b = (uint32_t)(kv.first & 0xffffffffu);
            evs.push_back(OffsetVertexTowardEye(m.verts[a], eye, off));
            evs.push_back(OffsetVertexTowardEye(m.verts[b], eye, off));
        }
    }
    UploadWireBuffer(c, c->regionEdgeVB, evs);
    c->regionEdgeVerts = (int)evs.size();
}
static void BuildRegionSelection(WtCtx* c) {
    if (!c->hasModel) { if (c->regionMode == 0) c->regionTris.clear(); RebuildRegionVB(c); return; }
    int rx0 = std::min(c->regX0, c->regX1), rx1 = std::max(c->regX0, c->regX1);
    int ry0 = std::min(c->regY0, c->regY1), ry1 = std::max(c->regY0, c->regY1);
    std::vector<int> boxTris;
    bool apply = !(rx1 - rx0 < 2 || ry1 - ry0 < 2);
    XMFLOAT3 eye{}; XMMATRIX view, proj; GetCamera(c, eye, view, proj);
    XMMATRIX vp = view * proj;
    WtModel& m = c->model;
    auto projPt = [&](float px, float py, float pz, float& sx, float& sy) -> bool {
        XMVECTOR q = XMVector4Transform(XMVectorSet(px, py, pz, 1.0f), vp);
        float w = XMVectorGetW(q);
        if (w <= 0.0001f) return false;
        sx = (XMVectorGetX(q) / w * 0.5f + 0.5f) * c->W;
        sy = (0.5f - XMVectorGetY(q) / w * 0.5f) * c->H;
        return true;
    };
    for (auto& pr : m.prims) {
        if (!apply) break;
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            int k = (pr.idxStart + i) / 3;
            uint32_t ia = m.indices[pr.idxStart + i], ib = m.indices[pr.idxStart + i + 1], id = m.indices[pr.idxStart + i + 2];
            if (ia >= m.verts.size() || ib >= m.verts.size() || id >= m.verts.size()) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[id];
            float cx3 = (A.px + B.px + D.px) / 3, cy3 = (A.py + B.py + D.py) / 3, cz3 = (A.pz + B.pz + D.pz) / 3;
            float e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
            float e2x = D.px - A.px, e2y = D.py - A.py, e2z = D.pz - A.pz;
            float nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
            if (nx * (eye.x - cx3) + ny * (eye.y - cy3) + nz * (eye.z - cz3) <= 0) continue; // 背面剔除
            float sx, sy;
            if (!projPt(cx3, cy3, cz3, sx, sy)) continue;
            if (sx >= rx0 && sx <= rx1 && sy >= ry0 && sy <= ry1) boxTris.push_back(k);
        }
    }
    if (c->regionMode == 1 && apply) {
        std::unordered_map<int, int> seen; seen.reserve(c->regionBase.size() + boxTris.size());
        c->regionTris.clear();
        for (int t : c->regionBase) if (seen.emplace(t, 1).second) c->regionTris.push_back(t);
        for (int t : boxTris) if (seen.emplace(t, 1).second) c->regionTris.push_back(t);
    } else if (c->regionMode == 2 && apply) {
        std::unordered_map<int, int> rm; rm.reserve(boxTris.size());
        for (int t : boxTris) rm[t] = 1;
        c->regionTris.clear();
        for (int t : c->regionBase) if (!rm.count(t)) c->regionTris.push_back(t);
    } else {
        c->regionTris.swap(boxTris);
    }
    RebuildRegionVB(c);
}
static bool RegionFill(WtCtx* c) {
    if (!c->hasModel || c->regionTris.empty()) return false;
    WtModel& m = c->model;
    // 同网页版 applyRegionFill：只填「当前活动槽位」里被选中的面；其他部位的面跳过（不偷切槽位）
    int si = c->activeSlotIndex;
    if (si < 0 || si >= (int)m.slots.size()) return false;
    std::unordered_map<int, uint8_t> selSet; selSet.reserve(c->regionTris.size() * 2 + 1);
    for (int t : c->regionTris) selSet[t] = 1;
    std::vector<int> tris;
    for (auto& pr : m.prims) {
        if (pr.slot != si) continue;
        int k0 = pr.idxStart / 3, k1 = (pr.idxStart + pr.idxCount) / 3;
        for (int k = k0; k < k1; ++k) if (selSet.count(k)) tris.push_back(k);
    }
    if (tris.empty()) {
        /* 点选时 PickPixel 返回的槽位与 prim.slot 偶发不一致（例如 4 面小选区点到了别的材质 prim），
           用选区三角面自身的 prim.slot 反推槽位，保证任何合法非空选区都能填充。 */
        int derived = -1;
        for (auto& pr : m.prims) {
            int k0 = pr.idxStart / 3, k1 = (pr.idxStart + pr.idxCount) / 3;
            for (int k = k0; k < k1; ++k) if (selSet.count(k)) { derived = pr.slot; break; }
            if (derived >= 0) break;
        }
        if (derived < 0 || derived >= (int)m.slots.size()) return false;
        si = derived; c->activeSlotIndex = si;
        for (auto& pr : m.prims) {
            if (pr.slot != si) continue;
            int k0 = pr.idxStart / 3, k1 = (pr.idxStart + pr.idxCount) / 3;
            for (int k = k0; k < k1; ++k) if (selSet.count(k)) tris.push_back(k);
        }
        if (tris.empty()) return false;
    }
    WtSlot& s = m.slots[si];
    if (s.active < 1) s.active = 1;
    EnsureLayerPx(s, s.active);
    BeginStroke(c);
    WtLayer& L = s.layers[s.active];
    float cr = c->color[0], cg = c->color[1], cb = c->color[2];
    float fa = std::max(0.02f, std::min(1.0f, c->brushOp)); // 填充用当前不透明度（同网页版 max(0.02)）
    int total = 0;
    const float W = (float)s.W, H = (float)s.H;
    for (int tri : tris) {
        size_t b = (size_t)tri * 3;
        if (b + 2 >= m.indices.size()) continue;
        const WtVertex& A = m.verts[m.indices[b]]; const WtVertex& B = m.verts[m.indices[b + 1]]; const WtVertex& D = m.verts[m.indices[b + 2]];
        /* 同网页版 fillRegionSelection：按这个面实际盖到的整数 tile 平移着栅格化（-8..8）。
           以前直接用原始 UV：跨 UV 接缝/UV 落在 [0,1] 之外的面被裁到画布外，整块漏填。 */
        float u0 = std::min(A.u, std::min(B.u, D.u)), u1 = std::max(A.u, std::max(B.u, D.u));
        float v0 = std::min(A.v, std::min(B.v, D.v)), v1 = std::max(A.v, std::max(B.v, D.v));
        int ou0 = std::max(-8, (int)floorf(u0)), ou1 = std::min(8, (int)ceilf(u1));
        int ov0 = std::max(-8, (int)floorf(v0)), ov1 = std::min(8, (int)ceilf(v1));
        bool any = false;
        for (int ou = ou0; ou <= ou1; ++ou) {
            for (int ov = ov0; ov <= ov1; ++ov) {
                float x0 = (A.u - ou) * W, y0 = (A.v - ov) * H, x1 = (B.u - ou) * W, y1 = (B.v - ov) * H, x2 = (D.u - ou) * W, y2 = (D.v - ov) * H;
                float mnx = std::min(x0, std::min(x1, x2)), mxx = std::max(x0, std::max(x1, x2));
                float mny = std::min(y0, std::min(y1, y2)), mxy = std::max(y0, std::max(y1, y2));
                if (mxx <= 0 || mnx >= W || mxy <= 0 || mny >= H) continue; // 整块落在画布外
                int bx0 = std::max(0, (int)floorf(mnx)), bx1 = std::min(s.W - 1, (int)ceilf(mxx));
                int by0 = std::max(0, (int)floorf(mny)), by1 = std::min(s.H - 1, (int)ceilf(mxy));
                float den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2);
                if (fabsf(den) < 1e-9f) continue;
                any = true;
                for (int y = by0; y <= by1; ++y) {
                    float py = y + 0.5f;
                    for (int x = bx0; x <= bx1; ++x) {
                        float px = x + 0.5f;
                        float w0 = ((y1 - y2) * (px - x2) + (x2 - x1) * (py - y2)) / den;
                        float w1 = ((y2 - y0) * (px - x2) + (x0 - x2) * (py - y2)) / den;
                        float w2 = 1.0f - w0 - w1;
                        if (w0 < -0.002f || w1 < -0.002f || w2 < -0.002f) continue;
                        size_t pixi = (size_t)y * s.W + x;
                        if (!s.sel.empty() && pixi < s.sel.size() && s.sel[pixi] == 0) continue;
                        // 区块填充只认用户选中的面，不再受「只画独占区」过滤（同网页版）
                        uint8_t* p = &L.px[pixi * 4];
                        if (L.alphaLock) {
                            if (p[3] == 0) continue;
                            /* 锁透明 = 网页画布 source-atop：outRGB = src*fa + dst*(1-fa)，alpha 保持原值 */
                            float nr = cr * fa + (p[2] / 255.f) * (1.f - fa);
                            float ng = cg * fa + (p[1] / 255.f) * (1.f - fa);
                            float nb = cb * fa + (p[0] / 255.f) * (1.f - fa);
                            p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
                            p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
                            p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
                        } else {
                            float oldA = p[3] / 255.f; float newA = fa + oldA * (1.f - fa);
                            float nr = (cr * fa + (p[2] / 255.f) * oldA * (1.f - fa)) / newA;
                            float ng = (cg * fa + (p[1] / 255.f) * oldA * (1.f - fa)) / newA;
                            float nb = (cb * fa + (p[0] / 255.f) * oldA * (1.f - fa)) / newA;
                            p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
                            p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
                            p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
                            p[3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, newA)) * 255.f);
                        }
                        L.painted = true;
                        MarkSlotDirty(s, x, y, x + 1, y + 1);
                        if (c->strokeActive) {
                            if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdX1 = x + 1; c->sdY1 = y + 1; c->sdHas = true; }
                            else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
                        }
                    }
                }
            }
        }
        if (any) ++total;
    }
    EndStroke(c);
    // 同网页版：填充后保留选区；暂时隐藏全车网格和绿色高亮，只留调淡的选区轮廓，方便看落色；下次改选区再恢复
    if (total > 0) c->regionHideOverlay = true;
    return total > 0;
}
// ---------------- 连续曲面片 / 点选区块（M）/ 连通填充（K）/ 屏幕平面连续笔刷 ----------------
static inline XMFLOAT3 TriNormalOf(const WtVertex& A, const WtVertex& B, const WtVertex& D, float& area2) {
    float e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
    float e2x = D.px - A.px, e2y = D.py - A.py, e2z = D.pz - A.pz;
    float nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
    float l = sqrtf(nx * nx + ny * ny + nz * nz);
    area2 = l;
    if (l < 1e-12f) return XMFLOAT3(0, 0, 0);
    return XMFLOAT3(nx / l, ny / l, nz / l);
}
static bool FindFaceAtUV(WtCtx* c, int slot, float u, float v, int& outK) {
    WtModel& m = c->model;
    size_t nv = m.verts.size(); size_t nt = m.indices.size() / 3;
    float best = -1e9f; int bestK = -1;
    XMFLOAT3 eye{}; XMMATRIX view, proj; GetCamera(c, eye, view, proj);
    for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi];
        if (pr.slot != slot) continue;
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            int k = (pr.idxStart + i) / 3;
            if (k < 0 || (size_t)k >= nt) continue;
            uint32_t ia = m.indices[(size_t)pr.idxStart + i], ib = m.indices[(size_t)pr.idxStart + i + 1], id = m.indices[(size_t)pr.idxStart + i + 2];
            if (ia >= nv || ib >= nv || id >= nv) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[id];
            float fu[3] = { A.u, B.u, D.u }, fv[3] = { A.v, B.v, D.v };
            bool inside = UvInTri(u, v, fu, fv);
            if (!inside) {
                float minU = std::min(fu[0], std::min(fu[1], fu[2])), maxU = std::max(fu[0], std::max(fu[1], fu[2]));
                float minV = std::min(fv[0], std::min(fv[1], fv[2])), maxV = std::max(fv[0], std::max(fv[1], fv[2]));
                if (minU < 1e-4f || maxU > 0.9999f || minV < 1e-4f || maxV > 0.9999f) {
                    for (int ku = -1; ku <= 1 && !inside; ++ku) for (int kv = -1; kv <= 1 && !inside; ++kv)
                        if (UvInTri(u + ku, v + kv, fu, fv)) inside = true;
                }
            }
            if (!inside) continue;
            float a2; XMFLOAT3 n = TriNormalOf(A, B, D, a2);
            if (a2 < 1e-12f) continue;
            float mx = (A.px + B.px + D.px) / 3.0f - eye.x, my = (A.py + B.py + D.py) / 3.0f - eye.y, mz = (A.pz + B.pz + D.pz) / 3.0f - eye.z;
            float ml = sqrtf(mx * mx + my * my + mz * mz); if (ml < 1e-9f) ml = 1.0f;
            float facing = -(n.x * mx + n.y * my + n.z * mz) / ml;
            if (facing > best) { best = facing; bestK = k; }
        }
    }
    if (bestK < 0) return false;
    outK = bestK; return true;
}
// 连续曲面片：同一 prim（同网格同材质）+ 共边相邻 + 与种子面法线夹角 ≤ 78°；skipShared=跳过共用面
// v23 对齐网页版 surfaceRegionFaces：
//  · 共边按「顶点位置量化 1e-4」判等，不再按顶点索引 —— 否则 UV 缝/法线缝把同一块装甲切断；
//  · 法线比较取 |dot|（网页 Math.abs(dot)），正反贴合的面也能连成一片；
//  · 上限 30000 面（网页 REGION_MAX=30000）。
static void CollectContinuousIsland(WtCtx* c, int seedK, bool skipShared, std::vector<int>& outTris) {
    outTris.clear();
    WtModel& m = c->model;
    if (!m.sharedBuilt) BuildSharedInfo(m);
    size_t nt = m.indices.size() / 3, nv = m.verts.size();
    if (seedK < 0 || (size_t)seedK >= nt) return;
    if (skipShared && seedK < (int)m.triShared.size() && m.triShared[seedK]) return;
    std::vector<int> triPrim(nt, -1);
    for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi];
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            int k = (pr.idxStart + i) / 3;
            if (k >= 0 && (size_t)k < nt) triPrim[k] = pi;
        }
    }
    if (triPrim[seedK] < 0) return;
    struct PosKey { int32_t x, y, z; bool operator==(const PosKey& o) const { return x == o.x && y == o.y && z == o.z; } };
    struct PosKeyHash {
        size_t operator()(const PosKey& k) const {
            uint64_t h = (uint64_t)(uint32_t)k.x * 73856093ull ^ (uint64_t)(uint32_t)k.y * 19349663ull ^ (uint64_t)(uint32_t)k.z * 83492791ull;
            h ^= h >> 33; h *= 0xff51afd7ed558ccdull; h ^= h >> 33;
            return (size_t)h;
        }
    };
    std::unordered_map<PosKey, int, PosKeyHash> posMap;
    posMap.reserve(nv * 2 + 16);
    std::vector<int> posId(nv, -1);
    auto pidOf = [&](uint32_t vi) -> int {
        if (posId[vi] >= 0) return posId[vi];
        const WtVertex& v = m.verts[vi];
        PosKey pk{ (int32_t)llround(v.px * 10000.0f), (int32_t)llround(v.py * 10000.0f), (int32_t)llround(v.pz * 10000.0f) };
        auto it = posMap.find(pk);
        int id = (it == posMap.end()) ? (int)posMap.size() : it->second;
        if (it == posMap.end()) posMap.emplace(pk, id);
        posId[vi] = id; return id;
    };
    int seedPrim = triPrim[seedK];
    std::unordered_map<uint64_t, std::vector<int>> edgeMap;
    edgeMap.reserve(nt * 2 + 16);
    std::vector<uint32_t> va(nt, 0), vb(nt, 0), vc(nt, 0);
    for (size_t k = 0; k < nt; ++k) {
        if (triPrim[k] != seedPrim) continue; // 同 lkey 才参与共边扩展（网页 candidates 也只留同 lkey）
        size_t b = k * 3;
        if (b + 2 >= m.indices.size()) { triPrim[k] = -1; continue; }
        uint32_t ia = m.indices[b], ib = m.indices[b + 1], id = m.indices[b + 2];
        if (ia >= nv || ib >= nv || id >= nv) { triPrim[k] = -1; continue; }
        va[k] = ia; vb[k] = ib; vc[k] = id;
        int p3[3] = { pidOf(ia), pidOf(ib), pidOf(id) };
        for (int e = 0; e < 3; ++e) {
            uint64_t x = (uint64_t)(uint32_t)p3[e], y = (uint64_t)(uint32_t)p3[(e + 1) % 3];
            uint64_t key = (std::min(x, y) << 32) | std::max(x, y);
            edgeMap[key].push_back((int)k);
        }
    }
    if (triPrim[seedK] < 0) return;
    float sa2; XMFLOAT3 sn = TriNormalOf(m.verts[va[seedK]], m.verts[vb[seedK]], m.verts[vc[seedK]], sa2);
    if (sa2 < 1e-12f) return;
    const float COS78 = 0.20791169f;
    const size_t MAX_FACES = 30000; // 网页 REGION_MAX
    std::vector<uint8_t> vis(nt, 0);
    outTris.push_back(seedK); vis[seedK] = 1;
    for (size_t qi = 0; qi < outTris.size(); ++qi) {
        if (outTris.size() > MAX_FACES) break;
        int k = outTris[qi];
        uint32_t v3[3] = { va[k], vb[k], vc[k] };
        int p3[3] = { pidOf(v3[0]), pidOf(v3[1]), pidOf(v3[2]) };
        for (int e = 0; e < 3; ++e) {
            uint64_t x = (uint64_t)(uint32_t)p3[e], y = (uint64_t)(uint32_t)p3[(e + 1) % 3];
            uint64_t key = (std::min(x, y) << 32) | std::max(x, y);
            auto it = edgeMap.find(key);
            if (it == edgeMap.end()) continue;
            for (int j : it->second) {
                if (j == k || vis[j] || triPrim[j] != seedPrim) continue;
                if (skipShared && j < (int)m.triShared.size() && m.triShared[j]) continue;
                float a2; XMFLOAT3 jn = TriNormalOf(m.verts[va[j]], m.verts[vb[j]], m.verts[vc[j]], a2);
                if (a2 < 1e-12f) continue;
                if (fabsf(jn.x * sn.x + jn.y * sn.y + jn.z * sn.z) < COS78) continue;
                vis[j] = 1; outTris.push_back(j);
            }
        }
    }
}
static int RegionClickSelect(WtCtx* c, int x, int y, int mode) {
    if (!c->hasModel) return 0;
    float u, v; int slot;
    if (!PickPixel(c, x, y, u, v, slot)) return (int)c->regionTris.size();
    int seedK = -1;
    if (!FindFaceAtUV(c, slot, u, v, seedK)) return (int)c->regionTris.size();
    c->activeSlotIndex = slot;
    std::vector<int> island;
    /* 同网页版 selectRegionAt：选面不受「只画独占区」过滤（共用面也选进来，提示含 N 个共用面），
       只画独占区只约束落笔/泛洪填充。以前把 sharedPaint 传给这里，71% 是共用面的装甲点上去整块选不出来。 */
    CollectContinuousIsland(c, seedK, false, island);
    if (island.empty()) return (int)c->regionTris.size();
    std::vector<int> res;
    if (mode == 1) {
        res = c->regionTris;
        for (int k : island) if (std::find(res.begin(), res.end(), k) == res.end()) res.push_back(k);
    } else if (mode == 2) {
        std::sort(island.begin(), island.end());
        for (int k : c->regionTris) if (!std::binary_search(island.begin(), island.end(), k)) res.push_back(k);
    } else res = island;
    std::sort(res.begin(), res.end());
    res.erase(std::unique(res.begin(), res.end()), res.end());
    c->regionTris = res;
    RebuildRegionVB(c);
    WtLog(L"region click (%d,%d) seed=%d island=%d total=%d mode=%d", x, y, seedK, (int)island.size(), (int)c->regionTris.size(), mode);
    return (int)c->regionTris.size();
}
static int FloodFillUV(WtCtx* c, int slot, float u, float v, float tol) {
    if (!c->hasModel || slot < 0 || slot >= (int)c->model.slots.size()) return 0;
    int seedK = -1;
    if (!FindFaceAtUV(c, slot, u, v, seedK)) return 0;
    WtModel& m = c->model; WtSlot& s = m.slots[slot];
    int W = s.W, H = s.H;
    if (W < 1 || H < 1) return 0;
    std::vector<int> island;
    CollectContinuousIsland(c, seedK, !c->sharedPaint, island);
    if (island.empty()) return 0;
    size_t nv = m.verts.size();
    std::vector<uint8_t> mask((size_t)W * H, 0);
    for (int k : island) {
        if (k < 0 || (size_t)k * 3 + 2 >= m.indices.size()) continue;
        uint32_t ia = m.indices[(size_t)k * 3], ib = m.indices[(size_t)k * 3 + 1], id = m.indices[(size_t)k * 3 + 2];
        if (ia >= nv || ib >= nv || id >= nv) continue;
        const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[id];
        WtFaceInfo f{}; f.u[0] = A.u; f.v[0] = A.v; f.u[1] = B.u; f.v[1] = B.v; f.u[2] = D.u; f.v[2] = D.v;
        RasterFaceTexels(f, W, H, [&](int idx) { mask[(size_t)idx] = 1; });
    }
    c->activeSlotIndex = slot;
    if (s.active < 1) s.active = 1;
    int li = s.active;
    int sx = std::max(0, std::min(W - 1, (int)lroundf(u * W))), sy = std::max(0, std::min(H - 1, (int)lroundf(v * H)));
    if (!mask[(size_t)sy * W + sx]) {
        bool found = false;
        for (int r = 1; r <= 10 && !found; ++r) {
            for (int dy = -r; dy <= r && !found; ++dy) for (int dx = -r; dx <= r; ++dx) {
                if (std::abs(dx) != r && std::abs(dy) != r) continue;
                int nx = sx + dx, ny = sy + dy;
                if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                if (mask[(size_t)ny * W + nx]) { sx = nx; sy = ny; found = true; break; }
            }
        }
        if (!found) return 0;
    }
    EnsureLayerPx(s, li);
    WtLayer& L = s.layers[li];
    auto allowed = [&](size_t idx) -> bool {
        if (!mask[idx]) return false;
        if (!s.sel.empty() && idx < s.sel.size() && s.sel[idx] == 0) return false;
        if (!c->sharedPaint && idx < s.exclMask.size() && !s.exclMask[idx]) return false;
        if (L.alphaLock && L.px[idx * 4 + 3] == 0) return false;
        return true;
    };
    size_t seedIdx = (size_t)sy * W + sx;
    if (!allowed(seedIdx)) return 0;
    /* v23 对齐网页版 floodFillAt：
       · 比色对象是「活动图层」的 RGBA（不是合成结果），透明层上从透明区域泛洪；
       · 颜色容差包含 alpha，网页固定 tol=18/255；
       · 填色 alpha = 当前不透明度（不再是硬 255）；已经是这个颜色直接返回 0；
       · 泛洪后给紧邻已填像素、落在同一曲面片内的 1px 边界补一圈（消除抗锯齿交界缝）。 */
    const uint8_t* sp0 = &L.px[seedIdx * 4];
    float sr = sp0[0], sg = sp0[1], sb = sp0[2], sa = sp0[3];
    float thr = std::max(1.0f, std::max(0.0f, std::min(1.0f, tol)) * 255.0f);
    uint8_t cr = (uint8_t)std::lround(std::max(0.f, std::min(1.f, c->color[2])) * 255.f);
    uint8_t cg = (uint8_t)std::lround(std::max(0.f, std::min(1.f, c->color[1])) * 255.f);
    uint8_t cb = (uint8_t)std::lround(std::max(0.f, std::min(1.f, c->color[0])) * 255.f);
    uint8_t fa = (uint8_t)std::lround(std::max(0.02f, std::min(1.f, c->brushOp)) * 255.f);
    if (fabsf(sr - cr) < 2 && fabsf(sg - cg) < 2 && fabsf(sb - cb) < 2 && fabsf(sa - fa) < 2) return 0;
    auto matchPx = [&](size_t idx) -> bool {
        const uint8_t* q = &L.px[idx * 4];
        return fabsf((float)q[0] - sr) <= thr && fabsf((float)q[1] - sg) <= thr &&
               fabsf((float)q[2] - sb) <= thr && fabsf((float)q[3] - sa) <= thr;
    };
    BeginStroke(c);
    L = s.layers[li];
    std::vector<uint8_t> vis((size_t)W * H, 0), filled((size_t)W * H, 0);
    std::vector<int> stack; stack.reserve(2048);
    stack.push_back((int)seedIdx); vis[seedIdx] = 1;
    int count = 0, minx = sx, maxx = sx, miny = sy, maxy = sy;
    while (!stack.empty()) {
        int idx = stack.back(); stack.pop_back();
        if (!matchPx((size_t)idx)) continue;
        uint8_t* p = &L.px[(size_t)idx * 4];
        p[0] = cb; p[1] = cg; p[2] = cr; p[3] = fa;
        filled[(size_t)idx] = 1;
        ++count;
        int x = idx % W, y = idx / W;
        if (x < minx) minx = x; if (x > maxx) maxx = x; if (y < miny) miny = y; if (y > maxy) maxy = y;
        const int nxs[4] = { x - 1, x + 1, x, x }; const int nys[4] = { y, y, y - 1, y + 1 };
        for (int n = 0; n < 4; ++n) {
            int nx = nxs[n], ny = nys[n];
            if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
            size_t ni = (size_t)ny * W + nx;
            if (vis[ni] || !allowed(ni)) continue;
            vis[ni] = 1;
            stack.push_back((int)ni);
        }
    }
    if (!count) { EndStroke(c); return 0; }
    /* 交界 1px 补边：紧邻已填像素、在同一曲面片掩码内的像素再补一圈（对应网页 floodFillAt 的 add 段） */
    {
        int rx0 = std::max(0, minx - 1), rx1 = std::min(W - 1, maxx + 1);
        int ry0 = std::max(0, miny - 1), ry1 = std::min(H - 1, maxy + 1);
        std::vector<int> add;
        for (int y = ry0; y <= ry1; ++y) {
            for (int x = rx0; x <= rx1; ++x) {
                size_t idx = (size_t)y * W + x;
                if (filled[idx] || !allowed(idx)) continue;
                if (x > 0 && filled[idx - 1]) { add.push_back((int)idx); continue; }
                if (x + 1 < W && filled[idx + 1]) { add.push_back((int)idx); continue; }
                if (y > 0 && filled[idx - W]) { add.push_back((int)idx); continue; }
                if (y + 1 < H && filled[idx + W]) { add.push_back((int)idx); continue; }
            }
        }
        for (int idx : add) {
            size_t ii = (size_t)idx;
            if (filled[ii]) continue;
            uint8_t* p = &L.px[ii * 4];
            p[0] = cb; p[1] = cg; p[2] = cr; p[3] = fa;
            filled[ii] = 1;
            ++count;
            int x = idx % W, y = idx / W;
            if (x < minx) minx = x; if (x > maxx) maxx = x; if (y < miny) miny = y; if (y > maxy) maxy = y;
        }
    }
    L.painted = true;
    MarkSlotDirty(s, minx, miny, maxx + 1, maxy + 1);
    if (c->strokeActive) {
        if (!c->sdHas) { c->sdX0 = minx; c->sdY0 = miny; c->sdX1 = maxx + 1; c->sdY1 = maxy + 1; c->sdHas = true; }
        else { c->sdX0 = std::min(c->sdX0, minx); c->sdY0 = std::min(c->sdY0, miny); c->sdX1 = std::max(c->sdX1, maxx + 1); c->sdY1 = std::max(c->sdY1, maxy + 1); }
    }
    EndStroke(c);
    WtLog(L"flood fill slot=%d seed=(%d,%d) islandTris=%d filled=%d", slot, sx, sy, (int)island.size(), count);
    return count;
}
// 屏幕平面连续笔刷：沿屏幕移动轨迹逐像素拾取 UV（跨 UV 接缝/跨槽位都连续），进入不同槽位自动切槽
static void ContinuousScreenStroke(WtCtx* c, int x, int y) {
    int x0 = c->contPrevX, y0 = c->contPrevY;
    int dx = x - x0, dy = y - y0;
    float len = sqrtf((float)(dx * dx + dy * dy));
    int steps = std::max(1, (int)ceilf(len / 1.5f));
    bool eraser = (c->tool == WT_TOOL_ERASER);
    for (int i = 1; i <= steps; ++i) {
        int sx = x0 + (int)lroundf((float)dx * (float)i / (float)steps), sy = y0 + (int)lroundf((float)dy * (float)i / (float)steps);
        float u, v; int slot;
        if (!PickPixel(c, sx, sy, u, v, slot)) continue;
        if (!c->strokeActive || c->activeSlotIndex != slot) {
            if (c->strokeActive) EndStroke(c);
            c->activeSlotIndex = slot;
            BeginStroke(c);
        }
        WtSlot& s = c->model.slots[c->strokeSlot];
        if (c->strokeLayer < 1 || c->strokeLayer >= (int)s.layers.size()) continue;
        WtLayer& L = s.layers[c->strokeLayer];
        float rad = std::max(1.0f, c->brushSize * 0.5f);
        float effOp = c->brushOp;
        if (c->penPressureOn) {
            float p = std::max(0.0f, std::min(1.0f, c->penPressure));
            float f = p;
            if (c->penCurve == 1) f = p * p * (3.0f - 2.0f * p);
            else if (c->penCurve == 2) f = std::max(0.0f, std::min(1.0f, p * 1.6f));
            float mn = std::max(0.0f, std::min(1.0f, c->penMinPct * 0.01f));
            rad = std::max(0.8f, rad * (mn + (1.0f - mn) * f));
            if (c->penAlphaOn) effOp *= 0.15f + 0.85f * f;
        }
        float px = u * s.W, py = v * s.H;
        if (c->tool == WT_TOOL_BRUSH && c->brushShape == 4 && c->decalW > 0 && c->decalH > 0) StampTipColor(c, s, L, px, py, rad * 2.0f, effOp);
        else StampDisk(c, s, L, px, py, rad, c->brushHard, std::max(0.05f, effOp * 0.55f), eraser);
        FlushSlotDirty(c, s);
    }
    c->contPrevX = x; c->contPrevY = y;
    FlushAndRender(c);
}
// 精确拾取：屏幕点 → 视角射线 → 最近三角形（不走“优先大面”的画笔拾取，也不做背面剔除之外的过滤）
static bool PickFaceExact(WtCtx* c, int x, int y, int& outTri) {
    if (!c->hasModel) return false;
    XMFLOAT3 eye{}; XMMATRIX view, proj; GetCamera(c, eye, view, proj);
    XMMATRIX vp = view * proj;
    XMMATRIX inv = XMMatrixInverse(nullptr, vp);
    float ndcX = ((x + 0.5f) / (float)std::max(1, c->W)) * 2.0f - 1.0f;
    float ndcY = 1.0f - ((y + 0.5f) / (float)std::max(1, c->H)) * 2.0f;
    XMVECTOR pN = XMVector4Transform(XMVectorSet(ndcX, ndcY, 0.0f, 1.0f), inv);
    XMVECTOR pF = XMVector4Transform(XMVectorSet(ndcX, ndcY, 1.0f, 1.0f), inv);
    float wN = XMVectorGetW(pN), wF = XMVectorGetW(pF);
    if (fabsf(wN) < 1e-8f || fabsf(wF) < 1e-8f) return false;
    pN /= wN; pF /= wF;
    XMFLOAT3 pn{}, pf{}; XMStoreFloat3(&pn, pN); XMStoreFloat3(&pf, pF);
    float dx = pf.x - pn.x, dy = pf.y - pn.y, dz = pf.z - pn.z;
    float dl = sqrtf(dx * dx + dy * dy + dz * dz);
    if (dl < 1e-9f) return false;
    dx /= dl; dy /= dl; dz /= dl;
    const float ox = pn.x, oy = pn.y, oz = pn.z;
    WtModel& m = c->model;
    float bestT = 1e30f; int bestTri = -1;
    for (auto& pr : m.prims) {
        if (pr.slot < 0 || pr.slot >= (int)m.slots.size()) continue;
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            size_t b = (size_t)(pr.idxStart + i);
            if (b + 2 >= m.indices.size()) break;
            uint32_t ia = m.indices[b], ib = m.indices[b + 1], ic = m.indices[b + 2];
            if (ia >= m.verts.size() || ib >= m.verts.size() || ic >= m.verts.size()) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& C = m.verts[ic];
            float e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
            float e2x = C.px - A.px, e2y = C.py - A.py, e2z = C.pz - A.pz;
            float hx = dy * e2z - dz * e2y, hy = dz * e2x - dx * e2z, hz = dx * e2y - dy * e2x;
            float a = e1x * hx + e1y * hy + e1z * hz;
            if (fabsf(a) < 1e-12f) continue;
            float f = 1.0f / a;
            float sx = ox - A.px, sy = oy - A.py, sz = oz - A.pz;
            float u = f * (sx * hx + sy * hy + sz * hz);
            if (u < -0.0002f || u > 1.0002f) continue;
            float qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
            float v = f * (dx * qx + dy * qy + dz * qz);
            if (v < -0.0002f || u + v > 1.0002f) continue;
            float t = f * (e2x * qx + e2y * qy + e2z * qz);
            if (t > 1e-5f && t < bestT) { bestT = t; bestTri = (pr.idxStart + i) / 3; }
        }
    }
    outTri = bestTri;
    return bestTri >= 0;
}
// 区块拖划选面：命中哪个三角面就只选/取消哪个面（同网页版 region 工具，不再整块连续面、不再框选）
static void RegionPaintAtPixel(WtCtx* c, int x, int y) {
    int tri = -1;
    if (!PickFaceExact(c, x, y, tri)) return;
    auto it = std::find(c->regionTris.begin(), c->regionTris.end(), tri);
    if (c->regionMode == 2) {
        if (it != c->regionTris.end()) c->regionTris.erase(it);
    } else {
        if (it == c->regionTris.end()) c->regionTris.push_back(tri);
    }
}

// ---------------- 贴花选框手柄（v18，对齐网页版 objSel3：四角缩放手柄 + 顶部旋转圆点） ----------------
struct DecalOverlayGeom {
    bool valid = false;
    float qx[4] = {0,0,0,0}, qy[4] = {0,0,0,0}; // nw, ne, se, sw
    float cx = 0, cy = 0;                       // 选框中心
    float kx = 0, ky = 0;                       // 旋转圆点
};
static bool PointInTri2D(float px, float py, float ax, float ay, float bx, float by, float cxx, float cyy) {
    float d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by);
    float d2 = (px - cxx) * (by - cyy) - (bx - cxx) * (py - cyy);
    float d3 = (px - ax) * (cyy - ay) - (cxx - ax) * (py - ay);
    bool neg = (d1 < 0) || (d2 < 0) || (d3 < 0);
    bool pos = (d1 > 0) || (d2 > 0) || (d3 > 0);
    return !(neg && pos);
}
static bool FindSelPlace(WtCtx* c, WtSlot*& outSlot, WtDecalPlace*& outPl) {
    outSlot = nullptr; outPl = nullptr;
    if (!c->hasModel || c->selPlace < 0 || c->selPlaceSlot < 0 || c->selPlaceSlot >= (int)c->model.slots.size()) return false;
    WtSlot& s = c->model.slots[c->selPlaceSlot];
    if (c->selPlace >= (int)s.decals.size()) return false;
    outSlot = &s; outPl = &s.decals[c->selPlace];
    return true;
}
static bool ComputeDecalOverlay(WtCtx* c, DecalOverlayGeom& o) {
    o.valid = false;
    if (!c->hasModel || c->tool != WT_TOOL_SELECT) return false;
    WtSlot* sp = nullptr; WtDecalPlace* pp = nullptr;
    if (!FindSelPlace(c, sp, pp)) return false;
    WtSlot& s = *sp; const WtDecalPlace& pl = *pp;
    if (pl.hidden || pl.layer < 0 || pl.layer >= (int)s.layers.size() || !s.layers[pl.layer].visible) return false;
    WtModel& m = c->model;
    int tk = -1;
    if (!FindFaceAtUV(c, c->selPlaceSlot, pl.cx / (float)s.W, pl.cy / (float)s.H, tk)) return false;
    size_t nv = m.verts.size(), ni = m.indices.size();
    if (tk < 0 || (size_t)tk * 3 + 2 >= ni) return false;
    uint32_t ia = m.indices[(size_t)tk * 3], ib = m.indices[(size_t)tk * 3 + 1], id = m.indices[(size_t)tk * 3 + 2];
    if (ia >= nv || ib >= nv || id >= nv) return false;
    const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[id];
    float u0 = A.u * s.W, v0 = A.v * s.H, u1 = B.u * s.W, v1 = B.v * s.H, u2 = D.u * s.W, v2 = D.v * s.H;
    float e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
    float e2x = D.px - A.px, e2y = D.py - A.py, e2z = D.pz - A.pz;
    float du1 = u1 - u0, dv1 = v1 - v0, du2 = u2 - u0, dv2 = v2 - v0;
    float det = du1 * dv2 - du2 * dv1;
    XMFLOAT3 Tu{}, Tv{}, Pc{};
    if (fabsf(det) > 1e-4f) {
        Tu.x = (e1x * dv2 - e2x * dv1) / det; Tu.y = (e1y * dv2 - e2y * dv1) / det; Tu.z = (e1z * dv2 - e2z * dv1) / det;
        Tv.x = (-e1x * du2 + e2x * du1) / det; Tv.y = (-e1y * du2 + e2y * du1) / det; Tv.z = (-e1z * du2 + e2z * du1) / det;
        float dx = pl.cx - u0, dy = pl.cy - v0;
        float al = (dx * dv2 - du2 * dy) / det;
        float be = (du1 * dy - dx * dv1) / det;
        al = std::max(0.0f, std::min(1.0f, al)); be = std::max(0.0f, std::min(1.0f, be));
        if (al + be > 1.0f) { float k = 1.0f / (al + be); al *= k; be *= k; }
        Pc.x = A.px + e1x * al + e2x * be; Pc.y = A.py + e1y * al + e2y * be; Pc.z = A.pz + e1z * al + e2z * be;
    } else {
        // UV 退化面兜底：用面内正交基，按世界边长估算每 texel 世界尺寸
        float nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
        float nl = sqrtf(nx * nx + ny * ny + nz * nz); if (nl < 1e-8f) return false;
        nx /= nl; ny /= nl; nz /= nl;
        float xl = sqrtf(e1x * e1x + e1y * e1y + e1z * e1z);
        XMFLOAT3 ax{ e1x / (xl + 1e-6f), e1y / (xl + 1e-6f), e1z / (xl + 1e-6f) };
        float dn = ax.x * nx + ax.y * ny + ax.z * nz; ax.x -= nx * dn; ax.y -= ny * dn; ax.z -= nz * dn;
        float al2 = sqrtf(ax.x * ax.x + ax.y * ax.y + ax.z * ax.z); if (al2 < 1e-6f) { ax = { 1, 0, 0 }; } else { ax.x /= al2; ax.y /= al2; ax.z /= al2; }
        XMFLOAT3 ay{ ny * ax.z - nz * ax.y, nz * ax.x - nx * ax.z, nx * ax.y - ny * ax.x };
        float uvLen = std::max(1.0f, sqrtf(std::max(0.0f, du1 * du1 + dv1 * dv1)));
        float sPerTex = xl / uvLen;
        Tu = { ax.x * sPerTex, ax.y * sPerTex, ax.z * sPerTex };
        Tv = { ay.x * sPerTex, ay.y * sPerTex, ay.z * sPerTex };
        Pc = { (A.px + B.px + D.px) / 3.0f, (A.py + B.py + D.py) / 3.0f, (A.pz + B.pz + D.pz) / 3.0f };
    }
    float sc = std::max(2.0f, pl.widthPx) / (float)std::max(1, pl.iw);
    float hw = 0.5f * pl.iw * sc, hh = 0.5f * pl.ih * sc;
    float rcs = cosf(pl.rotRad), rsn = sinf(pl.rotRad);
    XMFLOAT3 eye{}; XMMATRIX view, proj; GetCamera(c, eye, view, proj);
    XMMATRIX vp = view * proj;
    auto project = [&](float wx, float wy, float wz, float& sx, float& sy) -> bool {
        XMVECTOR q = XMVector4Transform(XMVectorSet(wx, wy, wz, 1.0f), vp);
        float w = XMVectorGetW(q); if (w <= 0.0001f) return false;
        sx = (XMVectorGetX(q) / w * 0.5f + 0.5f) * c->W;
        sy = (0.5f - XMVectorGetY(q) / w * 0.5f) * c->H;
        return true;
    };
    const float lxs[4] = { -hw, hw, hw, -hw };
    const float lys[4] = { -hh, -hh, hh, hh };
    for (int i = 0; i < 4; ++i) {
        // 贴图局部坐标 -> 贴图偏移 -> 三角面仿射到世界
        float dtu = lxs[i] * rcs - lys[i] * rsn;
        float dtv = lxs[i] * rsn + lys[i] * rcs;
        float wx = Pc.x + dtu * Tu.x + dtv * Tv.x;
        float wy = Pc.y + dtu * Tu.y + dtv * Tv.y;
        float wz = Pc.z + dtu * Tu.z + dtv * Tv.z;
        if (!project(wx, wy, wz, o.qx[i], o.qy[i])) return false;
    }
    if (!project(Pc.x, Pc.y, Pc.z, o.cx, o.cy)) return false;
    float mx = (o.qx[0] + o.qx[1]) * 0.5f, my = (o.qy[0] + o.qy[1]) * 0.5f;
    float vx = mx - o.cx, vy = my - o.cy;
    float vl = sqrtf(vx * vx + vy * vy);
    if (vl < 0.001f) { vx = 0; vy = -1; } else { vx /= vl; vy /= vl; }
    float topLen = sqrtf((o.qx[1] - o.qx[0]) * (o.qx[1] - o.qx[0]) + (o.qy[1] - o.qy[0]) * (o.qy[1] - o.qy[0]));
    float link = std::min(34.0f, std::max(18.0f, topLen * 0.25f));
    o.kx = mx + vx * link; o.ky = my + vy * link;
    // 小贴花把四角/中心围绕框心撑到可抓尺寸（等价原版 diag<26 放大）
    float diag = sqrtf((o.qx[2] - o.qx[0]) * (o.qx[2] - o.qx[0]) + (o.qy[2] - o.qy[0]) * (o.qy[2] - o.qy[0]));
    if (diag > 0.001f && diag < 26.0f) {
        float k = 26.0f / diag;
        for (int i = 0; i < 4; ++i) { o.qx[i] = o.cx + (o.qx[i] - o.cx) * k; o.qy[i] = o.cy + (o.qy[i] - o.cy) * k; }
        o.kx = o.cx + (o.kx - o.cx) * k; o.ky = o.cy + (o.ky - o.cy) * k;
    }
    o.valid = true;
    return true;
}
static void PushDisc(std::vector<V2D>& vs, float cx, float cy, float r, float R, float G, float B, float A) {
    const int seg = 20;
    V2D cen{ cx, cy, R, G, B, A };
    for (int i = 0; i < seg; ++i) {
        float a0 = (float)i * 6.2831853f / (float)seg;
        float a1 = (float)(i + 1) * 6.2831853f / (float)seg;
        V2D p0{ cx + cosf(a0) * r, cy + sinf(a0) * r, R, G, B, A };
        V2D p1{ cx + cosf(a1) * r, cy + sinf(a1) * r, R, G, B, A };
        vs.push_back(cen); vs.push_back(p0); vs.push_back(p1);
    }
}
static void DrawDecalHandles(WtCtx* c) {
    if (!c || c->tool != WT_TOOL_SELECT || !c->vs2d || !c->ps2d || !c->il2d || !c->cb2d || !c->vb2d) return;
    DecalOverlayGeom g;
    if (!ComputeDecalOverlay(c, g)) return;
    std::vector<V2D> vs;
    vs.reserve(600);
    auto addKnob = [&](float x, float y, bool isRot) {
        PushDisc(vs, x, y + 2.0f, 8.8f, 0.0f, 0.0f, 0.0f, 0.40f);       // drop-shadow
        PushDisc(vs, x, y, 7.6f, 0.106f, 0.071f, 0.031f, 1.0f);         // 深色描边 #1b1208
        if (isRot) PushDisc(vs, x, y, 6.4f, 1.0f, 0.847f, 0.678f, 1.0f); // #ffd8ad 旋转
        else PushDisc(vs, x, y, 6.4f, 1.0f, 0.694f, 0.361f, 1.0f);       // #ffb15c 四角缩放
    };
    for (int i = 0; i < 4; ++i) addKnob(g.qx[i], g.qy[i], false);
    addKnob(g.kx, g.ky, true);
    if ((int)vs.size() > c->vb2dCap) return;
    D3D11_MAPPED_SUBRESOURCE ms{};
    if (FAILED(c->dc->Map(c->vb2d, 0, D3D11_MAP_WRITE_DISCARD, 0, &ms))) return;
    memcpy(ms.pData, vs.data(), vs.size() * sizeof(V2D));
    c->dc->Unmap(c->vb2d, 0);
    D3D11_MAPPED_SUBRESOURCE mc{};
    if (SUCCEEDED(c->dc->Map(c->cb2d, 0, D3D11_MAP_WRITE_DISCARD, 0, &mc))) {
        float* s = (float*)mc.pData;
        s[0] = (float)c->W; s[1] = (float)c->H; s[2] = 0; s[3] = 0;
        c->dc->Unmap(c->cb2d, 0);
    }
    ID3D11Buffer* vib = c->vb2d; UINT stride2 = sizeof(V2D), off2 = 0;
    c->dc->IASetInputLayout(c->il2d);
    c->dc->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    c->dc->IASetVertexBuffers(0, 1, &vib, &stride2, &off2);
    c->dc->IASetIndexBuffer(nullptr, DXGI_FORMAT_R32_UINT, 0);
    ID3D11Buffer* cb2 = c->cb2d;
    c->dc->VSSetConstantBuffers(0, 1, &cb2);
    c->dc->PSSetConstantBuffers(0, 1, &cb2);
    c->dc->VSSetShader(c->vs2d, nullptr, 0);
    c->dc->PSSetShader(c->ps2d, nullptr, 0);
    c->dc->RSSetState(c->rsSolid);
    c->dc->OMSetDepthStencilState(c->dsOff, 0);
    c->dc->OMSetBlendState(c->bsAlpha, nullptr, 0xFFFFFFFF);
    c->dc->Draw((UINT)vs.size(), 0);
    c->dc->OMSetBlendState(c->bsOpaque, nullptr, 0xFFFFFFFF);
    c->dc->IASetInputLayout(nullptr);
}

// 返回：0=框内移动，1..4=四角（nw/ne/se/sw），5=旋转圆点，-1=未命中
static int HitDecalHandle(const DecalOverlayGeom& g, int x, int y) {
    if (!g.valid) return -1;
    float fx = (float)x, fy = (float)y;
    float dk = (fx - g.kx) * (fx - g.kx) + (fy - g.ky) * (fy - g.ky);
    if (dk <= 12.0f * 12.0f) return 5;
    for (int i = 0; i < 4; ++i) {
        float dx = fx - g.qx[i], dy = fy - g.qy[i];
        if (dx * dx + dy * dy <= 11.0f * 11.0f) return i + 1;
    }
    bool inside = PointInTri2D(fx, fy, g.qx[0], g.qy[0], g.qx[1], g.qy[1], g.qx[2], g.qy[2])
        || PointInTri2D(fx, fy, g.qx[0], g.qy[0], g.qx[2], g.qy[2], g.qx[3], g.qy[3]);
    if (inside) return 0;
    return -1;
}
static void BeginDecalHandleDrag(WtCtx* c, const DecalOverlayGeom& g, int handle, int x, int y) {
    WtSlot* sp = nullptr; WtDecalPlace* pp = nullptr;
    if (!FindSelPlace(c, sp, pp)) return;
    c->selHandle = handle;
    c->placeDrag = false;
    c->selDragCx = g.cx; c->selDragCy = g.cy;
    float dx = (float)x - g.cx, dy = (float)y - g.cy;
    c->selDragDist = std::max(12.0f, sqrtf(dx * dx + dy * dy));
    c->selDragAngle = atan2f(dy, dx);
    c->selDragW = pp->widthPx;
    c->selDragRot = pp->rotRad;
    WtSlot& s = *sp; WtDecalPlace& pl = *pp;
    if (!s.decalBaseValid || s.decalBaseLayer != pl.layer) {
        if (pl.layer >= 1 && pl.layer < (int)s.layers.size()) {
            s.decalBasePx = s.layers[pl.layer].px; s.decalBaseLayer = pl.layer; s.decalBaseValid = true;
        }
    }
}
static void UpdateDecalHandleDrag(WtCtx* c, int x, int y) {
    WtSlot* sp = nullptr; WtDecalPlace* pp = nullptr;
    if (!FindSelPlace(c, sp, pp) || c->selHandle <= 0) return;
    WtSlot& s = *sp; WtDecalPlace& pl = *pp;
    float dx = (float)x - c->selDragCx, dy = (float)y - c->selDragCy;
    if (c->selHandle == 5) {
        float ang = atan2f(dy, dx);
        float nr = c->selDragRot + (ang - c->selDragAngle);
        const float PI = 3.14159265f;
        while (nr > PI) nr -= 2.0f * PI;
        while (nr <= -PI) nr += 2.0f * PI;
        pl.rotRad = nr;
    } else {
        float dist = std::max(1.0f, sqrtf(dx * dx + dy * dy));
        float w = c->selDragW * dist / std::max(1.0f, c->selDragDist);
        w = std::max(std::max(8.0f, s.W * 0.01f), std::min(s.W * 0.8f, w));
        pl.widthPx = w;
    }
    if (!s.decalBaseValid || s.decalBaseLayer != pl.layer) {
        if (pl.layer >= 1 && pl.layer < (int)s.layers.size()) {
            s.decalBasePx = s.layers[pl.layer].px; s.decalBaseLayer = pl.layer; s.decalBaseValid = true;
        }
    }
    RestoreBaseAndStampDecals(c, s);
    FlushAndRender(c);
}
static void OnLButtonDown(WtCtx* c, int x, int y, WPARAM wp) {
    SetFocus(c->hwnd);
    SetCapture(c->hwnd);
    c->ldown = true; c->downX = x; c->downY = y; c->lastX = x; c->lastY = y;
    c->shift = (wp & MK_SHIFT) != 0; c->ctrl = (wp & MK_CONTROL) != 0; c->alt = (GetKeyState(VK_MENU) & 0x8000) != 0;
    if (c->tool == WT_TOOL_SELECT && c->selPlace >= 0) {
        DecalOverlayGeom og;
        if (ComputeDecalOverlay(c, og)) {
            int hh = HitDecalHandle(og, x, y);
            if (hh > 0) { BeginDecalHandleDrag(c, og, hh, x, y); return; }
        }
    }
    if (c->tool == WT_TOOL_REGION) {
        // 同网页版：按下即替换（Shift 加划 / Ctrl 减划），拖划经过的三角面逐个加入，不再框选、不再点选整片
        c->regionDrag = true; c->regionPrevX = x; c->regionPrevY = y;
        c->regionMode = c->shift ? 1 : (c->ctrl ? 2 : 0);
        c->regionBase.clear();
        if (c->regionMode == 0) c->regionTris.clear();
        c->regionHideOverlay = false;
        RegionPaintAtPixel(c, x, y);
        RebuildRegionVB(c);
        FlushAndRender(c);
        return;
    }
    float u, v; int slot;
    if (!PickPixel(c, x, y, u, v, slot)) { WtLog(L"LDown (%d,%d) pick MISS", x, y); c->ldown = (c->tool == WT_TOOL_BRUSH || c->tool == WT_TOOL_ERASER || c->tool == WT_TOOL_LINE || c->tool == WT_TOOL_DECAL || c->tool == WT_TOOL_BLUR || c->tool == WT_TOOL_ETCH); return; }
    WtLog(L"LDown (%d,%d) hit slot=%d uv=%.4f,%.4f tool=%d", x, y, slot, u, v, c->tool);
    c->clickU = u; c->clickV = v; c->clickSlot = slot; ++c->clickSeq;
    if (c->tool == WT_TOOL_SELECT) {
        // 选择对象：先看有没有点中已落的贴花（点中=选中并准备拖动）；没点中则按部件切换当前槽位
        WtSlot& s0 = c->model.slots[slot];
        int hitPlace = -1;
        for (int i = (int)s0.decals.size() - 1; i >= 0; --i) {
            const WtDecalPlace& pl = s0.decals[i];
            if (pl.hidden || pl.layer != s0.active) continue;
            float sc = std::max(2.0f, pl.widthPx) / (float)std::max(1, pl.iw);
            float dx = u * s0.W - pl.cx, dy = v * s0.H - pl.cy;
            float cs = cosf(pl.rotRad), sn = sinf(pl.rotRad);
            float lx = dx * cs + dy * sn, ly = -dx * sn + dy * cs;
            if (fabsf(lx) <= 0.5f * pl.iw * sc && fabsf(ly) <= 0.5f * pl.ih * sc) { hitPlace = i; break; }
        }
        c->activeSlotIndex = slot;
        if (hitPlace >= 0) {
            c->selPlace = hitPlace; c->selPlaceSlot = slot; c->placeDrag = true; c->dragLastU = u; c->dragLastV = v;
            WtLog(L"Select place=%d slot=%d", hitPlace, slot);
        } else {
            c->selPlace = -1; c->selPlaceSlot = -1; c->placeDrag = false;
            WtLog(L"Select slot=%d", slot);
            c->ldown = false;
        }
        return;
    }
    if (c->tool == WT_TOOL_PICK) {
        WtSlot& s = c->model.slots[slot];
        int px = (int)(u * s.W), py = (int)(v * s.H);
        const uint8_t* p = &s.comp[((size_t)py * s.W + px) * 4];
        c->color[0] = p[2] / 255.f; c->color[1] = p[1] / 255.f; c->color[2] = p[0] / 255.f;
        if (c->pickAutoBack) c->tool = WT_TOOL_BRUSH;
        c->ldown = false;
        return;
    }
    if (c->tool == WT_TOOL_DECAL) {
        if (c->activeSlotIndex != slot) c->activeSlotIndex = slot;
        int idx = 0; WtSlot* sp = ActiveSlot(c, &idx); if (!sp) { c->ldown = false; return; }
        WtSlot& s = *sp;
        if (c->decalW < 1 || c->decalH < 1 || c->decalPx.empty()) { c->ldown = false; return; }
        if (s.active < 1) s.active = 1;
        int li = s.active;
        BeginStroke(c);
        if (!s.decalBaseValid || s.decalBaseLayer != li || s.decals.empty()) {
            s.decalBasePx = c->strokeOld; s.decalBaseLayer = li; s.decalBaseValid = true; s.decals.clear();
        }
        WtDecalPlace pl; pl.layer = li; pl.cx = u * s.W; pl.cy = v * s.H;
        pl.widthPx = std::max(8.0f, c->brushSize * 2.0f);
        pl.rotRad = c->decalRotDeg * 3.14159265f / 180.f;
        pl.op = c->brushOp; pl.flipH = c->decalFlipH; pl.flipV = c->decalFlipV; pl.tintOn = c->decalTintMode == 1;
        pl.tint[0] = c->decalTintIn[0]; pl.tint[1] = c->decalTintIn[1]; pl.tint[2] = c->decalTintIn[2];
        pl.tintOut[0] = c->decalTintOut[0]; pl.tintOut[1] = c->decalTintOut[1]; pl.tintOut[2] = c->decalTintOut[2];
        pl.palIn[0] = c->decalPalIn[0]; pl.palIn[1] = c->decalPalIn[1]; pl.palIn[2] = c->decalPalIn[2];
        pl.palOut[0] = c->decalPalOut[0]; pl.palOut[1] = c->decalPalOut[1]; pl.palOut[2] = c->decalPalOut[2];
        pl.singleScope = c->decalSingleScope;
        if (pl.singleScope) {
            // 单面绘制：把落点所在的连续曲面片（共边 + 法线≤78°）记下来，印贴花时截断片外（与网页版一致）
            int pk = -1;
            if (FindFaceAtUV(c, slot, u, v, pk)) CollectContinuousIsland(c, pk, false, pl.islandTris);
        }
        pl.iw = c->decalW; pl.ih = c->decalH; pl.px = c->decalPx;
        s.decals.push_back(pl);
        c->selPlace = (int)s.decals.size() - 1; c->selPlaceSlot = idx;
        if (c->symMask & 5) { WtDecalPlace m = pl; m.cx = (float)s.W - pl.cx; m.mirror = true; s.decals.push_back(m); }
        RestoreBaseAndStampDecals(c, s);
        EndStroke(c);
        c->ldown = false;
        FlushAndRender(c);
        return;
    }
    if (c->tool == WT_TOOL_FILL) {
        // 填充 K（与网页版一致）：按落点所在连续曲面片取 UV 图块，再从落点像素同色连通泛洪（可撤销）
        // 整层填充仍在图层面板「填充当前层」和 wt_fill_active
        int n = FloodFillUV(c, slot, u, v, 18.0f / 255.0f); // 网页 floodFillAt 固定 tol=18（0..255）
        c->ldown = false;
        if (n > 0) FlushAndRender(c);
        return;
    }
    // 绘制类：自动切到命中的槽位
    if (c->activeSlotIndex != slot) c->activeSlotIndex = slot;
    c->lastSlot = slot; c->lastU = u; c->lastV = v; c->haveUv = true;
    c->contPrevX = x; c->contPrevY = y;
    if (c->tool == WT_TOOL_LINE) {
        BeginStroke(c);
        c->lineMode = true; c->lineU0 = u; c->lineV0 = v;
        PaintStrokeUV(c, u, v, u, v); // 起点
        FlushSlotDirty(c, c->model.slots[slot]);
        FlushAndRender(c);
    } else {
        BeginStroke(c);
        c->smoothValid = true; c->smoothU = u; c->smoothV = v;
        c->lastU0 = u; c->lastV0 = v;
        PaintStrokeUV(c, u, v, u, v);
        FlushSlotDirty(c, c->model.slots[slot]);
        FlushAndRender(c);
    }
}
static void OnMouseMove(WtCtx* c, int x, int y, WPARAM wp) {
    int dx = x - c->lastX, dy = y - c->lastY;
    c->lastX = x; c->lastY = y;
    c->shift = (wp & MK_SHIFT) != 0; c->ctrl = (wp & MK_CONTROL) != 0;
    if (c->rdown && c->shift && !c->ldown) {
        // Shift+右键平移
        XMFLOAT3 eye{}; XMMATRIX view, proj; GetCamera(c, eye, view, proj);
        XMVECTOR e = XMLoadFloat3(&eye), t = XMVectorSet(c->tx, c->ty, c->tz, 1);
        XMVECTOR fwd = XMVector3Normalize(t - e);
        XMVECTOR right = XMVector3Normalize(XMVector3Cross(fwd, XMVectorSet(0, 1, 0, 0)));
        XMVECTOR up = XMVector3Normalize(XMVector3Cross(right, fwd));
        float wpp = 2.0f * c->dist * tanf(c->fov * 0.5f) / (float)std::max(1, c->H);
        XMVECTOR d = (-right * (float)dx + up * (float)dy) * wpp;
        XMFLOAT3 df; XMStoreFloat3(&df, d);
        c->tx += df.x; c->ty += df.y; c->tz += df.z;
        FlushAndRender(c);
        return;
    }
    if (c->rdown && !c->ldown) {
        c->yaw -= dx * 0.008f;
        c->pitch = std::max(-1.5f, std::min(1.5f, c->pitch + dy * 0.008f));
        FlushAndRender(c);
        return;
    }
    if (c->mdown) {
        XMFLOAT3 eye{}; XMMATRIX view, proj; GetCamera(c, eye, view, proj);
        XMVECTOR e = XMLoadFloat3(&eye), t = XMVectorSet(c->tx, c->ty, c->tz, 1);
        XMVECTOR fwd = XMVector3Normalize(t - e);
        XMVECTOR right = XMVector3Normalize(XMVector3Cross(fwd, XMVectorSet(0, 1, 0, 0)));
        XMVECTOR up = XMVector3Normalize(XMVector3Cross(right, fwd));
        float wpp = 2.0f * c->dist * tanf(c->fov * 0.5f) / (float)std::max(1, c->H);
        XMVECTOR d = (-right * (float)dx + up * (float)dy) * wpp;
        XMFLOAT3 df; XMStoreFloat3(&df, d);
        c->tx += df.x; c->ty += df.y; c->tz += df.z;
        FlushAndRender(c);
        return;
    }
    if (c->ldown && c->hasModel) {
        if (c->tool == WT_TOOL_REGION) {
            // 拖划选面：上一采样点到当前点按 1px 补射线（最多 24 段，同网页版），经过哪个面就加/减哪个面
            int dx = x - c->regionPrevX, dy = y - c->regionPrevY;
            int steps = std::max(1, std::min(24, std::max(abs(dx), abs(dy))));
            for (int i = 1; i <= steps; ++i) {
                int sx = c->regionPrevX + (int)lroundf((float)dx * i / (float)steps);
                int sy = c->regionPrevY + (int)lroundf((float)dy * i / (float)steps);
                RegionPaintAtPixel(c, sx, sy);
            }
            c->regionPrevX = x; c->regionPrevY = y;
            RebuildRegionVB(c);
            FlushAndRender(c);
            return;
        }
        if (c->tool == WT_TOOL_SELECT && c->selHandle > 0 && c->ldown) {
            UpdateDecalHandleDrag(c, x, y);
            return;
        }
        if (c->tool == WT_TOOL_SELECT && c->placeDrag) {
            float u, v; int slot;
            if (PickPixel(c, x, y, u, v, slot) && slot == c->selPlaceSlot && c->selPlaceSlot >= 0 && c->selPlaceSlot < (int)c->model.slots.size()) {
                WtSlot& s = c->model.slots[c->selPlaceSlot];
                if (c->selPlace >= 0 && c->selPlace < (int)s.decals.size()) {
                    WtDecalPlace& pl = s.decals[c->selPlace];
                    pl.cx += (u - c->dragLastU) * s.W; pl.cy += (v - c->dragLastV) * s.H;
                    c->dragLastU = u; c->dragLastV = v;
                    if (!s.decalBaseValid) { s.decalBasePx = s.layers[pl.layer].px; s.decalBaseLayer = pl.layer; s.decalBaseValid = true; }
                    RestoreBaseAndStampDecals(c, s);
                    FlushAndRender(c);
                }
            }
            return;
        }
        if (c->continuousPaint && !c->airBrush && (c->tool == WT_TOOL_BRUSH || c->tool == WT_TOOL_ERASER) && c->hasModel) {
            ContinuousScreenStroke(c, x, y);
            return;
        }
        float u, v; int slot;
        bool hit = PickPixel(c, x, y, u, v, slot);
        if (hit) {
            if (c->brushSmooth > 0.001f && c->tool != WT_TOOL_LINE) {
                if (!c->smoothValid) { c->smoothU = u; c->smoothV = v; c->smoothValid = true; }
                float k = 1.0f - c->brushSmooth * 0.85f;
                c->smoothU += (u - c->smoothU) * k; c->smoothV += (v - c->smoothV) * k;
                u = c->smoothU; v = c->smoothV;
            }
            c->haveUv = true; c->lastU = u; c->lastV = v; c->lastSlot = slot;
            if (c->tool == WT_TOOL_BRUSH || c->tool == WT_TOOL_ERASER || c->tool == WT_TOOL_LINE || c->tool == WT_TOOL_ETCH || c->tool == WT_TOOL_BLUR) {
                if (slot != c->strokeSlot) {
                    // 跨槽位：结束上一笔，重新开始
                    EndStroke(c);
                    c->activeSlotIndex = slot;
                    BeginStroke(c);
                    if (c->tool == WT_TOOL_LINE) { c->lineMode = true; c->lineU0 = u; c->lineV0 = v; }
                    PaintStrokeUV(c, u, v, u, v);
                } else if (c->tool == WT_TOOL_LINE && c->lineMode) {
                    WtSlot& s = c->model.slots[c->strokeSlot];
                    WtLayer& L = s.layers[c->strokeLayer];
                    memcpy(L.px.data(), c->strokeOld.data(), L.px.size());
                    c->sdHas = false;
                    MarkSlotDirty(s, 0, 0, s.W, s.H);
                    PaintStrokeUV(c, c->lineU0, c->lineV0, u, v);
                } else {
                    PaintStrokeUV(c, c->lastU0, c->lastV0, u, v);
                }
                c->lastU0 = u; c->lastV0 = v; c->lastSlot = slot;
                FlushSlotDirty(c, c->model.slots[c->strokeSlot]);
                FlushAndRender(c);
            }
        } else {
            c->lastU0 = c->lastU; c->lastV0 = c->lastV;
        }
    }
    // 悬停拾取（用于状态栏 UV 显示）
    if (!c->ldown && !c->rdown && !c->mdown && c->hasModel) {
        float u, v; int slot;
        if (PickPixel(c, x, y, u, v, slot)) { c->hovering = 1; c->hoverU = u; c->hoverV = v; }
        else c->hovering = 0;
    }
}
static void OnLButtonUp(WtCtx* c, int x, int y) {
    if (c->tool == WT_TOOL_REGION && c->regionDrag) {
        // 松开：只收尾（选区保留），不自动填充；填充要按 Enter / 点「填充选区」（同网页版）
        c->regionDrag = false; c->ldown = false;
        WtLog(L"Region select: %d tris [(%d,%d)-(%d,%d)]", (int)c->regionTris.size(), c->downX, c->downY, x, y);
        if (GetCapture() == c->hwnd) ReleaseCapture();
        FlushAndRender(c);
        return;
    }
    if (c->tool == WT_TOOL_SELECT && c->selHandle > 0) {
        c->selHandle = 0; c->ldown = false;
        if (GetCapture() == c->hwnd) ReleaseCapture();
        FlushAndRender(c);
        return;
    }
    if (c->tool == WT_TOOL_SELECT && c->placeDrag) {
        c->placeDrag = false; c->ldown = false;
        if (GetCapture() == c->hwnd) ReleaseCapture();
        FlushAndRender(c);
        return;
    }
    if (c->lineMode && c->strokeActive) {
        // 最终线已在 move 里重绘；这里仅结束
        c->lineMode = false;
    }
    if (c->continuousPaint && (c->tool == WT_TOOL_BRUSH || c->tool == WT_TOOL_ERASER) && c->strokeActive) {
        // 连续笔刷：每跨一个槽位 EndStroke/BeginStroke 已各自收尾
    }
    if (c->strokeActive) EndStroke(c);
    c->ldown = false;
    ReleaseCapture();
    FlushAndRender(c);
}
static void OnKey(WtCtx* c, WPARAM vk) {
    bool ctrlDown = (GetKeyState(VK_CONTROL) & 0x8000) != 0;
    if (ctrlDown && (vk == 'Z' || vk == 'Y')) {
        bool shiftDown = (GetKeyState(VK_SHIFT) & 0x8000) != 0;
        if (vk == 'Z' && !shiftDown) wt_undo(c); else wt_redo(c);
        RenderFrame(c);
        return;
    }
    if (vk == 'F') { FitView(c); FlushAndRender(c); }
    else if (vk >= '1' && vk <= '7') {
        int preset = (vk == '1') ? 0 : (vk == '3') ? 1 : (vk == '7') ? 2 : (vk == '4') ? 3 : (vk == '6') ? 4 : (vk == '2') ? 5 : -1;
        if (preset >= 0) { SetViewPreset(c, preset); FlushAndRender(c); }
    }
    else if (vk == 'W') { c->wireframe = !c->wireframe; FlushAndRender(c); }
    else if (vk == VK_RETURN) {
        if (c->tool == WT_TOOL_REGION && !c->regionTris.empty() && RegionFill(c)) FlushAndRender(c);
    }
    else if (vk == 'B') { c->airBrush = false; wt_set_tool(c, WT_TOOL_BRUSH); }
    else if (vk == 'A') { c->airBrush = true; wt_set_tool(c, WT_TOOL_BRUSH); FlushAndRender(c); }
    else if (vk == 'E') { wt_set_tool(c, WT_TOOL_ERASER); }
    else if (vk == 'I') { wt_set_tool(c, WT_TOOL_PICK); }
    else if (vk == 'L') { wt_set_tool(c, WT_TOOL_LINE); }
    else if (vk == 'R') { wt_set_tool(c, WT_TOOL_BLUR); }
    else if (vk == 'K') { wt_set_tool(c, WT_TOOL_FILL); }
    else if (vk == 'M') { wt_set_tool(c, WT_TOOL_REGION); }
    else if (vk == 'S') { wt_set_tool(c, WT_TOOL_SELECT); }
    else if (vk == 'T') { wt_set_tool(c, WT_TOOL_DECAL); }
    else if (vk == 'G') { wt_set_tool(c, WT_TOOL_ETCH); }
    else if (vk == VK_OEM_4) { c->brushSize = std::max(2.0f, c->brushSize * 0.8f); }
    else if (vk == VK_OEM_6) { c->brushSize = std::min(2000.0f, c->brushSize * 1.25f); }
    else if (vk == VK_ESCAPE) {
        if (!c->regionTris.empty()) {
            c->regionTris.clear(); RebuildRegionVB(c);
            FlushAndRender(c);
        }
        if (c->strokeActive) {
            if (c->strokeOld.size() == c->model.slots[c->strokeSlot].layers[c->strokeLayer].px.size()) {
                WtSlot& s = c->model.slots[c->strokeSlot];
                memcpy(s.layers[c->strokeLayer].px.data(), c->strokeOld.data(), c->strokeOld.size());
                s.layers[c->strokeLayer].painted = true;
                MarkSlotDirty(s, 0, 0, s.W, s.H);
                FlushSlotDirty(c, s);
            }
            c->strokeActive = false; c->lineMode = false; c->strokeOld.clear(); c->sdHas = false;
            FlushAndRender(c);
        }
    }
}
// ---------------- 桥接模式：输入转发 ----------------
static void BridgeSend(WtCtx* c, int ev, int x, int y, int wheelDelta = 0) {
    if (!c || !c->bridge || !c->parent) return;
    int mods = 0;
    if (GetKeyState(VK_SHIFT) & 0x8000) mods |= 1;
    if (GetKeyState(VK_CONTROL) & 0x8000) mods |= 2;
    if (GetKeyState(VK_MENU) & 0x8000) mods |= 4;
    WPARAM wp = (WPARAM)(ev & 0xFF) | ((WPARAM)(mods & 0xF) << 8) | ((WPARAM)(unsigned short)(short)wheelDelta << 16);
    PostMessageW(c->parent, WT_BRIDGE_MSG, wp, MAKELPARAM((short)x, (short)y));
}

static LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    WtCtx* c = (WtCtx*)GetWindowLongPtrW(hwnd, GWLP_USERDATA);
    if (c && c->bridge) {
        int mx = (short)LOWORD(lp), my = (short)HIWORD(lp);
        switch (msg) {
        case WM_MOUSEACTIVATE: return MA_NOACTIVATE;
        case WM_SETCURSOR: SetCursor(LoadCursorW(nullptr, IDC_CROSS)); return TRUE;
        case WM_LBUTTONDOWN: SetCapture(hwnd); c->ldown = true; BridgeSend(c, WT_EV_LDOWN, mx, my); return 0;
        case WM_LBUTTONUP: c->ldown = false; if (GetCapture() == hwnd) ReleaseCapture(); BridgeSend(c, WT_EV_LUP, mx, my); return 0;
        case WM_RBUTTONDOWN: SetCapture(hwnd); c->rdown = true; BridgeSend(c, WT_EV_RDOWN, mx, my); return 0;
        case WM_RBUTTONUP: c->rdown = false; if (GetCapture() == hwnd) ReleaseCapture(); BridgeSend(c, WT_EV_RUP, mx, my); return 0;
        case WM_MBUTTONDOWN: SetCapture(hwnd); c->mdown = true; BridgeSend(c, WT_EV_MDOWN, mx, my); return 0;
        case WM_MBUTTONUP: c->mdown = false; if (GetCapture() == hwnd) ReleaseCapture(); BridgeSend(c, WT_EV_MUP, mx, my); return 0;
        case WM_LBUTTONDBLCLK: BridgeSend(c, WT_EV_DBLCLK, mx, my); return 0;
        case WM_MOUSEMOVE:
            if (!c->trackingMouse) {
                TRACKMOUSEEVENT tme{}; tme.cbSize = sizeof(tme); tme.dwFlags = TME_LEAVE; tme.hwndTrack = hwnd;
                if (TrackMouseEvent(&tme)) c->trackingMouse = true;
            }
            BridgeSend(c, WT_EV_MOVE, mx, my);
            return 0;
        case WM_MOUSELEAVE: c->trackingMouse = false; BridgeSend(c, WT_EV_LEAVE, 0, 0); return 0;
        case WM_MOUSEWHEEL: {
            POINT pt{ (short)LOWORD(lp), (short)HIWORD(lp) };
            ScreenToClient(hwnd, &pt);
            short d = GET_WHEEL_DELTA_WPARAM(wp);
            BridgeSend(c, WT_EV_WHEEL, pt.x, pt.y, d);
            return 0;
        }
        case WM_CAPTURECHANGED:
            if ((HWND)lp != hwnd && (c->ldown || c->mdown || c->rdown)) {
                c->ldown = c->mdown = c->rdown = false;
                BridgeSend(c, WT_EV_CANCEL, 0, 0);
            }
            return 0;
        case WM_KEYDOWN: BridgeSend(c, WT_EV_KEYDOWN, (int)wp, 0); return 0;
        case WM_KEYUP: BridgeSend(c, WT_EV_KEYUP, (int)wp, 0); return 0;
        default: break;
        }
    }
    switch (msg) {
    case WM_SIZE:
        if (c && c->dev) {
            int w = LOWORD(lp), h = HIWORD(lp);
            if (w > 0 && h > 0 && (w != c->W || h != c->H || !c->texMsaa)) {
                if (c->sc) c->sc->ResizeBuffers(0, w, h, DXGI_FORMAT_UNKNOWN, 0);
                CreateSizeTargets(c, w, h);
                RenderFrame(c);
            }
        }
        return 0;
    case WM_ERASEBKGND: return 1;
    case WM_PAINT: {
        PAINTSTRUCT ps; BeginPaint(hwnd, &ps); EndPaint(hwnd, &ps);
        if (c && (c->offline == false)) RenderFrame(c);
        return 0;
    }
    case WM_SETCURSOR:
        if (c) {
            if (c->tool == WT_TOOL_BRUSH || c->tool == WT_TOOL_ERASER || c->tool == WT_TOOL_LINE || c->tool == WT_TOOL_FILL) SetCursor(LoadCursorW(nullptr, IDC_CROSS));
            else SetCursor(LoadCursorW(nullptr, IDC_ARROW));
            return TRUE;
        }
        break;
    case 0x0245: case 0x0246:
        if (c) {
            UINT32 pid = (UINT32)(wp & 0xFFFF);
            POINTER_PEN_INFO pi; memset(&pi, 0, sizeof(pi));
            if (GetPointerPenInfo(pid, &pi)) c->penPressure = std::max(0.0f, std::min(1.0f, pi.pressure / 1024.0f));
        }
        break;
    case 0x0247: if (c) c->penPressure = 1.0f; break;
    case WM_LBUTTONDOWN: if (c) OnLButtonDown(c, (short)LOWORD(lp), (short)HIWORD(lp), wp); return 0;
    case WM_MOUSEMOVE: if (c) OnMouseMove(c, (short)LOWORD(lp), (short)HIWORD(lp), wp); return 0;
    case WM_LBUTTONUP: if (c) OnLButtonUp(c, (int)(short)LOWORD(lp), (int)(short)HIWORD(lp)); return 0;
    case WM_RBUTTONDOWN: if (c) { SetFocus(hwnd); SetCapture(hwnd); c->rdown = true; c->lastX = (short)LOWORD(lp); c->lastY = (short)HIWORD(lp); c->shift = (wp & MK_SHIFT) != 0; } return 0;
    case WM_RBUTTONUP: if (c) { c->rdown = false; ReleaseCapture(); } return 0;
    case WM_MBUTTONDOWN: if (c) { SetFocus(hwnd); SetCapture(hwnd); c->mdown = true; c->lastX = (short)LOWORD(lp); c->lastY = (short)HIWORD(lp); } return 0;
    case WM_MBUTTONUP: if (c) { c->mdown = false; ReleaseCapture(); } return 0;
    case WM_MOUSEWHEEL:
        if (c && c->hasModel) {
            short d = GET_WHEEL_DELTA_WPARAM(wp) / 120;
            if (c->selPlace >= 0 && c->selPlaceSlot >= 0 && c->selPlaceSlot < (int)c->model.slots.size()) {
                WtSlot& s = c->model.slots[c->selPlaceSlot];
                if (c->selPlace < (int)s.decals.size()) {
                    bool sh = (GET_KEYSTATE_WPARAM(wp) & MK_SHIFT) != 0, al = (GetKeyState(VK_MENU) & 0x8000) != 0;
                    if (sh || al) {
                        WtDecalPlace& pl = s.decals[c->selPlace];
                        if (sh) pl.widthPx = std::max(8.0f, std::min(4096.0f, pl.widthPx * powf(1.12f, (float)d)));
                        if (al) pl.rotRad += (float)d * 4.0f * 3.14159265f / 180.0f;
                        if (!s.decalBaseValid) { s.decalBasePx = s.layers[pl.layer].px; s.decalBaseLayer = pl.layer; s.decalBaseValid = true; }
                        RestoreBaseAndStampDecals(c, s);
                        FlushAndRender(c);
                        return 0;
                    }
                }
            }
            c->dist *= powf(0.88f, (float)d);
            c->dist = std::max(c->model.radius * 0.05f, std::min(c->model.radius * 40.0f, c->dist));
            FlushAndRender(c);
        }
        return 0;
    case WM_KEYDOWN: if (c) OnKey(c, wp); return 0;
    case WM_LBUTTONDBLCLK:
        if (c && c->tool == WT_TOOL_REGION && !c->regionTris.empty()) {
            if (RegionFill(c)) { RebuildRegionVB(c); FlushAndRender(c); }
        }
        return 0;
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

static bool RegisterWndClass(HINSTANCE hi) {
    WNDCLASSEXW wc{}; wc.cbSize = sizeof(wc);
    if (GetClassInfoExW(hi, kWndClass, &wc)) return true;
    wc.style = CS_HREDRAW | CS_VREDRAW | CS_DBLCLKS;
    wc.lpfnWndProc = WndProc;
    wc.hInstance = hi;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.lpszClassName = kWndClass;
    return RegisterClassExW(&wc) != 0;
}

// ---------------- 生命周期 ----------------
static void DestroyCtx(WtCtx* c);
static WtCtx* CreateCtxCommon(int w, int h, bool offline, HWND parent) {
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    WtCtx* c = new WtCtx();
    c->offline = offline;
    if (!offline && parent) {
        c->parent = parent;
        HINSTANCE hi = (HINSTANCE)GetWindowLongPtrW(parent, GWLP_HINSTANCE);
        if (!hi) hi = GetModuleHandleW(nullptr);
        RegisterWndClass(hi);
        c->hwnd = CreateWindowExW(0, kWndClass, L"", WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS, 0, 0, std::max(1, w), std::max(1, h), parent, nullptr, hi, nullptr);
        if (!c->hwnd) { WtSetError(c, L"创建视口窗口失败"); SetErrorGlobal(c->lastError); delete c; return nullptr; }
        SetWindowLongPtrW(c->hwnd, GWLP_USERDATA, (LONG_PTR)c);
    }
    if (!CreateDeviceAndPipeline(c, c->hwnd)) {
        SetErrorGlobal(c->lastError);
        WtCtx* bad = c;
        c = nullptr;
        // 清理半成品（置空 hwnd 防止 DestroyWindow 期间回调）
        if (bad->hwnd) { SetWindowLongPtrW(bad->hwnd, GWLP_USERDATA, 0); DestroyWindow(bad->hwnd); bad->hwnd = nullptr; }
        DestroyCtx(bad);
        return nullptr;
    }
    RECT rc{}; if (c->hwnd) GetClientRect(c->hwnd, &rc);
    int tw = c->hwnd ? std::max(1, (int)(rc.right - rc.left)) : std::max(1, w);
    int th = c->hwnd ? std::max(1, (int)(rc.bottom - rc.top)) : std::max(1, h);
    if (!CreateSizeTargets(c, tw, th)) { WtSetError(c, L"渲染目标创建失败"); SetErrorGlobal(c->lastError); }
    FitView(c);
    return c;
}
static void DestroyCtx(WtCtx* c) {
    if (!c) return;
    if (c->hwnd) {
        SetWindowLongPtrW(c->hwnd, GWLP_USERDATA, 0);
        DestroyWindow(c->hwnd);
        c->hwnd = nullptr;
    }
    if (c->dev) {
        for (auto& s : c->model.slots) {
            if (s.srv) s.srv->Release();
            if (s.tex) s.tex->Release();
        }
        auto rel = [](auto*& p) { if (p) { p->Release(); p = nullptr; } };
        rel(c->vb); rel(c->ib); rel(c->gridVB); rel(c->regionGridVB); rel(c->regionVB); rel(c->regionEdgeVB);
        rel(c->ilMesh); rel(c->cbMesh); rel(c->cbGrid); rel(c->cbPick); rel(c->cbBg);
        rel(c->vsBg); rel(c->psBg); rel(c->vsMesh); rel(c->psMesh); rel(c->vsUnlit); rel(c->psUnlit); rel(c->vsPick); rel(c->psPick);
        rel(c->vs2d); rel(c->ps2d); rel(c->il2d); rel(c->cb2d); rel(c->vb2d); c->vb2dCap = 0;
        rel(c->vsWire); g_vsWire = nullptr;
        if (g_psWire) { g_psWire->Release(); g_psWire = nullptr; }
        rel(c->rsSolid); rel(c->rsWire); rel(c->dsOn); rel(c->dsOff); rel(c->dsNoWrite); rel(c->bsOpaque); rel(c->bsAlpha); rel(c->samp);
        if (c->texGrab) { c->texGrab->Release(); c->texGrab = nullptr; }
        ReleaseSizeTargets(c);
        rel(c->sc);
        rel(c->dc); rel(c->dev);
    }
    delete c;
}

// ---------------- 模型上传 ----------------
static void ReleaseModelGpu(WtCtx* c) {
    if (c->vb) { c->vb->Release(); c->vb = nullptr; }
    if (c->ib) { c->ib->Release(); c->ib = nullptr; }
    if (c->regionGridVB) { c->regionGridVB->Release(); c->regionGridVB = nullptr; }
    if (c->regionVB) { c->regionVB->Release(); c->regionVB = nullptr; }
    if (c->regionEdgeVB) { c->regionEdgeVB->Release(); c->regionEdgeVB = nullptr; }
    c->regionGridVerts = 0; c->regionVerts = 0; c->regionEdgeVerts = 0;
    ReleaseSharedVBs(c);
    for (auto& s : c->model.slots) {
        if (s.srv) { s.srv->Release(); s.srv = nullptr; }
        if (s.tex) { s.tex->Release(); s.tex = nullptr; }
    }
}
static bool UploadModel(WtCtx* c) {
    ReleaseModelGpu(c);
    if (c->model.verts.empty() || c->model.indices.empty()) return false;
    D3D11_BUFFER_DESC bd{}; bd.Usage = D3D11_USAGE_IMMUTABLE; bd.BindFlags = D3D11_BIND_VERTEX_BUFFER; bd.ByteWidth = (UINT)(c->model.verts.size() * sizeof(WtVertex));
    D3D11_SUBRESOURCE_DATA sd{}; sd.pSysMem = c->model.verts.data();
    if (FAILED(c->dev->CreateBuffer(&bd, &sd, &c->vb))) return false;
    bd.BindFlags = D3D11_BIND_INDEX_BUFFER; bd.ByteWidth = (UINT)(c->model.indices.size() * 4);
    sd.pSysMem = c->model.indices.data();
    if (FAILED(c->dev->CreateBuffer(&bd, &sd, &c->ib))) return false;
    for (auto& s : c->model.slots) EnsureSlotGpu(c, s);
    return true;
}

// ---------------- 状态栏 ----------------
std::wstring GetStatusText(WtCtx* c) {
    wchar_t buf[1024];
    const wchar_t* toolNames[] = { L"画笔", L"橡皮", L"吸管", L"直线", L"填充", L"贴花", L"刻蚀", L"模糊", L"区块", L"选择" };
    int ti = (c->tool >= 0 && c->tool <= 9) ? c->tool : 0;
    if (!c->hasModel) {
        _snwprintf_s(buf, _countof(buf), _TRUNCATE, L"未打开模型 · 工具 %s · 笔刷 %.0fpx", toolNames[ti], c->brushSize);
        return buf;
    }
    int active = std::max(0, std::min((int)c->model.slots.size() - 1, c->activeSlotIndex));
    WtSlot& s = c->model.slots[active];
    int layerCount = (int)s.layers.size() - 1;
    std::wstring uv = L"";
    if (c->hovering) { wchar_t t[64]; _snwprintf_s(t, _countof(t), _TRUNCATE, L" · UV %.3f,%.3f", c->hoverU, c->hoverV); uv = t; }
    wchar_t fpsBuf[64]; _snwprintf_s(fpsBuf, _countof(fpsBuf), _TRUNCATE, L" · %.0f FPS", c->fps);
    _snwprintf_s(buf, _countof(buf), _TRUNCATE,
        L"%ls · %d 三角 · %d 槽位 · %dx%d · %ls %.0fpx 硬%.0f%% 透%.0f%% · 图层 %d/%d%ls%ls",
        c->model.name.c_str(), c->model.tris, (int)c->model.slots.size(), s.W, s.H,
        toolNames[ti], c->brushSize, c->brushHard * 100.f, c->brushOp * 100.f, s.active, layerCount, uv.c_str(), fpsBuf);
    return buf;
}

// ---------------- C 接口 ----------------
extern "C" {

WTAPI int wt_version(void) { return 200; } // 2.0.0 原生桌面版
WTAPI const wchar_t* wt_last_error(void) { return g_lastError.c_str(); }

WTAPI void* wt_create_offline(int w, int h) {
    g_lastError.clear();
    WtCtx* c = CreateCtxCommon(w, h, true, nullptr);
    return c;
}
WTAPI void* wt_create_window(void* parent_hwnd, int x, int y, int w, int h) {
    g_lastError.clear();
    return CreateCtxCommon(w, h, false, (HWND)parent_hwnd);
}
WTAPI void wt_destroy(void* p) { DestroyCtx((WtCtx*)p); }
WTAPI void wt_resize(void* p, int w, int h) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    if (w < 1) w = 1; if (h < 1) h = 1;
    if (!c->hwnd) {
        if (w != c->W || h != c->H || !c->texMsaa) {
            CreateSizeTargets(c, w, h);
            if (c->bridge) RenderFrame(c);
        }
        return;
    }
    MoveWindow(c->hwnd, 0, 0, w, h, TRUE);
}

WTAPI int wt_load_glb(void* p, const wchar_t* path) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->dev) return 0;
    g_lastError.clear();
    WtModel m; std::wstring err;
    if (!LoadGlbIntoModel(path, m, err)) { WtSetError(c, L"%s", err.c_str()); SetErrorGlobal(c->lastError); return 0; }
    c->model = std::move(m);
    c->hasModel = true;
    c->undoStack.clear(); c->redoStack.clear();
    c->blkTemplatePath.clear(); c->blkTemplateText.clear();
    c->activeSlotIndex = 0;
    if (!UploadModel(c)) { c->hasModel = false; WtSetError(c, L"模型上传 GPU 失败"); SetErrorGlobal(c->lastError); return 0; }
    BuildGrid(c);
    FitView(c);
    WtLog(L"loaded %s: %d tris, %d slots", path, c->model.tris, (int)c->model.slots.size());
    return 1;
}
WTAPI int wt_load_blk_template(void* p, const wchar_t* path) {
    WtCtx* c = (WtCtx*)p; if (!c) return 0;
    std::vector<uint8_t> raw;
    if (!ReadWholeFile(path, raw)) { WtSetError(c, L"无法读取 BLK 模板"); SetErrorGlobal(c->lastError); return 0; }
    std::string s((const char*)raw.data(), raw.size());
    if (s.size() >= 3 && (unsigned char)s[0] == 0xEF && (unsigned char)s[1] == 0xBB && (unsigned char)s[2] == 0xBF) s = s.substr(3);
    c->blkTemplateText = Utf8ToWide(s);
    c->blkTemplatePath = path;
    return 1;
}
WTAPI int wt_model_info(void* p, int* tris, int* verts, double* sx, double* sy, double* sz) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    if (tris) *tris = c->model.tris;
    if (verts) *verts = (int)c->model.verts.size();
    if (sx) *sx = c->model.maxb[0] - c->model.minb[0];
    if (sy) *sy = c->model.maxb[1] - c->model.minb[1];
    if (sz) *sz = c->model.maxb[2] - c->model.minb[2];
    return 1;
}
WTAPI int wt_slot_count(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->hasModel) ? (int)c->model.slots.size() : 0; }
WTAPI int wt_slot_info(void* p, int idx, wchar_t* name, int name_chars, int* w, int* h) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel || idx < 0 || idx >= (int)c->model.slots.size()) return 0;
    WtSlot& s = c->model.slots[idx];
    if (name && name_chars > 0) { wcsncpy_s(name, name_chars, s.name.c_str(), _TRUNCATE); }
    if (w) *w = s.W; if (h) *h = s.H;
    return 1;
}
WTAPI void wt_slot_select(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    c->activeSlotIndex = std::max(0, std::min((int)c->model.slots.size() - 1, idx));
}
WTAPI int wt_slot_active(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->activeSlotIndex : 0; }

WTAPI void wt_set_tool(void* p, int tool) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    int nt = std::max(0, std::min(9, tool));
    if (nt != c->tool) {
        bool wasRegion = (c->tool == WT_TOOL_REGION);
        c->tool = nt;
        c->selHandle = 0; c->placeDrag = false;
        if (wasRegion || nt == WT_TOOL_REGION) {
            // 同网页版 setRegionToolActive：进入清空并铺网格；离开清空选区并隐藏覆盖层
            c->regionTris.clear(); c->regionDrag = false; c->regionBase.clear(); c->regionHideOverlay = false;
            RebuildRegionVB(c);
            if (nt == WT_TOOL_REGION) RebuildRegionGrid(c); else if (c->regionGridVB) { c->regionGridVB->Release(); c->regionGridVB = nullptr; c->regionGridVerts = 0; }
        }
    }
}
WTAPI int wt_get_tool(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->tool : 0; }
WTAPI void wt_set_color(void* p, int r, int g, int b) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->color[0] = std::max(0, std::min(255, r)) / 255.f; c->color[1] = std::max(0, std::min(255, g)) / 255.f; c->color[2] = std::max(0, std::min(255, b)) / 255.f;
}
WTAPI void wt_get_color(void* p, int* r, int* g, int* b) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    if (r) *r = (int)std::lround(c->color[0] * 255.f); if (g) *g = (int)std::lround(c->color[1] * 255.f); if (b) *b = (int)std::lround(c->color[2] * 255.f);
}
WTAPI void wt_set_brush(void* p, float size, float hardness, float opacity) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->brushSize = std::max(1.0f, std::min(4000.0f, size));
    c->brushHard = std::max(0.0f, std::min(1.0f, hardness));
    c->brushOp = std::max(0.01f, std::min(1.0f, opacity));
}
WTAPI void wt_get_brush(void* p, float* size, float* hardness, float* opacity) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    if (size) *size = c->brushSize; if (hardness) *hardness = c->brushHard; if (opacity) *opacity = c->brushOp;
}
WTAPI void wt_set_airbrush(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) c->airBrush = (on != 0); }
WTAPI int wt_get_airbrush(void* p) { WtCtx* c = (WtCtx*)p; return c && c->airBrush ? 1 : 0; }

WTAPI void wt_undo(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || c->undoStack.empty()) return;
    WtUndo u = std::move(c->undoStack.back()); c->undoStack.pop_back();
    ApplyUndoStep(c, u, true);
    if (u.slot >= 0 && u.slot < (int)c->model.slots.size()) InvalidateDecals(c->model.slots[u.slot]);
    c->redoStack.push_back(std::move(u));
}
WTAPI void wt_redo(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || c->redoStack.empty()) return;
    WtUndo u = std::move(c->redoStack.back()); c->redoStack.pop_back();
    ApplyUndoStep(c, u, false);
    if (u.slot >= 0 && u.slot < (int)c->model.slots.size()) InvalidateDecals(c->model.slots[u.slot]);
    c->undoStack.push_back(std::move(u));
}
WTAPI int wt_can_undo(void* p) { WtCtx* c = (WtCtx*)p; return (c && !c->undoStack.empty()) ? 1 : 0; }
WTAPI int wt_can_redo(void* p) { WtCtx* c = (WtCtx*)p; return (c && !c->redoStack.empty()) ? 1 : 0; }

WTAPI int wt_layer_count(void* p) {
    WtCtx* c = (WtCtx*)p; int idx = 0; WtSlot* s = ActiveSlot(c, &idx);
    return s ? (int)s->layers.size() : 0;
}
WTAPI int wt_layer_add(void* p) {
    WtCtx* c = (WtCtx*)p; int idx = 0; WtSlot* s = ActiveSlot(c, &idx); if (!s) return -1;
    WtLayer L; L.visible = true; L.opacity = 1.0f; L.painted = false;
    s->layers.push_back(std::move(L));
    s->active = (int)s->layers.size() - 1;
    return s->active;
}
WTAPI int wt_layer_delete(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s) return 0;
    if (idx < 1 || idx >= (int)s->layers.size()) return 0;
    s->layers.erase(s->layers.begin() + idx);
    s->active = std::max(1, std::min((int)s->layers.size() - 1, s->active >= idx ? s->active - 1 : s->active));
    if (s->layers.size() < 2) { WtLayer L; L.visible = true; L.opacity = 1.0f; L.painted = false; s->layers.push_back(std::move(L)); s->active = 1; }
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    return 1;
}
WTAPI int wt_layer_active(void* p) {
    WtCtx* c = (WtCtx*)p; int idx = 0; WtSlot* s = ActiveSlot(c, &idx); return s ? s->active : 0;
}
WTAPI void wt_layer_select(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s) return;
    if (idx >= 0 && idx < (int)s->layers.size()) s->active = idx;
}
WTAPI int wt_layer_visible(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 0 || idx >= (int)s->layers.size()) return 0;
    return s->layers[idx].visible ? 1 : 0;
}
WTAPI void wt_layer_set_visible(void* p, int idx, int vis) {
    WtCtx* c = (WtCtx*)p; int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 0 || idx >= (int)s->layers.size()) return;
    s->layers[idx].visible = vis != 0;
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
}
WTAPI float wt_layer_opacity(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 0 || idx >= (int)s->layers.size()) return 1.0f;
    return s->layers[idx].opacity;
}
WTAPI void wt_layer_set_opacity(void* p, int idx, float op) {
    WtCtx* c = (WtCtx*)p; int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 0 || idx >= (int)s->layers.size()) return;
    s->layers[idx].opacity = std::max(0.0f, std::min(1.0f, op));
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
}
WTAPI int wt_layer_painted(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 0 || idx >= (int)s->layers.size()) return 0;
    return s->layers[idx].painted ? 1 : 0;
}

WTAPI int wt_export_dds(void* p, const wchar_t* path, int format) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int idx = 0; WtSlot* s = ActiveSlot(c, &idx); if (!s) return 0;
    WtSlot& slot = *s;
    for (auto& sl : c->model.slots) if (sl.hasDirty) FlushSlotDirty(c, sl);
    std::wstring err;
    if (!WriteDdsFile(path, slot.comp, slot.W, slot.H, format, err)) { WtSetError(c, L"%s", err.c_str()); SetErrorGlobal(c->lastError); return 0; }
    return 1;
}
static std::vector<uint8_t> ResizeBgraBox(const std::vector<uint8_t>& src, int sw, int sh, int dw, int dh) {
    if (dw == sw && dh == sh) return src;
    std::vector<uint8_t> out((size_t)dw * dh * 4);
    for (int y = 0; y < dh; ++y) {
        float fy = ((float)y + 0.5f) * sh / dh - 0.5f;
        int y0 = (int)floorf(fy); float ty = fy - y0;
        int y1 = y0 + 1; y0 = std::max(0, std::min(sh - 1, y0)); y1 = std::max(0, std::min(sh - 1, y1));
        for (int x = 0; x < dw; ++x) {
            float fx = ((float)x + 0.5f) * sw / dw - 0.5f;
            int x0 = (int)floorf(fx); float tx = fx - x0;
            int x1 = x0 + 1; x0 = std::max(0, std::min(sw - 1, x0)); x1 = std::max(0, std::min(sw - 1, x1));
            const uint8_t* p00 = &src[((size_t)y0 * sw + x0) * 4]; const uint8_t* p10 = &src[((size_t)y0 * sw + x1) * 4];
            const uint8_t* p01 = &src[((size_t)y1 * sw + x0) * 4]; const uint8_t* p11 = &src[((size_t)y1 * sw + x1) * 4];
            uint8_t* d = &out[((size_t)y * dw + x) * 4];
            for (int ch = 0; ch < 4; ++ch) {
                float a = p00[ch] + (p10[ch] - p00[ch]) * tx, b = p01[ch] + (p11[ch] - p01[ch]) * tx;
                d[ch] = (uint8_t)std::lround(std::max(0.0f, std::min(255.0f, a + (b - a) * ty)));
            }
        }
    }
    return out;
}
static void EdgeBleedBgra(std::vector<uint8_t>& img, int W, int H, int px) {
    if (px <= 0) return;
    std::vector<uint8_t> filled((size_t)W * H, 0);
    std::vector<int> frontier;
    for (int i = 0; i < W * H; ++i) if (img[(size_t)i * 4 + 3] >= 8) { filled[i] = 1; frontier.push_back(i); }
    for (int step = 0; step < px; ++step) {
        std::vector<int> next;
        for (int i : frontier) {
            int x = i % W, y = i / W;
            const int nb[4][2] = { {1,0},{-1,0},{0,1},{0,-1} };
            for (int k = 0; k < 4; ++k) {
                int nx = x + nb[k][0], ny = y + nb[k][1];
                if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                int ni = ny * W + nx;
                if (filled[ni]) continue;
                filled[ni] = 1;
                memcpy(&img[(size_t)ni * 4], &img[(size_t)i * 4], 4);
                img[(size_t)ni * 4 + 3] = 0;
                next.push_back(ni);
            }
        }
        frontier.swap(next);
        if (frontier.empty()) break;
    }
}
static void SeamFillBgra(std::vector<uint8_t>& img, int W, int H) {
    // UV 岛外透明区用最近的边缘颜色填充 RGB（保留 alpha=0），避免小 mip 从 UV 岛外采到黑边
    std::vector<uint8_t> seen((size_t)W * H, 0);
    std::vector<int> q; q.reserve((size_t)W * H / 4);
    for (int i = 0; i < W * H; ++i) if (img[(size_t)i * 4 + 3] >= 8) { seen[i] = 1; q.push_back(i); }
    if (q.empty()) return;
    size_t head = 0;
    while (head < q.size()) {
        int i = q[head++];
        int x = i % W, y = i / W;
        const int nb[4][2] = { {1,0},{-1,0},{0,1},{0,-1} };
        for (int k = 0; k < 4; ++k) {
            int nx = x + nb[k][0], ny = y + nb[k][1];
            if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
            int ni = ny * W + nx;
            if (seen[ni]) continue;
            seen[ni] = 1;
            img[(size_t)ni * 4 + 0] = img[(size_t)i * 4 + 0];
            img[(size_t)ni * 4 + 1] = img[(size_t)i * 4 + 1];
            img[(size_t)ni * 4 + 2] = img[(size_t)i * 4 + 2];
            img[(size_t)ni * 4 + 3] = 0;
            q.push_back(ni);
        }
    }
}
static std::vector<uint8_t> MakeNormalPacked(const std::vector<uint8_t>& img, int W, int H, float strength, float rough, float metal) {
    std::vector<float> lum((size_t)W * H);
    for (int i = 0; i < W * H; ++i) lum[i] = (img[(size_t)i * 4 + 2] * 0.299f + img[(size_t)i * 4 + 1] * 0.587f + img[(size_t)i * 4 + 0] * 0.114f) / 255.0f;
    float k = std::max(0.2f, strength);
    uint8_t rb = (uint8_t)std::lround((1.0f - std::max(0.0f, std::min(1.0f, rough))) * 255.0f);
    uint8_t bb = (uint8_t)std::lround(std::max(0.0f, std::min(1.0f, metal)) * 255.0f);
    std::vector<uint8_t> out((size_t)W * H * 4);
    for (int y = 0; y < H; ++y) for (int x = 0; x < W; ++x) {
        int i = y * W + x;
        float xl = lum[(size_t)y * W + std::max(0, x - 1)], xr = lum[(size_t)y * W + std::min(W - 1, x + 1)];
        float yu = lum[(size_t)std::max(0, y - 1) * W + x], yd = lum[(size_t)std::min(H - 1, y + 1) * W + x];
        float nx = (xl - xr) * k, ny = (yd - yu) * k, nz = 1.0f;
        float len = sqrtf(nx * nx + ny * ny + nz * nz); if (len < 1e-6f) len = 1.0f;
        nx /= len; ny /= len;
        uint8_t* d = &out[(size_t)i * 4];
        d[0] = bb; d[1] = (uint8_t)std::lround((ny * 0.5f + 0.5f) * 255.0f); d[2] = rb; d[3] = (uint8_t)std::lround((nx * 0.5f + 0.5f) * 255.0f);
    }
    return out;
}
WTAPI int wt_export_folder(void* p, const wchar_t* folder_name, const wchar_t* root_dir, wchar_t* out_dir, int out_chars, int* out_files) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    for (auto& sl : c->model.slots) if (sl.hasDirty) FlushSlotDirty(c, sl);
    std::vector<int> painted;
    std::vector<std::wstring> paintedNames;
    auto slotAllowed = [&](int i) -> bool {
        if (c->exportSlots.empty()) return true;
        for (int e : c->exportSlots) if (e == i) return true;
        return false;
    };
    for (int i = 0; i < (int)c->model.slots.size(); ++i) {
        WtSlot& s = c->model.slots[i];
        if (!slotAllowed(i)) continue;
        bool any = false;
        for (size_t li = 1; li < s.layers.size(); ++li) if (s.layers[li].painted) { any = true; break; }
        if (any) { painted.push_back(i); paintedNames.push_back(s.name); }
    }
    if (painted.empty()) { WtSetError(c, L"还没有绘制任何内容，先画几笔再导出"); SetErrorGlobal(c->lastError); return 0; }
    std::wstring blkStem = !c->expBlkStem.empty() ? c->expBlkStem : (c->blkTemplatePath.empty() ? c->model.name : FileStem(c->blkTemplatePath));
    std::wstring folder = folder_name && folder_name[0] ? folder_name : (blkStem + L" user_skin");
    std::wstring clean;
    for (wchar_t ch : folder) {
        if (ch == L'<' || ch == L'>' || ch == L':' || ch == L'"' || ch == L'/' || ch == L'\\' || ch == L'|' || ch == L'?' || ch == L'*') ch = L'_';
        clean.push_back(ch);
    }
    while (!clean.empty() && (clean.back() == L' ' || clean.back() == L'.')) clean.pop_back();
    while (!clean.empty() && clean.front() == L' ') clean.erase(clean.begin());
    if (clean.empty()) clean = L"user_skin";
    std::wstring root = root_dir ? root_dir : L"";
    if (root.empty()) { WtSetError(c, L"未指定输出目录"); SetErrorGlobal(c->lastError); return 0; }
    std::wstring outDir = JoinPath(root, clean);
    if (!MakeDirs(outDir)) { WtSetError(c, L"无法创建目录：%s", outDir.c_str()); SetErrorGlobal(c->lastError); return 0; }
    // 导出格式：界面 0=A8R8G8B8 原始 1=DXT5 2=DXT1；转成 DDS 写出器：3=RAW 2=DXT5 1=DXT1
    int ddsFmt = c->expDdsFormat == 1 ? 2 : (c->expDdsFormat == 2 ? 1 : 3);
    int mipMode = c->expMipMode;
    float rough = c->pbrRough >= 0.0f ? c->pbrRough : 0.7f;
    float metal = c->pbrMetal;
    int files = 0;
    std::vector<std::wstring> normalNames;
    for (size_t k = 0; k < painted.size(); ++k) {
        WtSlot& s = c->model.slots[painted[k]];
        int ow = s.W, oh = s.H;
        if (c->expSize > 0) { ow = c->expSize; oh = c->expSize; }
        std::vector<uint8_t> img = ResizeBgraBox(s.comp, s.W, s.H, ow, oh);
        if (c->expBleed > 0) EdgeBleedBgra(img, ow, oh, c->expBleed);
        if (c->expSeamFill) SeamFillBgra(img, ow, oh);
        std::wstring fp = JoinPath(outDir, s.name + L".dds");
        std::wstring err;
        if (!WriteDdsFileEx(fp.c_str(), img, ow, oh, ddsFmt, mipMode, err)) { WtSetError(c, L"写出 %s 失败：%s", fp.c_str(), err.c_str()); SetErrorGlobal(c->lastError); return 0; }
        ++files;
        if (c->expNormal) {
            std::wstring ns;
            const std::wstring& stem = s.name;
            if (stem.size() > 2 && _wcsicmp(stem.c_str() + stem.size() - 2, L"_c") == 0) ns = stem.substr(0, stem.size() - 2) + L"_n";
            else ns = stem + L"_n";
            normalNames.push_back(ns);
            std::vector<uint8_t> nimg = MakeNormalPacked(img, ow, oh, c->expNormalStrength, rough, metal);
            std::wstring nfp = JoinPath(outDir, ns + L".dds");
            if (!WriteDdsFileEx(nfp.c_str(), nimg, ow, oh, ddsFmt, mipMode, err)) { WtSetError(c, L"写出法线 %s 失败：%s", nfp.c_str(), err.c_str()); SetErrorGlobal(c->lastError); return 0; }
            ++files;
        }
    }
    std::wstring blkText = BuildBlkText(c->blkTemplateText, paintedNames);
    // 写入 name:t 内部名
    {
        std::wstring inner = c->expInnerName;
        std::wstring san;
        for (wchar_t ch : inner) { if (ch == L'"' || ch == L'\'' || ch == L'\\' || ch == L'\r' || ch == L'\n' || ch == L'\t') continue; san.push_back(ch); }
        while (!san.empty() && san.front() == L' ') san.erase(san.begin());
        while (!san.empty() && san.back() == L' ') san.pop_back();
        if (san.size() > 48) san = san.substr(0, 48);
        if (san.empty()) san = L"user";
        size_t pos = blkText.find(L"name:t=");
        if (pos != std::wstring::npos) {
            size_t eol = blkText.find(L'\n', pos);
            if (eol == std::wstring::npos) eol = blkText.size();
            blkText = blkText.substr(0, pos) + L"name:t=\"" + san + L"\"" + (eol < blkText.size() ? L"\r\n" : L"") + blkText.substr(std::min(blkText.size(), eol + 1));
        }
    }
    if (c->expNormal) {
        for (size_t k = 0; k < normalNames.size() && k < painted.size(); ++k) {
            std::wstring base = paintedNames[k];
            if (base.size() > 2 && _wcsicmp(base.c_str() + base.size() - 2, L"_c") == 0) base = base.substr(0, base.size() - 2);
            blkText += L"\r\nreplace_tex{\r\n  from:t=\"" + base + L"_n*\"\r\n  to:t=\"" + normalNames[k] + L".dds\"\r\n}\r\n";
        }
    }
    std::wstring blkPath = JoinPath(outDir, blkStem + L".blk");
    if (!WriteTextFileUtf8(blkPath.c_str(), blkText)) { WtSetError(c, L"写出 BLK 失败"); SetErrorGlobal(c->lastError); return 0; }
    ++files;
    if (c->blkTemplateText.empty()) {
        std::wstring note = L"战雷涂装工坊（原生内核）导出\r\n\r\n本皮肤未使用模板 BLK，使用通用 set_tex 规则生成。\r\n将整个文件夹放入：War Thunder\\UserSkins\\ 下，游戏内 载具外观 → 涂装 → 用户涂装 选择。\r\n";
        WriteTextFileUtf8(JoinPath(outDir, L"说明.txt").c_str(), note);
    }
    if (out_dir && out_chars > 0) wcsncpy_s(out_dir, out_chars, outDir.c_str(), _TRUNCATE);
    if (out_files) *out_files = files;
    return 1;
}
WTAPI int wt_save_slot_png(void* p, int slot, const wchar_t* path) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel || slot < 0 || slot >= (int)c->model.slots.size()) return 0;
    WtSlot& s = c->model.slots[slot];
    if (s.hasDirty) FlushSlotDirty(c, s);
    return WicSavePng(path, s.comp.data(), s.W, s.H, s.W * 4) ? 1 : 0;
}
WTAPI int wt_save_png(void* p, const wchar_t* path) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->dev) return 0;
    ID3D11Texture2D* src = nullptr;
    if (c->offline) {
        src = c->texResolve;
    } else if (c->sc) {
        c->sc->GetBuffer(0, IID_PPV_ARGS(&src));
    }
    if (!src) return 0;
    D3D11_TEXTURE2D_DESC d{}; src->GetDesc(&d);
    D3D11_TEXTURE2D_DESC sd = d; sd.Usage = D3D11_USAGE_STAGING; sd.BindFlags = 0; sd.CPUAccessFlags = D3D11_CPU_ACCESS_READ; sd.MiscFlags = 0;
    ID3D11Texture2D* stg = nullptr;
    if (FAILED(c->dev->CreateTexture2D(&sd, nullptr, &stg))) { if (!c->offline) src->Release(); return 0; }
    c->dc->CopyResource(stg, src);
    D3D11_MAPPED_SUBRESOURCE ms{};
    int ok = 0;
    if (SUCCEEDED(c->dc->Map(stg, 0, D3D11_MAP_READ, 0, &ms))) {
        ok = WicSavePng(path, (const uint8_t*)ms.pData, (int)d.Width, (int)d.Height, (int)ms.RowPitch) ? 1 : 0;
        c->dc->Unmap(stg, 0);
    }
    stg->Release();
    if (!c->offline) src->Release();
    return ok;
}

WTAPI void wt_fit_view(void* p) { WtCtx* c = (WtCtx*)p; if (c && c->hasModel) { FitView(c); if (c->hwnd) RenderFrame(c); } }
WTAPI void wt_set_view(void* p, int preset) { WtCtx* c = (WtCtx*)p; if (c && c->hasModel) { SetViewPreset(c, preset); if (c->hwnd) RenderFrame(c); } }
WTAPI void wt_set_wireframe(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) { c->wireframe = on != 0; if (c->hwnd) RenderFrame(c); } }
WTAPI int wt_get_wireframe(void* p) { WtCtx* c = (WtCtx*)p; return c ? (c->wireframe ? 1 : 0) : 0; }
WTAPI float wt_get_fps(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->fps : 0; }
WTAPI int wt_get_status(void* p, wchar_t* buf, int chars) {
    WtCtx* c = (WtCtx*)p; if (!c || !buf || chars <= 0) return 0;
    std::wstring s = GetStatusText(c);
    wcsncpy_s(buf, chars, s.c_str(), _TRUNCATE);
    return (int)s.size();
}
// ---------------- 桥接模式 C 接口 ----------------
WTAPI void* wt_get_hwnd(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->hwnd : nullptr; }
WTAPI void wt_set_bridge(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) c->bridge = on != 0; }
WTAPI void wt_set_camera(void* p, float ex, float ey, float ez, float tx, float ty, float tz,
                         float ux, float uy, float uz, float fov_rad) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->extCam = true;
    c->camEye[0] = ex; c->camEye[1] = ey; c->camEye[2] = ez;
    c->camTarget[0] = tx; c->camTarget[1] = ty; c->camTarget[2] = tz;
    float ul = sqrtf(ux * ux + uy * uy + uz * uz);
    if (ul < 1e-6f) { ux = 0; uy = 1; uz = 0; ul = 1; }
    c->camUp[0] = ux / ul; c->camUp[1] = uy / ul; c->camUp[2] = uz / ul;
    c->camFov = fov_rad;
}
WTAPI int wt_set_slot_texture_rgba(void* p, int slot, int w, int h, const uint8_t* rgba, int len) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->dev || !c->hasModel || !rgba) return 0;
    if (slot < 0 || slot >= (int)c->model.slots.size()) return 0;
    if (w <= 0 || h <= 0 || w > 8192 || h > 8192) return 0;
    if ((long long)len < (long long)w * h * 4) return 0;
    WtSlot& s = c->model.slots[slot];
    if (s.tex && (s.extW != w || s.extH != h)) {
        if (s.srv) { s.srv->Release(); s.srv = nullptr; }
        s.tex->Release(); s.tex = nullptr;
    }
    if (!s.tex) {
        D3D11_TEXTURE2D_DESC td{}; td.Width = (UINT)w; td.Height = (UINT)h; td.MipLevels = 1; td.ArraySize = 1;
        td.Format = DXGI_FORMAT_B8G8R8A8_UNORM; td.SampleDesc.Count = 1; td.Usage = D3D11_USAGE_DEFAULT;
        td.BindFlags = D3D11_BIND_SHADER_RESOURCE;
        if (FAILED(c->dev->CreateTexture2D(&td, nullptr, &s.tex))) { WtSetError(c, L"创建槽位纹理失败"); return 0; }
        if (FAILED(c->dev->CreateShaderResourceView(s.tex, nullptr, &s.srv))) { s.tex->Release(); s.tex = nullptr; return 0; }
    }
    // RGBA -> BGRA，并垂直翻转：画布 y=0 是 v=1，而纹理行 0 是 v=0
    size_t n = (size_t)w * h;
    std::vector<uint8_t> tmp(n * 4);
    for (int y = 0; y < h; ++y) {
        const uint8_t* src = rgba + (size_t)(h - 1 - y) * (size_t)w * 4;
        uint8_t* dst = tmp.data() + (size_t)y * (size_t)w * 4;
        for (int x = 0; x < w; ++x) {
            dst[x * 4 + 0] = src[x * 4 + 2];
            dst[x * 4 + 1] = src[x * 4 + 1];
            dst[x * 4 + 2] = src[x * 4 + 0];
            dst[x * 4 + 3] = src[x * 4 + 3];
        }
    }
    c->dc->UpdateSubresource(s.tex, 0, nullptr, tmp.data(), (UINT)(w * 4), 0);
    s.extTex = true; s.extW = w; s.extH = h; s.hasDirty = false;
    return 1;
}
WTAPI void wt_reset_slot_texture(void* p, int slot) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->dev || !c->hasModel) return;
    if (slot < 0 || slot >= (int)c->model.slots.size()) return;
    WtSlot& s = c->model.slots[slot];
    if (s.srv) { s.srv->Release(); s.srv = nullptr; }
    if (s.tex) { s.tex->Release(); s.tex = nullptr; }
    s.extTex = false; s.extW = 0; s.extH = 0; s.hasDirty = false;
    if (!s.comp.empty()) EnsureSlotGpu(c, s);
}
WTAPI void wt_set_render_opts(void* p, int grid_on, int wire_on) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->showGrid = grid_on != 0;
    c->wireframe = wire_on != 0;
}
WTAPI void wt_set_bg_mode(void* p, int mode) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->bgMode = (mode == 1) ? 1 : (mode == 2) ? 2 : 0;
}
WTAPI void wt_set_pbr(void* p, float roughness, float metalness) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->pbrRough = roughness;
    c->pbrMetal = metalness;
}

WTAPI int wt_grab_rgba(void* p, uint8_t* out, int max_bytes, int* out_w, int* out_h) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->dev || !c->texResolve || !out) return 0;
    int W = c->W, H = c->H;
    if (W < 1 || H < 1) return 0;
    long long need = (long long)W * H * 4;
    if ((long long)max_bytes < need) return 0;
    if (!c->texGrab || c->grabW != W || c->grabH != H) {
        if (c->texGrab) { c->texGrab->Release(); c->texGrab = nullptr; }
        D3D11_TEXTURE2D_DESC sd{};
        sd.Width = (UINT)W; sd.Height = (UINT)H; sd.MipLevels = 1; sd.ArraySize = 1;
        sd.Format = DXGI_FORMAT_B8G8R8A8_UNORM; sd.SampleDesc.Count = 1;
        sd.Usage = D3D11_USAGE_STAGING; sd.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        if (FAILED(c->dev->CreateTexture2D(&sd, nullptr, &c->texGrab))) return 0;
        c->grabW = W; c->grabH = H;
    }
    c->dc->CopyResource(c->texGrab, c->texResolve);
    D3D11_MAPPED_SUBRESOURCE ms{};
    if (FAILED(c->dc->Map(c->texGrab, 0, D3D11_MAP_READ, 0, &ms))) return 0;
    for (int y = 0; y < H; ++y) {
        const uint8_t* src = (const uint8_t*)ms.pData + (size_t)y * ms.RowPitch;
        uint8_t* dst = out + (size_t)y * (size_t)W * 4;
        for (int x = 0; x < W; ++x) {
            dst[x * 4 + 0] = src[x * 4 + 2];
            dst[x * 4 + 1] = src[x * 4 + 1];
            dst[x * 4 + 2] = src[x * 4 + 0];
            dst[x * 4 + 3] = 255;
        }
    }
    c->dc->Unmap(c->texGrab, 0);
    if (out_w) *out_w = W;
    if (out_h) *out_h = H;
    return 1;
}

WTAPI void wt_render(void* p) { WtCtx* c = (WtCtx*)p; if (c) RenderFrame(c); }
WTAPI int wt_test_pick(void* p, int x, int y, float* u, float* v, int* slot) {
    WtCtx* c = (WtCtx*)p; if (!c) return 0;
    float uu = 0, vv = 0; int sl = 0;
    if (!PickPixel(c, x, y, uu, vv, sl)) return 0;
    if (u) *u = uu; if (v) *v = vv; if (slot) *slot = sl;
    return 1;
}
WTAPI int wt_test_paint_stroke(void* p, float u0, float v0, float u1, float v1) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int idx = 0; WtSlot* s = ActiveSlot(c, &idx); if (!s) return 0;
    int oldTool = c->tool; if (c->tool == WT_TOOL_LINE || c->tool == WT_TOOL_FILL || c->tool == WT_TOOL_PICK) c->tool = WT_TOOL_BRUSH;
    BeginStroke(c);
    PaintStrokeUV(c, u0, v0, u0, v0);
    PaintStrokeUV(c, u0, v0, u1, v1);
    EndStroke(c);
    c->tool = oldTool;
    return 1;
}
WTAPI int wt_test_paint_disk(void* p, float u, float v, float radius_uv) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int idx = 0; WtSlot* s = ActiveSlot(c, &idx); if (!s) return 0;
    if (s->active < 1) s->active = 1;
    BeginStroke(c);
    EnsureLayerPx(*s, s->active);
    bool eraser = (c->tool == WT_TOOL_ERASER);
    StampDisk(c, *s, s->layers[s->active], u * s->W, v * s->H, radius_uv * s->W, c->brushHard, c->brushOp, eraser);
    EndStroke(c);
    return 1;
}
WTAPI int wt_test_fill(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int idx = 0; WtSlot* s = ActiveSlot(c, &idx); if (!s) return 0;
    if (s->active < 1) s->active = 1;
    BeginStroke(c);
    WtLayer& L = s->layers[s->active];
    for (size_t i = 0; i < L.px.size(); i += 4) {
        L.px[i] = (uint8_t)std::lround(c->color[2] * 255.f);
        L.px[i + 1] = (uint8_t)std::lround(c->color[1] * 255.f);
        L.px[i + 2] = (uint8_t)std::lround(c->color[0] * 255.f);
        L.px[i + 3] = 255;
    }
    L.painted = true;
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    c->sdX0 = 0; c->sdY0 = 0; c->sdX1 = s->W; c->sdY1 = s->H; c->sdHas = true;
    EndStroke(c);
    return 1;
}

// ---------------- v2 原生桌面版扩展实现 ----------------
static inline void BlendOverPx(uint8_t* p, float r, float g, float b, float a) {
    if (a <= 0.002f) return;
    float oldA = p[3] / 255.f;
    float newA = a + oldA * (1.f - a);
    if (newA <= 0.0001f) return;
    float nr = (r * a + (p[2] / 255.f) * oldA * (1.f - a)) / newA;
    float ng = (g * a + (p[1] / 255.f) * oldA * (1.f - a)) / newA;
    float nb = (b * a + (p[0] / 255.f) * oldA * (1.f - a)) / newA;
    p[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
    p[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
    p[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
    p[3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, newA)) * 255.f);
}
static inline float Hash2(int x, int y, uint32_t seed) {
    uint32_t h = (uint32_t)x * 374761393u + (uint32_t)y * 668265263u + seed * 2246822519u;
    h = (h ^ (h >> 13)) * 1274126177u;
    h ^= h >> 16;
    return (float)(h & 0xFFFFFF) / 16777215.0f;
}
static inline float VNoise(float x, float y, uint32_t seed) {
    int xi = (int)floorf(x), yi = (int)floorf(y);
    float fx = x - xi, fy = y - yi;
    fx = fx * fx * (3.f - 2.f * fx); fy = fy * fy * (3.f - 2.f * fy);
    float a = Hash2(xi, yi, seed), b = Hash2(xi + 1, yi, seed), c2 = Hash2(xi, yi + 1, seed), d = Hash2(xi + 1, yi + 1, seed);
    return a + (b - a) * fx + (c2 - a) * fy + (a - b - c2 + d) * fx * fy;
}
static float Fbm(float x, float y, int oct, uint32_t seed) {
    float v = 0, amp = 0.5f, norm = 0;
    for (int i = 0; i < oct; ++i) {
        v += VNoise(x, y, seed + i * 101u) * amp;
        norm += amp; amp *= 0.5f; x *= 2.03f; y *= 2.03f;
    }
    return v / norm;
}

WTAPI void wt_set_white_mode(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) { c->whiteMode = on != 0; if (c->hwnd) RenderFrame(c); } }
WTAPI int wt_get_white_mode(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->whiteMode) ? 1 : 0; }
WTAPI void wt_set_grid(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) { c->showGrid = on != 0; if (c->hwnd) RenderFrame(c); } }
WTAPI int wt_get_grid(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->showGrid) ? 1 : 0; }
WTAPI int wt_get_bg_mode(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->bgMode : 0; }
WTAPI void wt_set_symmetry(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) { c->symmetry = on != 0; c->symMask = on ? 1 : 0; } }
WTAPI int wt_get_symmetry(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->symMask) ? 1 : 0; }
WTAPI void wt_set_symmetry_ex(void* p, int mask) { WtCtx* c = (WtCtx*)p; if (c) { c->symMask = mask & 7; c->symmetry = c->symMask != 0; } }
WTAPI int wt_get_symmetry_ex(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->symMask : 0; }
WTAPI void wt_set_shared_paint(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) c->sharedPaint = on != 0; }
WTAPI int wt_get_shared_paint(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->sharedPaint) ? 1 : 0; }
WTAPI void wt_set_light_mode(void* p, int mode) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->lightMode = std::max(0, std::min(2, mode));
    if (c->hwnd || c->offline) RenderFrame(c);
}
WTAPI int wt_get_light_mode(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->lightMode : 0; }
WTAPI int wt_region_count(void* p) { WtCtx* c = (WtCtx*)p; return c ? (int)c->regionTris.size() : 0; }
WTAPI int wt_region_slot_stats(void* p, int* activeSlot, int* activeFaces, int* otherFaces, int* outSlots, int* outFaces, int maxN) {
    WtCtx* c = (WtCtx*)p;
    if (activeSlot) *activeSlot = -1;
    if (activeFaces) *activeFaces = 0;
    if (otherFaces) *otherFaces = 0;
    if (!c || !c->hasModel) return 0;
    WtModel& m = c->model;
    int nslots = (int)m.slots.size();
    if (nslots <= 0) return 0;
    int as = std::max(0, std::min(nslots - 1, c->activeSlotIndex));
    if (activeSlot) *activeSlot = as;
    std::vector<int> counts(nslots, 0);
    if (!c->regionTris.empty()) {
        std::unordered_set<int> sel; sel.reserve(c->regionTris.size() * 2 + 1);
        for (int t : c->regionTris) sel.insert(t);
        for (auto& pr : m.prims) {
            if (pr.slot < 0 || pr.slot >= nslots) continue;
            int k0 = pr.idxStart / 3, k1 = (pr.idxStart + pr.idxCount) / 3;
            for (int k = k0; k < k1; ++k) if (sel.count(k)) counts[pr.slot]++;
        }
    }
    int af = counts[as], totalOther = 0;
    std::vector<std::pair<int,int>> others;
    for (int i = 0; i < nslots; ++i) if (i != as && counts[i] > 0) { others.push_back({ counts[i], i }); totalOther += counts[i]; }
    std::sort(others.begin(), others.end(), [](const std::pair<int,int>& a, const std::pair<int,int>& b) { return a.first > b.first; });
    if (activeFaces) *activeFaces = af;
    if (otherFaces) *otherFaces = totalOther;
    int lim = maxN > 0 ? maxN : 0;
    for (int i = 0; i < (int)others.size() && i < lim; ++i) {
        if (outSlots) outSlots[i] = others[i].second;
        if (outFaces) outFaces[i] = others[i].first;
    }
    return (int)others.size();
}
WTAPI int wt_region_fill(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c) return 0;
    int n = 0; bool ok = RegionFill(c);
    (void)n; (void)ok;
    if (c->hwnd) RenderFrame(c);
    return ok ? 1 : 0;
}
WTAPI void wt_region_clear(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->regionTris.clear(); c->regionDrag = false; c->regionHideOverlay = false; RebuildRegionVB(c);
    if (c->hwnd) RenderFrame(c);
}
// ===== v7：共用区检测 / 3D 共用区显示 / 点选区块 / 连通填充 =====
WTAPI int wt_shared_stats(void* p, int* totalFaces, int* sharedFaces, int* texCovered, int* texExclusive, double* texelSafeRatio, double* areaSafeRatio) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    WtModel& m = c->model;
    BuildSharedInfo(m);
    if (totalFaces) *totalFaces = m.totalFaceCount;
    if (sharedFaces) *sharedFaces = m.sharedFaceCount;
    long long cov = 0, excl = 0;
    for (auto& s : m.slots) { cov += s.stCovered; excl += s.stExclusive; }
    if (texCovered) *texCovered = (int)cov;
    if (texExclusive) *texExclusive = (int)excl;
    if (texelSafeRatio) *texelSafeRatio = m.texelSafeRatio;
    if (areaSafeRatio) *areaSafeRatio = m.areaSafeRatio;
    return 1;
}
WTAPI int wt_slot_coverage(void* p, int idx, int* covered, int* exclusive) {
    WtCtx* c = (WtCtx*)p;
    if (covered) *covered = 0;
    if (exclusive) *exclusive = 0;
    if (!c || !c->hasModel) return 0;
    WtModel& m = c->model;
    if (idx < 0 || idx >= (int)m.slots.size()) return 0;
    BuildSharedInfo(m);
    if (covered) *covered = m.slots[idx].stCovered;
    if (exclusive) *exclusive = m.slots[idx].stExclusive;
    return 1;
}
WTAPI void wt_set_shared_view(void* p, int on) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    bool v = on != 0;
    if (v == c->showShared3D) { if (c->hwnd) RenderFrame(c); return; }
    c->showShared3D = v;
    if (v && !c->sharedVBBuilt) BuildSharedVBs(c);
    if (c->hwnd) RenderFrame(c);
}
WTAPI int wt_get_shared_view(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->showShared3D) ? 1 : 0; }
WTAPI int wt_region_click(void* p, int x, int y, int mode) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int n = RegionClickSelect(c, x, y, mode < 0 ? 0 : (mode > 2 ? 2 : mode));
    c->regionHideOverlay = false; RebuildRegionVB(c);
    if (c->hwnd) RenderFrame(c);
    return n;
}
// 区块拖划选面（单面粒度，同网页版鼠标交互）：mode 0 替换（清空后加这一面）/ 1 加划 / 2 减划
WTAPI int wt_region_paint(void* p, int x, int y, int mode) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    c->regionMode = mode < 0 ? 0 : (mode > 2 ? 2 : mode);
    if (c->regionMode == 0) c->regionTris.clear();
    c->regionHideOverlay = false;
    RegionPaintAtPixel(c, x, y);
    RebuildRegionVB(c);
    if (c->hwnd) RenderFrame(c);
    return (int)c->regionTris.size();
}
WTAPI int wt_flood_fill(void* p, int x, int y, float tol) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    float u, v; int slot;
    if (!PickPixel(c, x, y, u, v, slot)) return 0;
    int n = FloodFillUV(c, slot, u, v, tol);
    if (c->hwnd) RenderFrame(c);
    return n;
}
WTAPI void wt_set_export_filter(void* p, const int* slots, int n) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->exportSlots.clear();
    if (slots && n > 0) c->exportSlots.assign(slots, slots + n);
}
static bool CommitDecalEdit(WtCtx* c);
WTAPI void wt_set_etch_color(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) c->etchColor = on != 0; }
WTAPI int wt_get_etch_color(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->etchColor) ? 1 : 0; }
WTAPI int wt_decal_place_dup(void* p, int i) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return -1;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx);
    if (!s || i < 0 || i >= (int)s->decals.size()) return -1;
    WtDecalPlace cp = s->decals[i];
    cp.cx += std::max(8.0f, cp.widthPx * 0.22f);
    cp.cy += std::max(4.0f, cp.widthPx * 0.08f);
    cp.hidden = false;
    if (cp.cx > s->W - 2) cp.cx = std::max(2.0f, cp.cx - s->W);
    if (cp.cy > s->H - 2) cp.cy = std::max(2.0f, cp.cy - s->H);
    s->decals.push_back(cp);
    CommitDecalEdit(c);
    return (int)s->decals.size() - 1;
}
WTAPI int wt_get_hover_uv(void* p, float* u, float* v, int* slot) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hovering) return 0;
    if (u) *u = c->hoverU; if (v) *v = c->hoverV; if (slot) *slot = c->lastSlot >= 0 ? c->lastSlot : c->activeSlotIndex;
    return 1;
}

static void ComputeDecalPalette(const std::vector<uint8_t>& px, int W, int H, float* palIn, float* palOut) {
    palIn[0] = palIn[1] = palIn[2] = 1.0f; palOut[0] = palOut[1] = palOut[2] = 0.07f;
    if (W < 1 || H < 1 || px.size() < (size_t)W * H * 4) return;
    auto luma = [](float r, float g, float b) { return 0.2126f * r + 0.7152f * g + 0.0722f * b; };
    struct Buck { int n = 0; double r = 0, g = 0, b = 0; };
    std::unordered_map<int, Buck> bs, es;
    for (int y = 0; y < H; ++y) for (int x = 0; x < W; ++x) {
        const uint8_t* p = &px[((size_t)y * W + x) * 4];
        if (p[3] < 40) continue;
        int key = ((p[2] >> 4) << 8) | ((p[1] >> 4) << 4) | (p[0] >> 4);
        Buck& b = bs[key]; ++b.n; b.r += p[2]; b.g += p[1]; b.b += p[0];
        bool edge = false;
        for (int dy = -2; dy <= 2 && !edge; ++dy) for (int dx = -2; dx <= 2; ++dx) {
            int qx = x + dx, qy = y + dy;
            if (qx < 0 || qy < 0 || qx >= W || qy >= H || px[((size_t)qy * W + qx) * 4 + 3] < 40) { edge = true; break; }
        }
        if (edge) { Buck& e = es[key]; ++e.n; e.r += p[2]; e.g += p[1]; e.b += p[0]; }
    }
    if (bs.empty()) return;
    int mainKey = -1, mainN = -1;
    for (auto& kv : bs) if (kv.second.n > mainN) { mainN = kv.second.n; mainKey = kv.first; }
    if (mainKey < 0) return;
    Buck& mb = bs[mainKey];
    float mr = (float)(mb.r / mb.n / 255.0), mg = (float)(mb.g / mb.n / 255.0), mbl = (float)(mb.b / mb.n / 255.0);
    palIn[0] = mr; palIn[1] = mg; palIn[2] = mbl;
    auto dist3 = [](float r, float g, float b, float r2, float g2, float b2) { return sqrtf((r - r2) * (r - r2) + (g - g2) * (g - g2) + (b - b2) * (b - b2)); };
    float bestD = 0.133f; bool found = false; float orr = mr, og = mg, ob = mbl;
    for (auto& kv : es) {
        Buck& e = kv.second; if (e.n < 4) continue;
        float r = (float)(e.r / e.n / 255.0), g = (float)(e.g / e.n / 255.0), b = (float)(e.b / e.n / 255.0);
        float d = dist3(r, g, b, mr, mg, mbl);
        if (d > bestD) { bestD = d; orr = r; og = g; ob = b; found = true; }
    }
    if (!found) {
        float bestScore = 1e9f; float bestL = 1e9f;
        for (auto& kv : bs) {
            Buck& e = kv.second; if (kv.first == mainKey) continue;
            float r = (float)(e.r / e.n / 255.0), g = (float)(e.g / e.n / 255.0), b = (float)(e.b / e.n / 255.0);
            float d = dist3(r, g, b, mr, mg, mbl);
            if (d <= 0.133f) continue;
            float l = luma(r, g, b);
            if (l < bestL - 0.001f || (fabsf(l - bestL) <= 0.001f && e.n > 0)) { bestL = l; orr = r; og = g; ob = b; found = true; }
        }
    }
    palOut[0] = orr; palOut[1] = og; palOut[2] = ob;
}
WTAPI int wt_decal_load(void* p, const wchar_t* path) {
    WtCtx* c = (WtCtx*)p; if (!c || !path) return 0;
    std::vector<uint8_t> raw;
    if (!ReadWholeFile(path, raw) || raw.empty()) { WtSetError(c, L"无法读取贴花图片"); SetErrorGlobal(c->lastError); return 0; }
    int W = 0, H = 0; std::vector<uint8_t> bgra;
    if (!WicDecode(raw.data(), raw.size(), W, H, bgra) || W < 1 || H < 1) { WtSetError(c, L"贴花图片解码失败（支持 PNG / JPG）"); SetErrorGlobal(c->lastError); return 0; }
    if (W > 2048 || H > 2048) { // 限制尺寸，避免超大图
        WtSetError(c, L"贴花图片过大（最大 2048×2048）"); SetErrorGlobal(c->lastError); return 0;
    }
    c->decalW = W; c->decalH = H; c->decalPx = std::move(bgra);
    ComputeDecalPalette(c->decalPx, W, H, c->decalPalIn, c->decalPalOut);
    c->decalTintIn[0] = c->decalPalIn[0]; c->decalTintIn[1] = c->decalPalIn[1]; c->decalTintIn[2] = c->decalPalIn[2];
    c->decalTintOut[0] = c->decalPalOut[0]; c->decalTintOut[1] = c->decalPalOut[1]; c->decalTintOut[2] = c->decalPalOut[2];
    c->decalTintMode = 0;
    return 1;
}
WTAPI int wt_decal_has(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->decalW > 0 && !c->decalPx.empty()) ? 1 : 0; }
WTAPI void wt_decal_set_rot(void* p, float deg) { WtCtx* c = (WtCtx*)p; if (c) c->decalRotDeg = fmodf(deg, 360.0f); if (c && c->decalRotDeg < 0) c->decalRotDeg += 360.0f; }
WTAPI float wt_decal_get_rot(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->decalRotDeg : 0.0f; }

WTAPI void wt_stroke_begin(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    if (!c->strokeActive) BeginStroke(c);
}
WTAPI void wt_stroke_uv(void* p, float u0, float v0, float u1, float v1) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    if (!c->strokeActive) BeginStroke(c);
    int idx = 0; WtSlot* sp = ActiveSlot(c, &idx); if (!sp) return;
    PaintStrokeUV(c, u0, v0, u1, v1);
    FlushSlotDirty(c, *sp);
    if (c->hwnd && c->autoRender) RenderFrame(c);
}
WTAPI void wt_set_auto_render(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) c->autoRender = on != 0; }
WTAPI int wt_layer_thumb_bgra(void* p, int idx, uint8_t* out, int tw, int th) {
    WtCtx* c = (WtCtx*)p; if (!c || !out || tw < 1 || th < 1) return 0;
    int sidx = 0; WtSlot* sp = ActiveSlot(c, &sidx); if (!sp) return 0;
    WtSlot& s = *sp;
    int W = s.W, H = s.H;
    if (W < 1 || H < 1) return 0;
    const uint8_t* src = nullptr;
    if (idx <= 0) src = s.base.size() == (size_t)W * H * 4 ? s.base.data() : nullptr;
    else if (idx < (int)s.layers.size() && s.layers[idx].px.size() == (size_t)W * H * 4) src = s.layers[idx].px.data();
    for (int ty = 0; ty < th; ++ty) {
        int sy0 = ty * H / th, sy1 = std::max(sy0 + 1, (ty + 1) * H / th);
        for (int tx = 0; tx < tw; ++tx) {
            int sx0 = tx * W / tw, sx1 = std::max(sx0 + 1, (tx + 1) * W / tw);
            float r = 0, g = 0, b = 0, a = 0;
            if (src) {
                for (int y = sy0; y < sy1; ++y) for (int x = sx0; x < sx1; ++x) {
                    const uint8_t* q = &src[((size_t)y * W + x) * 4];
                    float qa = q[3] / 255.f;
                    b += q[0] * qa; g += q[1] * qa; r += q[2] * qa; a += qa;
                }
                float n = (float)(sy1 - sy0) * (float)(sx1 - sx0);
                a /= n; if (a > 0.0001f) { r /= (a * n); g /= (a * n); b /= (a * n); }
            }
            uint8_t* o = &out[((size_t)ty * tw + tx) * 4];
            o[0] = (uint8_t)std::lround(std::max(0.f, std::min(255.f, b)));
            o[1] = (uint8_t)std::lround(std::max(0.f, std::min(255.f, g)));
            o[2] = (uint8_t)std::lround(std::max(0.f, std::min(255.f, r)));
            o[3] = (uint8_t)std::lround(std::max(0.f, std::min(1.f, a)) * 255.f);
        }
    }
    return 1;
}
WTAPI void wt_stroke_end(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->strokeActive) return;
    EndStroke(c);
    if (c->hwnd) RenderFrame(c);
}
WTAPI int wt_stroke_active(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->strokeActive) ? 1 : 0; }
WTAPI void wt_fill_active(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int idx = 0; WtSlot* sp = ActiveSlot(c, &idx); if (!sp) return;
    WtSlot& s = *sp;
    if (s.active < 1) s.active = 1;
    EnsureLayerPx(s, s.active);
    BeginStroke(c);
    WtLayer& L = s.layers[s.active];
    for (size_t pi = 0, i = 0; i < L.px.size(); i += 4, ++pi) {
        if (!s.sel.empty() && pi < s.sel.size() && s.sel[pi] == 0) continue;
        L.px[i] = (uint8_t)std::lround(c->color[2] * 255.f);
        L.px[i + 1] = (uint8_t)std::lround(c->color[1] * 255.f);
        L.px[i + 2] = (uint8_t)std::lround(c->color[0] * 255.f);
        L.px[i + 3] = 255;
    }
    L.painted = true;
    MarkSlotDirty(s, 0, 0, s.W, s.H);
    c->sdX0 = 0; c->sdY0 = 0; c->sdX1 = s.W; c->sdY1 = s.H; c->sdHas = true;
    EndStroke(c);
    if (c->hwnd) RenderFrame(c);
}
WTAPI int wt_grab_slot_bgra(void* p, int slot, uint8_t* out, int max_bytes, int* w, int* h) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->hasModel || slot < 0 || slot >= (int)c->model.slots.size()) return 0;
    WtSlot& s = c->model.slots[slot];
    if (s.hasDirty) FlushSlotDirty(c, s);
    long long need = (long long)s.W * s.H * 4;
    if (w) *w = s.W; if (h) *h = s.H;
    if (!out || (long long)max_bytes < need) return 0;
    memcpy(out, s.comp.data(), (size_t)need);
    return 1;
}
WTAPI int wt_effect(void* p, int kind, float strength) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int idx = 0; WtSlot* sp = ActiveSlot(c, &idx); if (!sp) return 0;
    WtSlot& s = *sp;
    if (s.active < 1) s.active = 1;
    EnsureLayerPx(s, s.active);
    BeginStroke(c);
    WtLayer& L = s.layers[s.active];
    strength = std::max(0.05f, std::min(1.0f, strength));
    int W = s.W, H = s.H;
    // 只作用于当前区块选区：把选中的三角形按 UV 光栅化成该槽位的遮罩
    std::vector<uint8_t> regionMask;
    if (c->effectRegionOnly) {
        if (c->regionTris.empty()) return 0;
        regionMask.assign((size_t)W * H, 0);
        std::unordered_map<int, int> want; for (int t : c->regionTris) want[t] = 1;
        WtModel& m = c->model;
        int hitCount = 0;
        for (auto& pr : m.prims) {
            if (pr.slot != idx) continue;
            int k0 = pr.idxStart / 3, k1 = (pr.idxStart + pr.idxCount) / 3;
            for (int tri = k0; tri < k1; ++tri) {
                if (!want.count(tri)) continue;
                size_t b = (size_t)tri * 3;
                if (b + 2 >= m.indices.size()) continue;
                const WtVertex& A = m.verts[m.indices[b]]; const WtVertex& B = m.verts[m.indices[b + 1]]; const WtVertex& D = m.verts[m.indices[b + 2]];
                float x0 = A.u * W, y0 = A.v * H, x1 = B.u * W, y1 = B.v * H, x2 = D.u * W, y2 = D.v * H;
                int bx0 = std::max(0, (int)floorf(std::min(x0, std::min(x1, x2)))), bx1 = std::min(W - 1, (int)ceilf(std::max(x0, std::max(x1, x2))));
                int by0 = std::max(0, (int)floorf(std::min(y0, std::min(y1, y2)))), by1 = std::min(H - 1, (int)ceilf(std::max(y0, std::max(y1, y2))));
                float den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2);
                if (fabsf(den) < 1e-9f) continue;
                for (int y = by0; y <= by1; ++y) {
                    float py = y + 0.5f;
                    for (int x = bx0; x <= bx1; ++x) {
                        float px = x + 0.5f;
                        float w0 = ((y1 - y2) * (px - x2) + (x2 - x1) * (py - y2)) / den;
                        float w1 = ((y2 - y0) * (px - x2) + (x0 - x2) * (py - y2)) / den;
                        float w2 = 1.0f - w0 - w1;
                        if (w0 >= -0.002f && w1 >= -0.002f && w2 >= -0.002f) regionMask[(size_t)y * W + x] = 1;
                    }
                }
                ++hitCount;
            }
        }
        if (hitCount == 0) return 0;
    }
    auto inSel = [&](int x, int y) -> bool {
        size_t i = (size_t)y * W + x;
        if (!s.sel.empty() && s.sel[i] == 0) return false;
        if (!regionMask.empty() && !regionMask[i]) return false;
        return true;
    };
    if (kind == 0) {
        /* 泥尘：低洼处成片积灰 + 细颗粒 */
        for (int y = 0; y < H; ++y) for (int x = 0; x < W; ++x) {
            if (!inSel(x, y)) continue;
            float n = Fbm(x * 0.010f, y * 0.010f, 4, 1337u);
            float f = VNoise(x * 0.35f, y * 0.35f, 77u);
            float m = std::max(0.0f, (n - 0.46f) / 0.34f); m = std::min(1.0f, m); m = m * m * (3.f - 2.f * m);
            float a = (m * 0.52f + (f > 0.72f ? (f - 0.72f) * 1.1f * m : 0.f) + (f > 0.86f ? 0.10f : 0.f)) * strength;
            if (a <= 0.004f) continue;
            float tone = VNoise(x * 0.06f, y * 0.06f, 21u);
            float r = 0.23f + 0.14f * tone, g = 0.18f + 0.11f * tone, b = 0.13f + 0.08f * tone;
            uint8_t* px = &L.px[((size_t)y * W + x) * 4];
            BlendOverPx(px, r, g, b, std::min(0.85f, a));
        }
    } else if (kind == 1) {
        /* 锈迹：脊状噪声形成的斑驳锈斑与暗点 */
        for (int y = 0; y < H; ++y) for (int x = 0; x < W; ++x) {
            if (!inSel(x, y)) continue;
            float n = Fbm(x * 0.008f, y * 0.008f, 4, 4242u);
            float ridge = 1.0f - fabsf(2.0f * Fbm(x * 0.020f, y * 0.020f, 3, 900u) - 1.0f);
            float m = (n - 0.50f) / 0.28f; m = std::max(0.0f, std::min(1.0f, m));
            float a = m * (0.25f + 0.55f * ridge) * strength;
            float speck = VNoise(x * 0.42f, y * 0.42f, 5u);
            if (speck > 0.80f && m > 0.15f) a += (speck - 0.80f) * 1.6f * strength;
            if (a <= 0.004f) continue;
            float t = VNoise(x * 0.05f, y * 0.05f, 333u);
            float r = 0.34f + 0.22f * t, g = 0.15f + 0.14f * t, b = 0.06f + 0.07f * t;
            if (ridge > 0.85f) a *= 0.75f;
            uint8_t* px = &L.px[((size_t)y * W + x) * 4];
            BlendOverPx(px, r, g, b, std::min(0.88f, a));
        }
    } else if (kind == 2) {
        /* 划痕：随机细长浅色擦痕 + 少量深色划痕 */
        uint32_t seed = 777u;
        int count = (int)(strength * (W + H) * 0.40f);
        for (int i = 0; i < count; ++i) {
            float rx = Hash2(i, 1, seed), ry = Hash2(i, 2, seed), ra = Hash2(i, 3, seed), rl = Hash2(i, 4, seed), rw = Hash2(i, 5, seed);
            float x = rx * W, y = ry * H;
            float ang = (Hash2(i, 6, seed) - 0.5f) * 2.4f + (Hash2(i, 7, seed) < 0.65f ? 0.0f : 0.85f);
            float len = 18.0f + rl * rl * (float)std::min(W, H) * 0.24f;
            int steps = (int)len;
            float dx = cosf(ang), dy = sinf(ang);
            bool dark = Hash2(i, 8, seed) < 0.28f;
            float alpha = (0.05f + rw * 0.20f) * (dark ? 1.25f : 1.0f) * strength;
            float rr = dark ? 0.13f : 0.74f, gg = dark ? 0.13f : 0.76f, bb = dark ? 0.14f : 0.80f;
            for (int t = 0; t < steps; ++t) {
                int px0 = (int)(x + dx * t), py0 = (int)(y + dy * t);
                float fall = 1.0f - (float)t / (float)steps * 0.55f;
                for (int oy = 0; oy <= (rw > 0.8f ? 1 : 0); ++oy) for (int ox = 0; ox <= (rw > 0.8f ? 1 : 0); ++ox) {
                    int qx = px0 + ox, qy = py0 + oy;
                    if (qx < 0 || qy < 0 || qx >= W || qy >= H) continue;
                    if (!inSel(qx, qy)) continue;
                    BlendOverPx(&L.px[((size_t)qy * W + qx) * 4], rr, gg, bb, alpha * fall);
                }
            }
        }
    } else if (kind == 3) {
        /* 流挂 / 雨痕：从上往下的深色细长水渍 */
        uint32_t seed = 2024u;
        int count = (int)(strength * W / 11.0f);
        for (int i = 0; i < count; ++i) {
            float x = Hash2(i, 11, seed) * W;
            float y0 = Hash2(i, 12, seed) * H * 0.7f;
            float len = (60.0f + Hash2(i, 13, seed) * 0.22f * H) * (0.5f + strength);
            float wd = 1.0f + Hash2(i, 14, seed) * 2.6f;
            float a0 = (0.12f + Hash2(i, 15, seed) * 0.20f) * strength;
            float wob = (Hash2(i, 16, seed) - 0.5f) * 0.05f;
            int steps = (int)len;
            for (int t = 0; t < steps; ++t) {
                float yy = y0 + t;
                if (yy < 0 || yy >= H) continue;
                float xx = x + sinf(t * 0.05f) * wob * 40.0f;
                float fall = 1.0f - (float)t / (float)steps; fall *= fall;
                float a = a0 * fall;
                if (a < 0.004f) continue;
                for (int ox = 0; ox < (int)wd; ++ox) {
                    int qx = (int)xx + ox;
                    if (qx < 0 || qx >= W) continue;
                    if (!inSel(qx, (int)yy)) continue;
                    BlendOverPx(&L.px[((size_t)(int)yy * W + qx) * 4], 0.10f, 0.095f, 0.085f, a);
                }
            }
        }
    } else if (kind == 4) {
        /* 烟熏/积碳：排气口周围的大片暗色烟灰 + 细颗粒炭点 */
        for (int y = 0; y < H; ++y) for (int x = 0; x < W; ++x) {
            if (!inSel(x, y)) continue;
            float n = Fbm(x * 0.007f, y * 0.007f, 4, 5150u);
            float n2 = Fbm(x * 0.03f, y * 0.03f, 3, 808u);
            float m = (n * 0.75f + n2 * 0.25f - 0.42f) / 0.38f;
            m = std::max(0.0f, std::min(1.0f, m)); m = m * m * (3.f - 2.f * m);
            float a = m * 0.62f * strength;
            float sp = VNoise(x * 0.5f, y * 0.5f, 99u);
            if (sp > 0.82f && m > 0.12f) a += (sp - 0.82f) * 1.4f * strength;
            if (a <= 0.004f) continue;
            float tone = VNoise(x * 0.09f, y * 0.09f, 42u);
            float v = 0.045f + 0.075f * tone;
            BlendOverPx(&L.px[((size_t)y * W + x) * 4], v, v * 0.96f, v * 0.9f, std::min(0.9f, a));
        }
    } else {
        /* 掉漆/磨损：不规则小片漆面剥落，露出深色底漆/金属 */
        uint32_t seed = 31337u;
        int count = (int)(strength * (float)(W * H) / 520.0f) + 6;
        for (int i = 0; i < count; ++i) {
            float rx = Hash2(i, 21, seed), ry = Hash2(i, 22, seed), rr = Hash2(i, 23, seed), ra = Hash2(i, 24, seed);
            float cx = rx * W, cy = ry * H;
            float rad = 1.4f + rr * rr * 5.5f * (0.5f + strength);
            float ang = ra * 6.2831853f;
            float aspect = 0.45f + Hash2(i, 25, seed) * 0.9f;
            int bx0 = std::max(0, (int)(cx - rad * 1.5f)), bx1 = std::min(W - 1, (int)(cx + rad * 1.5f));
            int by0 = std::max(0, (int)(cy - rad * 1.5f)), by1 = std::min(H - 1, (int)(cy + rad * 1.5f));
            float cs = cosf(ang), sn = sinf(ang);
            for (int y = by0; y <= by1; ++y) for (int x = bx0; x <= bx1; ++x) {
                if (!inSel(x, y)) continue;
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float lx = dx * cs + dy * sn, ly = (-dx * sn + dy * cs) * aspect;
                float d = sqrtf(lx * lx + ly * ly);
                float n = VNoise(x * 0.42f, y * 0.42f, 71u);
                float edge = rad * (0.72f + 0.55f * n);
                if (d > edge) continue;
                float a = std::min(1.0f, (1.0f - d / edge) * 3.2f) * (0.55f + 0.4f * strength);
                uint8_t* px = &L.px[((size_t)y * W + x) * 4];
                BlendOverPx(px, 0.12f, 0.10f, 0.085f, a);
                if (d > edge * 0.72f) BlendOverPx(px, 0.58f, 0.56f, 0.52f, a * 0.35f);
            }
        }
    }
    L.painted = true;
    MarkSlotDirty(s, 0, 0, W, H);
    c->sdX0 = 0; c->sdY0 = 0; c->sdX1 = W; c->sdY1 = H; c->sdHas = true;
    EndStroke(c);
    if (c->hwnd) RenderFrame(c);
    return 1;
}
WTAPI int wt_layer_duplicate(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return -1;
    int idx = 0; WtSlot* sp = ActiveSlot(c, &idx); if (!sp) return -1;
    WtSlot& s = *sp;
    if (s.active < 1) s.active = 1;
    EnsureLayerPx(s, s.active);
    WtLayer L = s.layers[s.active];
    s.layers.push_back(std::move(L));
    s.active = (int)s.layers.size() - 1;
    MarkSlotDirty(s, 0, 0, s.W, s.H);
    if (c->hwnd) RenderFrame(c);
    return s.active;
}
WTAPI void wt_layer_flip(void* p, int axis) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int idx = 0; WtSlot* sp = ActiveSlot(c, &idx); if (!sp) return;
    WtSlot& s = *sp;
    if (s.active < 1) return;
    EnsureLayerPx(s, s.active);
    BeginStroke(c);
    WtLayer& L = s.layers[s.active];
    int W = s.W, H = s.H;
    if (axis == 0) {
        for (int y = 0; y < H; ++y) for (int x = 0; x < W / 2; ++x) {
            uint8_t* a = &L.px[((size_t)y * W + x) * 4];
            uint8_t* b = &L.px[((size_t)y * W + (W - 1 - x)) * 4];
            for (int k = 0; k < 4; ++k) std::swap(a[k], b[k]);
        }
    } else {
        for (int y = 0; y < H / 2; ++y) for (int x = 0; x < W; ++x) {
            uint8_t* a = &L.px[((size_t)y * W + x) * 4];
            uint8_t* b = &L.px[((size_t)(H - 1 - y) * W + x) * 4];
            for (int k = 0; k < 4; ++k) std::swap(a[k], b[k]);
        }
    }
    MarkSlotDirty(s, 0, 0, W, H);
    c->sdX0 = 0; c->sdY0 = 0; c->sdX1 = W; c->sdY1 = H; c->sdHas = true;
    EndStroke(c);
    if (c->hwnd) RenderFrame(c);
}

// ---------------- v3 功能全面移植扩展 ----------------
WTAPI int wt_undo_count(void* p) { WtCtx* c = (WtCtx*)p; return c ? (int)c->undoStack.size() : 0; }

WTAPI void wt_orbit(void* p, float dyaw, float dpitch) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    c->yaw += dyaw;
    c->pitch = std::max(-1.5f, std::min(1.5f, c->pitch + dpitch));
    if (c->hwnd) RenderFrame(c);
}

WTAPI int wt_layer_move(void* p, int idx, int dir) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return -1;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s) return -1;
    int n = (int)s->layers.size();
    int ni = idx + dir;
    if (idx < 1 || idx >= n || ni < 1 || ni >= n) return -1;
    std::swap(s->layers[idx], s->layers[ni]);
    if (s->active == idx) s->active = ni; else if (s->active == ni) s->active = idx;
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    if (c->hwnd) RenderFrame(c);
    return ni;
}

WTAPI int wt_layer_merge_down(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s) return 0;
    int n = (int)s->layers.size();
    if (idx < 1 || idx >= n) return 0;
    EnsureLayerPx(*s, idx);
    WtLayer& src = s->layers[idx];
    int target = idx - 1;
    int W = s->W, H = s->H;
    float op = src.opacity;
    if (target == 0) {
        for (size_t i = 0; i < src.px.size(); i += 4) {
            float a = (src.px[i + 3] / 255.f) * op;
            if (a <= 0.001f) continue;
            float sb = src.px[i] / 255.f, sg = src.px[i + 1] / 255.f, sr = src.px[i + 2] / 255.f;
            float db = s->base[i] / 255.f, dg = s->base[i + 1] / 255.f, dr = s->base[i + 2] / 255.f;
            s->base[i] = (uint8_t)std::lround((sb * a + db * (1.f - a)) * 255.f);
            s->base[i + 1] = (uint8_t)std::lround((sg * a + dg * (1.f - a)) * 255.f);
            s->base[i + 2] = (uint8_t)std::lround((sr * a + dr * (1.f - a)) * 255.f);
            s->base[i + 3] = 255;
        }
    } else {
        EnsureLayerPx(*s, target);
        WtLayer& dst = s->layers[target];
        for (size_t i = 0; i < src.px.size(); i += 4) {
            float sa = (src.px[i + 3] / 255.f) * op;
            if (sa <= 0.001f) continue;
            float sr = src.px[i + 2] / 255.f, sg = src.px[i + 1] / 255.f, sb = src.px[i] / 255.f;
            float da = dst.px[i + 3] / 255.f;
            float bl = (dst.px[i + 3] == 0) ? 0.f : 1.f; // 目标空像素直接覆盖
            float na = sa + da * (1.f - sa);
            if (na <= 0.0001f) continue;
            float nr = (sr * sa + dst.px[i + 2] / 255.f * da * (1.f - sa)) / na;
            float ng = (sg * sa + dst.px[i + 1] / 255.f * da * (1.f - sa)) / na;
            float nb = (sb * sa + dst.px[i] / 255.f * da * (1.f - sa)) / na;
            dst.px[i] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nb)) * 255.f);
            dst.px[i + 1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, ng)) * 255.f);
            dst.px[i + 2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, nr)) * 255.f);
            dst.px[i + 3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, na)) * 255.f);
            (void)bl;
        }
        dst.painted = dst.painted || src.painted;
    }
    s->layers.erase(s->layers.begin() + idx);
    if (s->layers.size() < 2) { WtLayer L; L.visible = true; L.opacity = 1.0f; s->layers.push_back(std::move(L)); }
    s->active = std::max(1, std::min((int)s->layers.size() - 1, target >= 1 ? target : 1));
    if (s->solo >= (int)s->layers.size()) s->solo = -1;
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    if (c->hwnd) RenderFrame(c);
    return 1;
}

WTAPI void wt_layer_clear(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 1 || idx >= (int)s->layers.size()) return;
    s->active = idx;
    EnsureLayerPx(*s, idx);
    BeginStroke(c);
    WtLayer& L = s->layers[s->active];
    std::fill(L.px.begin(), L.px.end(), 0);
    L.painted = false;
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    c->sdX0 = 0; c->sdY0 = 0; c->sdX1 = s->W; c->sdY1 = s->H; c->sdHas = true;
    EndStroke(c);
    if (c->hwnd) RenderFrame(c);
}

WTAPI void wt_layer_set_blend(void* p, int idx, int mode) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 1 || idx >= (int)s->layers.size()) return;
    s->layers[idx].blend = std::max(0, std::min(11, mode)); // 11 = 相加（lighter）
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    if (c->hwnd) RenderFrame(c);
}
WTAPI int wt_layer_get_blend(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 0 || idx >= (int)s->layers.size()) return 0;
    return s->layers[idx].blend;
}
WTAPI void wt_layer_set_alpha_lock(void* p, int idx, int on) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 1 || idx >= (int)s->layers.size()) return;
    s->layers[idx].alphaLock = on != 0;
}
WTAPI int wt_layer_get_alpha_lock(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 0 || idx >= (int)s->layers.size()) return 0;
    return s->layers[idx].alphaLock ? 1 : 0;
}
WTAPI void wt_layer_set_solo(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s) return;
    if (idx >= 1 && idx < (int)s->layers.size()) s->solo = (s->solo == idx) ? -1 : idx;
    else s->solo = -1;
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    if (c->hwnd) RenderFrame(c);
}
WTAPI int wt_layer_get_solo(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return -1;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); return s ? s->solo : -1;
}

WTAPI int wt_layer_blur(void* p, float radius) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s) return 0;
    if (s->active < 1) s->active = 1;
    EnsureLayerPx(*s, s->active);
    int r = std::max(1, std::min(60, (int)std::lround(radius)));
    int W = s->W, H = s->H;
    BeginStroke(c);
    WtLayer& L = s->layers[s->active];
    std::vector<float> a((size_t)W * H * 4), b((size_t)W * H * 4);
    for (size_t i = 0, j = 0; i < L.px.size(); i += 4, j += 4) {
        float al = L.px[i + 3] / 255.f;
        a[j] = (L.px[i] / 255.f) * al; a[j + 1] = (L.px[i + 1] / 255.f) * al; a[j + 2] = (L.px[i + 2] / 255.f) * al; a[j + 3] = al;
    }
    auto hpass = [&](const std::vector<float>& in, std::vector<float>& outv) {
        for (int y = 0; y < H; ++y) {
            int row = y * W * 4;
            float acc[4] = { 0, 0, 0, 0 };
            int n = 2 * r + 1;
            for (int k = -r; k <= r; ++k) {
                int x = std::max(0, std::min(W - 1, k));
                for (int ch = 0; ch < 4; ++ch) acc[ch] += in[row + x * 4 + ch];
            }
            for (int x = 0; x < W; ++x) {
                for (int ch = 0; ch < 4; ++ch) outv[row + x * 4 + ch] = acc[ch] / n;
                int xo = std::max(0, std::min(W - 1, x - r)), xi = std::max(0, std::min(W - 1, x + r + 1));
                for (int ch = 0; ch < 4; ++ch) acc[ch] += in[row + xi * 4 + ch] - in[row + xo * 4 + ch];
            }
        }
    };
    auto vpass = [&](const std::vector<float>& in, std::vector<float>& outv) {
        for (int x = 0; x < W; ++x) {
            float acc[4] = { 0, 0, 0, 0 };
            int n = 2 * r + 1;
            for (int k = -r; k <= r; ++k) {
                int y = std::max(0, std::min(H - 1, k));
                for (int ch = 0; ch < 4; ++ch) acc[ch] += in[((size_t)y * W + x) * 4 + ch];
            }
            for (int y = 0; y < H; ++y) {
                for (int ch = 0; ch < 4; ++ch) outv[((size_t)y * W + x) * 4 + ch] = acc[ch] / n;
                int yo = std::max(0, std::min(H - 1, y - r)), yi = std::max(0, std::min(H - 1, y + r + 1));
                for (int ch = 0; ch < 4; ++ch) acc[ch] += in[((size_t)yi * W + x) * 4 + ch] - in[((size_t)yo * W + x) * 4 + ch];
            }
        }
    };
    for (int it = 0; it < 2; ++it) { hpass(a, b); vpass(b, a); }
    for (int i = 0; i < W * H; ++i) {
        if (!s->sel.empty() && s->sel[(size_t)i] == 0) continue;
        float al = std::max(0.f, std::min(1.f, a[i * 4 + 3]));
        uint8_t* px = &L.px[(size_t)i * 4];
        if (al <= 0.001f) { px[0] = px[1] = px[2] = px[3] = 0; continue; }
        px[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, a[i * 4] / al)) * 255.f);
        px[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, a[i * 4 + 1] / al)) * 255.f);
        px[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, a[i * 4 + 2] / al)) * 255.f);
        px[3] = (uint8_t)std::lround(al * 255.f);
    }
    L.painted = true;
    MarkSlotDirty(*s, 0, 0, W, H);
    c->sdX0 = 0; c->sdY0 = 0; c->sdX1 = W; c->sdY1 = H; c->sdHas = true;
    EndStroke(c);
    if (c->hwnd) RenderFrame(c);
    return 1;
}

WTAPI int wt_import_slot_bgra(void* p, int slot, int w, int h, const uint8_t* bgra) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel || !bgra) return 0;
    if (slot < 0 || slot >= (int)c->model.slots.size()) return 0;
    WtSlot& s = c->model.slots[slot];
    if (w != s.W || h != s.H) return 0;
    s.base.assign(bgra, bgra + (size_t)w * h * 4);
    s.layers.clear();
    WtLayer base; base.visible = true; base.opacity = 1.0f; base.painted = false;
    s.layers.push_back(std::move(base));
    WtLayer paint; paint.visible = true; paint.opacity = 1.0f; paint.painted = false;
    s.layers.push_back(std::move(paint));
    s.active = 1; s.solo = -1;
    MarkSlotDirty(s, 0, 0, s.W, s.H);
    ComposeSlotAll(s); s.hasDirty = false; UploadSlotRect(c, s, 0, 0, s.W, s.H);
    if (c->hwnd) RenderFrame(c);
    return 1;
}

// ---------------- v4 功能全面移植（选区 / 蒙版 / 笔刷动态 / 贴花染色翻转） ----------------
WTAPI void wt_set_brush_shape(void* p, int shape) { WtCtx* c = (WtCtx*)p; if (c) c->brushShape = std::max(0, std::min(4, shape)); } // 0 圆头 1 方头 2 噪点 3 条纹 4 贴花笔尖
WTAPI int wt_get_brush_shape(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->brushShape : 0; }
WTAPI void wt_set_brush_spacing(void* p, float pct) { WtCtx* c = (WtCtx*)p; if (c) c->brushSpacing = std::max(2.0f, std::min(200.0f, pct)) / 100.0f; }
WTAPI float wt_get_brush_spacing(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->brushSpacing * 100.0f : 11.0f; }
WTAPI void wt_set_continuous(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) c->continuousPaint = on != 0; }
WTAPI int wt_get_continuous(void* p) { WtCtx* c = (WtCtx*)p; return (c && c->continuousPaint) ? 1 : 0; }
WTAPI void wt_decal_set_flip(void* p, int fh, int fv) { WtCtx* c = (WtCtx*)p; if (c) { c->decalFlipH = fh != 0; c->decalFlipV = fv != 0; } }
WTAPI void wt_decal_get_flip(void* p, int* fh, int* fv) { WtCtx* c = (WtCtx*)p; if (fh) *fh = (c && c->decalFlipH) ? 1 : 0; if (fv) *fv = (c && c->decalFlipV) ? 1 : 0; }
WTAPI void wt_decal_set_tint(void* p, int mode, int r, int g, int b) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->decalTintMode = mode != 0 ? 1 : 0;
    c->decalTint[0] = std::max(0, std::min(255, r)) / 255.f;
    c->decalTint[1] = std::max(0, std::min(255, g)) / 255.f;
    c->decalTint[2] = std::max(0, std::min(255, b)) / 255.f;
}
WTAPI int wt_sel_set_rect(void* p, float u0, float v0, float u1, float v1) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int idx = 0; WtSlot* s = ActiveSlot(c, &idx); if (!s) return 0;
    float ua = std::min(u0, u1), ub = std::max(u0, u1), va = std::min(v0, v1), vb = std::max(v0, v1);
    int x0 = std::max(0, std::min(s->W, (int)floorf(ua * s->W))), x1 = std::max(0, std::min(s->W, (int)ceilf(ub * s->W)));
    int y0 = std::max(0, std::min(s->H, (int)floorf(va * s->H))), y1 = std::max(0, std::min(s->H, (int)ceilf(vb * s->H)));
    if (x1 <= x0 || y1 <= y0) { s->sel.clear(); return 0; }
    s->sel.assign((size_t)s->W * s->H, 0);
    for (int y = y0; y < y1; ++y) for (int x = x0; x < x1; ++x) s->sel[(size_t)y * s->W + x] = 255;
    return 1;
}
WTAPI void wt_sel_clear(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int idx = 0; WtSlot* s = ActiveSlot(c, &idx); if (s) s->sel.clear();
}
WTAPI int wt_sel_has(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int idx = 0; WtSlot* s = ActiveSlot(c, &idx); return (s && !s->sel.empty()) ? 1 : 0;
}
WTAPI int wt_layer_mask_from_sel(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 1 || idx >= (int)s->layers.size()) return 0;
    if (s->sel.size() != (size_t)s->W * s->H) return 0;
    s->layers[idx].mask = s->sel;
    s->layers[idx].maskOn = true;
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    if (c->hwnd) RenderFrame(c);
    return 1;
}
WTAPI void wt_layer_mask_enabled(void* p, int idx, int on) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 1 || idx >= (int)s->layers.size()) return;
    if (s->layers[idx].mask.empty()) return;
    s->layers[idx].maskOn = on != 0;
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    if (c->hwnd) RenderFrame(c);
}
WTAPI int wt_layer_mask_get_enabled(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 0 || idx >= (int)s->layers.size()) return 0;
    return s->layers[idx].maskOn ? 1 : 0;
}
WTAPI void wt_layer_mask_invert(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 1 || idx >= (int)s->layers.size()) return;
    auto& mk = s->layers[idx].mask;
    if (mk.empty()) return;
    for (auto& v : mk) v = (uint8_t)(255 - v);
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    if (c->hwnd) RenderFrame(c);
}
WTAPI void wt_layer_mask_delete(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 1 || idx >= (int)s->layers.size()) return;
    s->layers[idx].mask.clear(); s->layers[idx].maskOn = true;
    MarkSlotDirty(*s, 0, 0, s->W, s->H);
    if (c->hwnd) RenderFrame(c);
}
WTAPI int wt_layer_mask_has(void* p, int idx) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || idx < 0 || idx >= (int)s->layers.size()) return 0;
    return s->layers[idx].mask.empty() ? 0 : 1;
}

// ---------------- 刻蚀 / 贴花落点列表 ----------------
WTAPI void wt_set_etch(void* p, float depth, float lightX, float lightY) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->etchDepth = std::max(-3.0f, std::min(3.0f, depth));
    if (fabsf(c->etchDepth) < 0.2f) c->etchDepth = c->etchDepth < 0 ? -0.2f : 0.2f;
    c->etchLightX = lightX; c->etchLightY = lightY;
}
static bool CommitDecalEdit(WtCtx* c) {
    int sidx = 0; WtSlot* sp = ActiveSlot(c, &sidx); if (!sp) return false;
    WtSlot& s = *sp;
    if (!s.decalBaseValid || s.decalBaseLayer < 1) return false;
    int layer = s.decalBaseLayer;
    EnsureLayerPx(s, layer);
    c->strokeSlot = sidx; c->strokeLayer = layer;
    c->strokeOld = s.layers[layer].px; c->strokeActive = true;
    c->sdHas = true; c->sdX0 = 0; c->sdY0 = 0; c->sdX1 = s.W; c->sdY1 = s.H;
    if (s.decals.empty()) {
        if (s.layers[layer].px.size() == s.decalBasePx.size()) s.layers[layer].px = s.decalBasePx;
        InvalidateDecals(s);
        MarkSlotDirty(s, 0, 0, s.W, s.H);
    } else {
        RestoreBaseAndStampDecals(c, s);
    }
    EndStroke(c);
    FlushAndRender(c);
    return true;
}
WTAPI int wt_decal_place_count(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx);
    return s ? (int)s->decals.size() : 0;
}
WTAPI int wt_decal_place_get(void* p, int i, float* u, float* v, float* widthPx, float* rotDeg, float* op, int* flags, int* slot) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || i < 0 || i >= (int)s->decals.size()) return 0;
    const WtDecalPlace& pl = s->decals[i];
    if (u) *u = s->W > 0 ? pl.cx / s->W : 0;
    if (v) *v = s->H > 0 ? pl.cy / s->H : 0;
    if (widthPx) *widthPx = pl.widthPx;
    if (rotDeg) *rotDeg = pl.rotRad * 180.0f / 3.14159265f;
    if (op) *op = pl.op;
    if (flags) *flags = (pl.mirror ? 1 : 0) | (pl.flipH ? 2 : 0) | (pl.flipV ? 4 : 0) | (pl.tintOn ? 8 : 0) | (pl.hidden ? 16 : 0) | (pl.singleScope ? 32 : 0);
    if (slot) *slot = sidx;
    return 1;
}
WTAPI int wt_decal_place_set(void* p, int i, float u, float v, float widthPx, float rotDeg, float op, int flags) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || i < 0 || i >= (int)s->decals.size()) return 0;
    WtDecalPlace& pl = s->decals[i];
    pl.cx = u * s->W; pl.cy = v * s->H;
    pl.widthPx = std::max(4.0f, widthPx);
    pl.rotRad = rotDeg * 3.14159265f / 180.0f;
    pl.op = std::max(0.05f, std::min(1.0f, op));
    bool oldFlipH = pl.flipH, oldFlipV = pl.flipV;
    pl.mirror = (flags & 1) != 0; pl.flipH = (flags & 2) != 0; pl.flipV = (flags & 4) != 0; pl.tintOn = (flags & 8) != 0; pl.hidden = (flags & 16) != 0;
    (void)oldFlipH; (void)oldFlipV;
    return CommitDecalEdit(c) ? 1 : 0;
}
WTAPI void wt_decal_place_remove(void* p, int i) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || i < 0 || i >= (int)s->decals.size()) return;
    s->decals.erase(s->decals.begin() + i);
    CommitDecalEdit(c);
}
WTAPI void wt_decal_place_clear(void* p) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s || s->decals.empty()) return;
    s->decals.clear();
    CommitDecalEdit(c);
}
// v18：贴花选框手柄（供 Agent / 自检读取四角、旋转圆点位置并模拟拖拽）
WTAPI int wt_decal_overlay_geom(void* p, float* out10) {
    WtCtx* c = (WtCtx*)p; if (!c) return 0;
    DecalOverlayGeom g;
    if (!ComputeDecalOverlay(c, g)) return 0;
    if (out10) {
        out10[0] = g.qx[0]; out10[1] = g.qy[0]; out10[2] = g.qx[1]; out10[3] = g.qy[1];
        out10[4] = g.qx[2]; out10[5] = g.qy[2]; out10[6] = g.qx[3]; out10[7] = g.qy[3];
        out10[8] = g.kx; out10[9] = g.ky;
    }
    return 1;
}
WTAPI int wt_test_decal_click(void* p, int x, int y) {
    WtCtx* c = (WtCtx*)p; if (!c) return 0;
    OnLButtonDown(c, x, y, MK_LBUTTON);
    OnLButtonUp(c, x, y);
    return 1;
}
WTAPI int wt_test_decal_handle_drag(void* p, int handle, int dx, int dy) {
    WtCtx* c = (WtCtx*)p; if (!c || handle < 1 || handle > 5) return 0;
    DecalOverlayGeom g;
    if (!ComputeDecalOverlay(c, g)) return 0;
    float px = (handle == 5) ? g.kx : g.qx[handle - 1];
    float py = (handle == 5) ? g.ky : g.qy[handle - 1];
    int x = (int)lroundf(px), y = (int)lroundf(py);
    OnLButtonDown(c, x, y, MK_LBUTTON);
    if (c->selHandle != handle) { if (GetCapture() == c->hwnd) ReleaseCapture(); c->ldown = false; return 0; }
    OnMouseMove(c, x + dx, y + dy, MK_LBUTTON);
    OnLButtonUp(c, x + dx, y + dy);
    return 1;
}
WTAPI int wt_etch_mask(void* p, int mw, int mh, const uint8_t* mask, float u, float v, float widthPx, float rotDeg, float depth) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel || !mask || mw < 1 || mh < 1) return 0;
    int sidx = 0; WtSlot* sp = ActiveSlot(c, &sidx); if (!sp) return 0;
    WtSlot& s = *sp;
    if (s.active < 1) s.active = 1;
    EnsureLayerPx(s, s.active);
    if (!c->sharedPaint) EnsureSharedMask(c->model, sidx);
    bool hasShared = !c->sharedPaint && s.sharedMask.size() == (size_t)s.W * s.H;
    float sc = std::max(2.0f, widthPx) / (float)mw;
    float dw = mw * sc, dh = mh * sc;
    float cx = u * s.W, cy = v * s.H;
    float rot = rotDeg * 3.14159265f / 180.0f;
    float cs = cosf(rot), sn = sinf(rot);
    float rad = 0.5f * sqrtf(dw * dw + dh * dh);
    int x0 = std::max(0, (int)floorf(cx - rad)), x1 = std::min(s.W - 1, (int)ceilf(cx + rad));
    int y0 = std::max(0, (int)floorf(cy - rad)), y1 = std::min(s.H - 1, (int)ceilf(cy + rad));
    if (x1 < x0 || y1 < y0) return 0;
    float dp = std::max(-3.0f, std::min(3.0f, depth));
    if (fabsf(dp) < 0.2f) dp = dp < 0 ? -0.2f : 0.2f;
    float lx = c->etchLightX, ly = c->etchLightY;
    float ll = sqrtf(lx * lx + ly * ly); if (ll > 0.001f) { lx /= ll; ly /= ll; }
    bool hasBase = s.base.size() == (size_t)s.W * s.H * 4;
    BeginStroke(c);
    WtLayer& L = s.layers[s.active];
    auto S = [&](int ix, int iy) -> float { if (ix < 0 || iy < 0 || ix >= mw || iy >= mh) return 0.f; return mask[(size_t)iy * mw + ix] / 255.f; };
    for (int y = y0; y <= y1; ++y) {
        for (int x = x0; x <= x1; ++x) {
            size_t pixi = (size_t)y * s.W + x;
            if (hasShared && s.sharedMask[pixi]) continue;
            if (!s.sel.empty() && pixi < s.sel.size() && s.sel[pixi] == 0) continue;
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
            float rx = dx * cs + dy * sn, ry = -dx * sn + dy * cs;
            float uu = rx / sc + mw * 0.5f, vv = ry / sc + mh * 0.5f;
            int ix = (int)uu, iy = (int)vv;
            if (ix < 0 || iy < 0 || ix >= mw || iy >= mh) continue;
            float m = S(ix, iy);
            if (m <= 0.01f) continue;
            float gx = (S(ix + 1, iy) - S(ix - 1, iy)) * 0.5f;
            float gy = (S(ix, iy + 1) - S(ix, iy - 1)) * 0.5f;
            float mul = 1.0f + (gx * lx - gy * ly) * 2.6f * dp + (m - 0.5f) * 0.22f * dp;
            mul = std::max(0.2f, std::min(1.95f, mul));
            uint8_t* q = &L.px[pixi * 4];
            float sr = 0, sg = 0, sb = 0;
            if (hasBase) { const uint8_t* b = &s.base[pixi * 4]; sb = b[0] / 255.f; sg = b[1] / 255.f; sr = b[2] / 255.f; }
            if (q[3] > 0) { float la = q[3] / 255.f; sr = sr * (1 - la) + (q[2] / 255.f) * la; sg = sg * (1 - la) + (q[1] / 255.f) * la; sb = sb * (1 - la) + (q[0] / 255.f) * la; }
            float a = m;
            float oldA = q[3] / 255.f;
            float newA = a + oldA * (1.f - a);
            if (newA <= 0.0001f) continue;
            float tr = std::min(1.f, sr * mul), tg = std::min(1.f, sg * mul), tb = std::min(1.f, sb * mul);
            if (c->etchColor) {
                float lum = 0.30f * tr + 0.59f * tg + 0.11f * tb;
                tr = tr * 0.35f + std::min(1.f, c->etchColorRGB[0] * lum * 1.55f) * 0.65f;
                tg = tg * 0.35f + std::min(1.f, c->etchColorRGB[1] * lum * 1.55f) * 0.65f;
                tb = tb * 0.35f + std::min(1.f, c->etchColorRGB[2] * lum * 1.55f) * 0.65f;
            }
            q[0] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, (tb * a + (q[0] / 255.f) * oldA * (1.f - a)) / newA)) * 255.f);
            q[1] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, (tg * a + (q[1] / 255.f) * oldA * (1.f - a)) / newA)) * 255.f);
            q[2] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, (tr * a + (q[2] / 255.f) * oldA * (1.f - a)) / newA)) * 255.f);
            q[3] = (uint8_t)std::lround(std::min(1.f, std::max(0.f, newA)) * 255.f);
            L.painted = true;
            MarkSlotDirty(s, x, y, x + 1, y + 1);
            if (!c->sdHas) { c->sdX0 = x; c->sdY0 = y; c->sdX1 = x + 1; c->sdY1 = y + 1; c->sdHas = true; }
            else { c->sdX0 = std::min(c->sdX0, x); c->sdY0 = std::min(c->sdY0, y); c->sdX1 = std::max(c->sdX1, x + 1); c->sdY1 = std::max(c->sdY1, y + 1); }
        }
    }
    EndStroke(c);
    FlushAndRender(c);
    return 1;
}

// ===== v6 接口实现 =====
WTAPI void wt_set_brush_dynamics(void* p, float jitterPct, float angleDeg, float smoothPct, int marker) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->brushJitter = std::max(0.0f, std::min(60.0f, jitterPct)) / 100.0f;
    c->brushAngle = std::max(0.0f, std::min(180.0f, angleDeg));
    c->brushSmooth = std::max(0.0f, std::min(80.0f, smoothPct)) / 100.0f;
    c->brushMarker = marker != 0;
}
WTAPI void wt_get_brush_dynamics(void* p, float* j, float* a, float* sm, int* mk) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    if (j) *j = c->brushJitter * 100.0f; if (a) *a = c->brushAngle; if (sm) *sm = c->brushSmooth * 100.0f; if (mk) *mk = c->brushMarker ? 1 : 0;
}
WTAPI void wt_set_pick_auto_back(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) c->pickAutoBack = on != 0; }
WTAPI int wt_get_pick_auto_back(void* p) { WtCtx* c = (WtCtx*)p; return c && c->pickAutoBack ? 1 : 0; }
WTAPI void wt_set_effect_region_only(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) c->effectRegionOnly = on != 0; }
WTAPI int wt_get_effect_region_only(void* p) { WtCtx* c = (WtCtx*)p; return c && c->effectRegionOnly ? 1 : 0; }
WTAPI void wt_set_etch_color_rgb(void* p, int on, int r, int g, int b) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->etchColor = on != 0;
    c->etchColorRGB[0] = std::max(0, std::min(255, r)) / 255.0f;
    c->etchColorRGB[1] = std::max(0, std::min(255, g)) / 255.0f;
    c->etchColorRGB[2] = std::max(0, std::min(255, b)) / 255.0f;
}
WTAPI void wt_get_etch_color_rgb(void* p, int* on, int* r, int* g, int* b) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    if (on) *on = c->etchColor ? 1 : 0;
    if (r) *r = (int)std::lround(c->etchColorRGB[0] * 255.0f);
    if (g) *g = (int)std::lround(c->etchColorRGB[1] * 255.0f);
    if (b) *b = (int)std::lround(c->etchColorRGB[2] * 255.0f);
}
WTAPI int wt_get_last_click(void* p, float* u, float* v, int* slot, int* seq) {
    WtCtx* c = (WtCtx*)p; if (!c) return 0;
    if (u) *u = c->clickU; if (v) *v = c->clickV; if (slot) *slot = c->clickSlot; if (seq) *seq = c->clickSeq;
    return c->clickSeq > 0 ? 1 : 0;
}
WTAPI void wt_clear_last_click(void* p) { WtCtx* c = (WtCtx*)p; if (c) { c->clickSeq = 0; c->clickSlot = -1; } }
WTAPI void wt_decal_set_scope(void* p, int single) { WtCtx* c = (WtCtx*)p; if (c) c->decalSingleScope = single != 0; }
WTAPI int wt_decal_get_scope(void* p) { WtCtx* c = (WtCtx*)p; return c && c->decalSingleScope ? 1 : 0; }
WTAPI void wt_decal_set_tint2(void* p, int on, int inR, int inG, int inB, int outR, int outG, int outB) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->decalTintMode = on ? 1 : 0;
    c->decalTintIn[0] = std::max(0, std::min(255, inR)) / 255.0f;
    c->decalTintIn[1] = std::max(0, std::min(255, inG)) / 255.0f;
    c->decalTintIn[2] = std::max(0, std::min(255, inB)) / 255.0f;
    c->decalTintOut[0] = std::max(0, std::min(255, outR)) / 255.0f;
    c->decalTintOut[1] = std::max(0, std::min(255, outG)) / 255.0f;
    c->decalTintOut[2] = std::max(0, std::min(255, outB)) / 255.0f;
}
WTAPI void wt_decal_get_tint2(void* p, int* on, int* inR, int* inG, int* inB, int* outR, int* outG, int* outB) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    if (on) *on = c->decalTintMode == 1 ? 1 : 0;
    if (inR) *inR = (int)std::lround(c->decalTintIn[0] * 255.f); if (inG) *inG = (int)std::lround(c->decalTintIn[1] * 255.f); if (inB) *inB = (int)std::lround(c->decalTintIn[2] * 255.f);
    if (outR) *outR = (int)std::lround(c->decalTintOut[0] * 255.f); if (outG) *outG = (int)std::lround(c->decalTintOut[1] * 255.f); if (outB) *outB = (int)std::lround(c->decalTintOut[2] * 255.f);
}
WTAPI int wt_decal_palette(void* p, int* inR, int* inG, int* inB, int* outR, int* outG, int* outB) {
    WtCtx* c = (WtCtx*)p; if (!c || c->decalW < 1) return 0;
    if (inR) *inR = (int)std::lround(c->decalPalIn[0] * 255.f); if (inG) *inG = (int)std::lround(c->decalPalIn[1] * 255.f); if (inB) *inB = (int)std::lround(c->decalPalIn[2] * 255.f);
    if (outR) *outR = (int)std::lround(c->decalPalOut[0] * 255.f); if (outG) *outG = (int)std::lround(c->decalPalOut[1] * 255.f); if (outB) *outB = (int)std::lround(c->decalPalOut[2] * 255.f);
    return 1;
}
WTAPI int wt_decal_place_set_tint(void* p, int i, int on, int inR, int inG, int inB, int outR, int outG, int outB) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx);
    if (!s || i < 0 || i >= (int)s->decals.size()) return 0;
    WtDecalPlace& pl = s->decals[i];
    pl.tintOn = on != 0;
    pl.tint[0] = std::max(0, std::min(255, inR)) / 255.0f; pl.tint[1] = std::max(0, std::min(255, inG)) / 255.0f; pl.tint[2] = std::max(0, std::min(255, inB)) / 255.0f;
    pl.tintOut[0] = std::max(0, std::min(255, outR)) / 255.0f; pl.tintOut[1] = std::max(0, std::min(255, outG)) / 255.0f; pl.tintOut[2] = std::max(0, std::min(255, outB)) / 255.0f;
    return CommitDecalEdit(c) ? 1 : 0;
}
WTAPI int wt_decal_place_get_tint(void* p, int i, int* on, int* inR, int* inG, int* inB, int* outR, int* outG, int* outB) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx);
    if (!s || i < 0 || i >= (int)s->decals.size()) return 0;
    const WtDecalPlace& pl = s->decals[i];
    if (on) *on = pl.tintOn ? 1 : 0;
    if (inR) *inR = (int)std::lround(pl.tint[0] * 255.f); if (inG) *inG = (int)std::lround(pl.tint[1] * 255.f); if (inB) *inB = (int)std::lround(pl.tint[2] * 255.f);
    if (outR) *outR = (int)std::lround(pl.tintOut[0] * 255.f); if (outG) *outG = (int)std::lround(pl.tintOut[1] * 255.f); if (outB) *outB = (int)std::lround(pl.tintOut[2] * 255.f);
    return 1;
}
WTAPI int wt_decal_place_selected(void* p) { WtCtx* c = (WtCtx*)p; return c ? c->selPlace : -1; }
WTAPI void wt_decal_place_select(void* p, int i) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return;
    int sidx = 0; WtSlot* s = ActiveSlot(c, &sidx); if (!s) return;
    c->selPlaceSlot = sidx;
    c->selPlace = (i >= 0 && i < (int)s->decals.size()) ? i : -1;
    c->placeDrag = false;
}
WTAPI void wt_set_export_options(void* p, int ddsFormat, int mipMode, int size, int bleedPx, int seamFill, int normalMap, float normalStrength) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->expDdsFormat = (ddsFormat == 1) ? 1 : (ddsFormat == 2) ? 2 : 0;
    c->expMipMode = mipMode == 1 ? 1 : 0;
    if (size != 256 && size != 512 && size != 1024 && size != 2048 && size != 4096) size = 0;
    c->expSize = size;
    c->expBleed = (bleedPx == 0 || bleedPx == 2 || bleedPx == 4 || bleedPx == 8 || bleedPx == 16) ? bleedPx : 4;
    c->expSeamFill = seamFill ? 1 : 0;
    c->expNormal = normalMap ? 1 : 0;
    c->expNormalStrength = std::max(0.0f, std::min(4.0f, normalStrength));
}
WTAPI void wt_get_export_options(void* p, int* ddsFormat, int* mipMode, int* size, int* bleedPx, int* seamFill, int* normalMap, float* normalStrength) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    if (ddsFormat) *ddsFormat = c->expDdsFormat; if (mipMode) *mipMode = c->expMipMode; if (size) *size = c->expSize;
    if (bleedPx) *bleedPx = c->expBleed; if (seamFill) *seamFill = c->expSeamFill; if (normalMap) *normalMap = c->expNormal; if (normalStrength) *normalStrength = c->expNormalStrength;
}
WTAPI void wt_set_export_names(void* p, const wchar_t* blkStem, const wchar_t* innerName) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->expBlkStem = blkStem ? blkStem : L""; c->expInnerName = innerName ? innerName : L"";
}
WTAPI int wt_get_export_names(void* p, wchar_t* blkStem, int stemChars, wchar_t* innerName, int innerChars) {
    WtCtx* c = (WtCtx*)p; if (!c) return 0;
    if (blkStem && stemChars > 0) wcsncpy_s(blkStem, stemChars, c->expBlkStem.c_str(), _TRUNCATE);
    if (innerName && innerChars > 0) wcsncpy_s(innerName, innerChars, c->expInnerName.c_str(), _TRUNCATE);
    return 1;
}
WTAPI int wt_redo_count(void* p) { WtCtx* c = (WtCtx*)p; return c ? (int)c->redoStack.size() : 0; }
WTAPI void wt_set_show_brush_ring(void* p, int on) { WtCtx* c = (WtCtx*)p; if (c) c->showBrushRing = on != 0; }
WTAPI int wt_get_show_brush_ring(void* p) { WtCtx* c = (WtCtx*)p; return c && c->showBrushRing ? 1 : 0; }
WTAPI void wt_set_pen_options(void* p, int pressureOn, int curve, int minPct, int alphaOn, int eraserTip, int rejectTouch) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->penPressureOn = pressureOn ? 1 : 0; c->penCurve = std::max(0, std::min(3, curve)); c->penMinPct = std::max(0, std::min(100, minPct));
    c->penAlphaOn = alphaOn ? 1 : 0; c->penEraserTip = eraserTip ? 1 : 0; c->penRejectTouch = rejectTouch ? 1 : 0;
}
WTAPI void wt_get_pen_options(void* p, int* pressureOn, int* curve, int* minPct, int* alphaOn, int* eraserTip, int* rejectTouch) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    if (pressureOn) *pressureOn = c->penPressureOn; if (curve) *curve = c->penCurve; if (minPct) *minPct = c->penMinPct;
    if (alphaOn) *alphaOn = c->penAlphaOn; if (eraserTip) *eraserTip = c->penEraserTip; if (rejectTouch) *rejectTouch = c->penRejectTouch;
}

// ===== v24：Agent 全功能扩展 =====
WTAPI int wt_get_camera(void* p, float* yaw, float* pitch, float* dist, float* fov, float* tx, float* ty, float* tz) {
    WtCtx* c = (WtCtx*)p; if (!c) return 0;
    if (yaw) *yaw = c->yaw; if (pitch) *pitch = c->pitch; if (dist) *dist = c->dist; if (fov) *fov = c->fov;
    if (tx) *tx = c->tx; if (ty) *ty = c->ty; if (tz) *tz = c->tz;
    return 1;
}
WTAPI void wt_set_camera_orbit(void* p, float yaw, float pitch, float dist, float fov, float tx, float ty, float tz, int flags) {
    WtCtx* c = (WtCtx*)p; if (!c) return;
    c->extCam = false;
    if (flags & 1) c->yaw = yaw;
    if (flags & 2) c->pitch = std::max(-1.5f, std::min(1.5f, pitch));
    if (flags & 4) c->dist = std::max(0.05f, std::min(100000.0f, dist));
    if (flags & 8) c->fov = std::max(0.1f, std::min(2.4f, fov));
    if (flags & 16) { c->tx = tx; c->ty = ty; c->tz = tz; }
    if (c->hwnd) RenderFrame(c);
}
WTAPI int wt_model_bbox(void* p, float* min3, float* max3) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    if (min3) { min3[0] = c->model.minb[0]; min3[1] = c->model.minb[1]; min3[2] = c->model.minb[2]; }
    if (max3) { max3[0] = c->model.maxb[0]; max3[1] = c->model.maxb[1]; max3[2] = c->model.maxb[2]; }
    return 1;
}
WTAPI int wt_slot_faces(void* p, int slot) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    int n = 0;
    for (auto& pr : c->model.prims) if (pr.slot == slot) n += pr.idxCount / 3;
    return n;
}
WTAPI int wt_uv_project(void* p, int slot, float u, float v, float* outX, float* outY, float* outDepth) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return 0;
    if (slot < 0 || slot >= (int)c->model.slots.size()) return 0;
    XMFLOAT3 eye{}; XMMATRIX view, proj; GetCamera(c, eye, view, proj);
    XMMATRIX vp = view * proj;
    bool found = false; float bestZ = 1e30f, bx = 0, by = 0;
    const WtModel& m = c->model;
    for (size_t pi = 0; pi < m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi];
        if (pr.slot != slot) continue;
        int k0 = pr.idxStart / 3, k1 = (pr.idxStart + pr.idxCount) / 3;
        for (int k = k0; k < k1; ++k) {
            size_t ii = (size_t)k * 3;
            if (ii + 2 >= m.indices.size()) break;
            const WtVertex& a = m.verts[m.indices[ii]], &b = m.verts[m.indices[ii + 1]], &d = m.verts[m.indices[ii + 2]];
            float v0x = b.u - a.u, v0y = b.v - a.v, v1x = d.u - a.u, v1y = d.v - a.v;
            float v2x = u - a.u, v2y = v - a.v;
            float den = v0x * v1y - v1x * v0y;
            if (fabsf(den) < 1e-12f) continue;
            float b1 = (v2x * v1y - v1x * v2y) / den;
            float b2 = (v0x * v2y - v2x * v0y) / den;
            float b0 = 1.0f - b1 - b2;
            if (b0 < -1e-4f || b1 < -1e-4f || b2 < -1e-4f) continue;
            float px = a.px * b0 + b.px * b1 + d.px * b2;
            float py = a.py * b0 + b.py * b1 + d.py * b2;
            float pz = a.pz * b0 + b.pz * b1 + d.pz * b2;
            XMVECTOR clip = XMVector4Transform(XMVectorSet(px, py, pz, 1.0f), vp);
            float w = XMVectorGetW(clip);
            if (w <= 1e-6f) continue;
            float nx = XMVectorGetX(clip) / w, ny = XMVectorGetY(clip) / w, nz = XMVectorGetZ(clip) / w;
            float sx = (nx * 0.5f + 0.5f) * c->W, sy = (1.0f - (ny * 0.5f + 0.5f)) * c->H;
            if (nz < bestZ) { bestZ = nz; bx = sx; by = sy; found = true; }
        }
    }
    if (!found) return 0;
    if (outX) *outX = bx; if (outY) *outY = by; if (outDepth) *outDepth = bestZ;
    return 1;
}
WTAPI int wt_decal_place_add(void* p, float u, float v, float widthPx, float rotDeg, float op, int flags, int slot) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel) return -1;
    if (c->decalW < 1 || c->decalH < 1 || c->decalPx.empty()) return -1;
    if (slot < 0 || slot >= (int)c->model.slots.size()) return -1;
    c->activeSlotIndex = slot;
    WtSlot* sp = &c->model.slots[slot];
    WtSlot& s = *sp;
    if (s.active < 1) s.active = 1;
    int li = s.active;
    BeginStroke(c);
    if (!s.decalBaseValid || s.decalBaseLayer != li || s.decals.empty()) {
        s.decalBasePx = c->strokeOld; s.decalBaseLayer = li; s.decalBaseValid = true; s.decals.clear();
    }
    WtDecalPlace pl; pl.layer = li; pl.cx = u * s.W; pl.cy = v * s.H;
    pl.widthPx = std::max(4.0f, widthPx);
    pl.rotRad = rotDeg * 3.14159265f / 180.0f;
    pl.op = std::max(0.05f, std::min(1.0f, op));
    pl.mirror = (flags & 1) != 0; pl.flipH = (flags & 2) != 0; pl.flipV = (flags & 4) != 0; pl.tintOn = (flags & 8) != 0; pl.hidden = (flags & 16) != 0;
    pl.singleScope = (flags & 32) != 0;
    pl.tint[0] = c->decalTintIn[0]; pl.tint[1] = c->decalTintIn[1]; pl.tint[2] = c->decalTintIn[2];
    pl.tintOut[0] = c->decalTintOut[0]; pl.tintOut[1] = c->decalTintOut[1]; pl.tintOut[2] = c->decalTintOut[2];
    pl.palIn[0] = c->decalPalIn[0]; pl.palIn[1] = c->decalPalIn[1]; pl.palIn[2] = c->decalPalIn[2];
    pl.palOut[0] = c->decalPalOut[0]; pl.palOut[1] = c->decalPalOut[1]; pl.palOut[2] = c->decalPalOut[2];
    if (pl.singleScope) {
        int pk = -1;
        if (FindFaceAtUV(c, slot, u, v, pk)) CollectContinuousIsland(c, pk, false, pl.islandTris);
    }
    pl.iw = c->decalW; pl.ih = c->decalH; pl.px = c->decalPx;
    s.decals.push_back(pl);
    int idx = (int)s.decals.size() - 1;
    c->selPlace = idx; c->selPlaceSlot = slot;
    RestoreBaseAndStampDecals(c, s);
    EndStroke(c);
    FlushAndRender(c);
    return idx;
}

WTAPI int wt_layer_set_pixels_bgra(void* p, int slot, int layer, int w, int h, const uint8_t* bgra) {
    WtCtx* c = (WtCtx*)p; if (!c || !c->hasModel || !bgra) return 0;
    if (slot < 0 || slot >= (int)c->model.slots.size()) return 0;
    WtSlot& s = c->model.slots[slot];
    if (w != s.W || h != s.H || layer < 1) return 0;
    while ((int)s.layers.size() <= layer) { WtLayer nl; nl.visible = true; nl.opacity = 1.0f; nl.painted = false; s.layers.push_back(std::move(nl)); }
    s.active = layer; c->activeSlotIndex = slot;
    EnsureLayerPx(s, layer);
    BeginStroke(c);
    WtLayer& L = s.layers[layer];
    L.px.assign(bgra, bgra + (size_t)w * h * 4);
    L.painted = true;
    MarkSlotDirty(s, 0, 0, s.W, s.H);
    c->sdX0 = 0; c->sdY0 = 0; c->sdX1 = s.W; c->sdY1 = s.H; c->sdHas = true;
    EndStroke(c);
    FlushAndRender(c);
    return 1;
}

// ===== v25：Agent 贴图读写 + UV 岛/重叠面查询（对齐 perf141 uv.islands / uv.lookup） =====
static std::string WtUtf8(const std::wstring& w) {
    if (w.empty()) return std::string();
    int n = WideCharToMultiByte(CP_UTF8, 0, w.c_str(), (int)w.size(), nullptr, 0, nullptr, nullptr);
    if (n <= 0) return std::string();
    std::string r((size_t)n, '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.c_str(), (int)w.size(), &r[0], n, nullptr, nullptr);
    return r;
}
static inline void WtJsonEsc(std::string& o, const std::string& s) {
    o.push_back('"');
    for (size_t i = 0; i < s.size(); ++i) {
        unsigned char ch = (unsigned char)s[i];
        if (ch == '"') o += "\\\"";
        else if (ch == '\\') o += "\\\\";
        else if (ch == '\n') o += "\\n";
        else if (ch == '\r') o += "\\r";
        else if (ch == '\t') o += "\\t";
        else if (ch < 0x20) { char b[8]; snprintf(b, sizeof(b), "\\u%04x", ch); o += b; }
        else o.push_back((char)ch);
    }
    o.push_back('"');
}
static inline void WtJsonNum(std::string& o, double v, const char* fmt = "%.6g") {
    char b[80]; snprintf(b, sizeof(b), fmt, v); o += b;
}
struct WtUvIslandRec { int slot = 0, id = 0; float u0 = 1e30f, v0 = 1e30f, u1 = -1e30f, v1 = -1e30f; double area = 0, cu = 0, cv = 0; int faces = 0; bool shared = false; };
struct WtUvEdgeKey {
    int slot; int p0[3]; int p1[3]; int q0[2]; int q1[2];
    bool operator==(const WtUvEdgeKey& o) const {
        if (slot != o.slot) return false;
        for (int i = 0; i < 3; ++i) if (p0[i] != o.p0[i] || p1[i] != o.p1[i]) return false;
        for (int i = 0; i < 2; ++i) if (q0[i] != o.q0[i] || q1[i] != o.q1[i]) return false;
        return true;
    }
};
struct WtUvEdgeHash {
    size_t operator()(const WtUvEdgeKey& k) const {
        uint64_t h = 1469598103934665603ULL;
        auto mix = [&](int v) { h ^= (uint32_t)v; h *= 1099511628211ULL; };
        mix(k.slot); for (int i = 0; i < 3; ++i) { mix(k.p0[i]); mix(k.p1[i]); } for (int i = 0; i < 2; ++i) { mix(k.q0[i]); mix(k.q1[i]); }
        return (size_t)h;
    }
};
struct WtDsu {
    std::vector<int> p;
    explicit WtDsu(int n) : p((size_t)n) { for (int i = 0; i < n; ++i) p[(size_t)i] = i; }
    int find(int x) { while (p[(size_t)x] != x) { p[(size_t)x] = p[(size_t)p[(size_t)x]]; x = p[(size_t)x]; } return x; }
    void unite(int a, int b) { a = find(a); b = find(b); if (a != b) p[(size_t)a] = b; }
};
static inline int WtQPos(float v) { return (int)llround((double)v * 2000.0); }
static inline int WtQUv(float v) { return (int)llround((double)v * 100000.0); }
static void BuildUvIslands(WtModel& m, std::vector<WtUvIslandRec>& outIslands, std::vector<int>& triIsland) {
    outIslands.clear();
    size_t nt = m.indices.size() / 3;
    triIsland.assign(nt, -1);
    if (nt == 0) return;
    if (!m.sharedBuilt) BuildSharedInfo(m);
    size_t nv = m.verts.size();
    struct TriD { int k = -1, slot = 0; float u[3] = { 0,0,0 }, v[3] = { 0,0,0 }; double area = 0, cu = 0, cv = 0; bool shared = false; };
    std::vector<TriD> tris; tris.reserve(nt);
    WtDsu dsu((int)nt);
    std::vector<uint8_t> valid(nt, 0);
    std::unordered_map<WtUvEdgeKey, int, WtUvEdgeHash> emap;
    emap.reserve(nt * 2 + 16);
    for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi];
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            int k = (pr.idxStart + i) / 3;
            if (k < 0 || (size_t)k >= nt) continue;
            uint32_t ia = m.indices[(size_t)pr.idxStart + i], ib = m.indices[(size_t)pr.idxStart + i + 1], id = m.indices[(size_t)pr.idxStart + i + 2];
            if (ia >= nv || ib >= nv || id >= nv) continue;
            const WtVertex* vs[3] = { &m.verts[ia], &m.verts[ib], &m.verts[id] };
            double ar = 0.5 * fabs((vs[1]->u - vs[0]->u) * (double)(vs[2]->v - vs[0]->v) - (vs[2]->u - vs[0]->u) * (double)(vs[1]->v - vs[0]->v));
            if (ar < 1e-12) continue;
            TriD t; t.k = k; t.slot = pr.slot; t.area = ar;
            for (int q = 0; q < 3; ++q) { t.u[q] = vs[q]->u; t.v[q] = vs[q]->v; }
            t.cu = (vs[0]->u + vs[1]->u + vs[2]->u) / 3.0; t.cv = (vs[0]->v + vs[1]->v + vs[2]->v) / 3.0;
            t.shared = (k >= 0 && (size_t)k < m.triShared.size() && m.triShared[(size_t)k] != 0);
            valid[(size_t)k] = 1;
            tris.push_back(t);
            for (int e = 0; e < 3; ++e) {
                const WtVertex* A = vs[e]; const WtVertex* B = vs[(e + 1) % 3];
                WtUvEdgeKey key; key.slot = pr.slot;
                int pa[5] = { WtQPos(A->px), WtQPos(A->py), WtQPos(A->pz), WtQUv(A->u), WtQUv(A->v) };
                int pb[5] = { WtQPos(B->px), WtQPos(B->py), WtQPos(B->pz), WtQUv(B->u), WtQUv(B->v) };
                bool swap = false;
                for (int q = 0; q < 5; ++q) { if (pa[q] != pb[q]) { swap = pa[q] > pb[q]; break; } }
                if (swap) for (int q = 0; q < 5; ++q) { int tmp = pa[q]; pa[q] = pb[q]; pb[q] = tmp; }
                for (int q = 0; q < 3; ++q) { key.p0[q] = pa[q]; key.p1[q] = pb[q]; }
                key.q0[0] = pa[3]; key.q0[1] = pa[4]; key.q1[0] = pb[3]; key.q1[1] = pb[4];
                auto it = emap.find(key);
                if (it == emap.end()) emap.emplace(key, k);
                else dsu.unite(k, it->second);
            }
        }
    }
    struct Comp { WtUvIslandRec r; };
    std::vector<Comp> comps;
    std::unordered_map<int, int> rootIdx;
    rootIdx.reserve(tris.size() * 2 + 16);
    for (const TriD& t : tris) {
        int rt = dsu.find(t.k);
        auto it = rootIdx.find(rt);
        int ci;
        if (it == rootIdx.end()) { ci = (int)comps.size(); rootIdx.emplace(rt, ci); Comp cp; cp.r.slot = t.slot; comps.push_back(cp); }
        else ci = it->second;
        WtUvIslandRec& r = comps[(size_t)ci].r;
        for (int q = 0; q < 3; ++q) { r.u0 = std::min(r.u0, t.u[q]); r.u1 = std::max(r.u1, t.u[q]); r.v0 = std::min(r.v0, t.v[q]); r.v1 = std::max(r.v1, t.v[q]); }
        r.area += t.area; r.cu += t.cu * t.area; r.cv += t.cv * t.area; r.faces += 1; r.shared = r.shared || t.shared;
    }
    std::vector<double> slotArea(std::max(1, (int)m.slots.size()), 0.0);
    for (const Comp& cp : comps) if (cp.r.slot >= 0 && cp.r.slot < (int)slotArea.size()) slotArea[(size_t)cp.r.slot] += cp.r.area;
    // per-slot islandId: 按面积降序（面积相同按 u0、v0 升序）
    for (int si = 0; si < (int)m.slots.size(); ++si) {
        std::vector<int> ids;
        for (int i = 0; i < (int)comps.size(); ++i) if (comps[(size_t)i].r.slot == si) ids.push_back(i);
        std::sort(ids.begin(), ids.end(), [&](int a, int b) {
            const WtUvIslandRec& A = comps[(size_t)a].r; const WtUvIslandRec& B = comps[(size_t)b].r;
            if (fabs(A.area - B.area) > 1e-18) return A.area > B.area;
            if (A.u0 != B.u0) return A.u0 < B.u0;
            return A.v0 < B.v0;
        });
        for (int j = 0; j < (int)ids.size(); ++j) {
            WtUvIslandRec& r = comps[(size_t)ids[(size_t)j]].r;
            r.id = j;
            if (r.area > 1e-18) { r.cu /= r.area; r.cv /= r.area; }
            outIslands.push_back(r);
        }
    }
    // triIsland：建立 comp→islandId 表后回填
    std::vector<int> compSlotId(comps.size(), -1);
    for (int si = 0; si < (int)m.slots.size(); ++si) {
        std::vector<int> ids;
        for (int i = 0; i < (int)comps.size(); ++i) if (comps[(size_t)i].r.slot == si) ids.push_back(i);
        std::sort(ids.begin(), ids.end(), [&](int a, int b) {
            const WtUvIslandRec& A = comps[(size_t)a].r; const WtUvIslandRec& B = comps[(size_t)b].r;
            if (fabs(A.area - B.area) > 1e-18) return A.area > B.area;
            if (A.u0 != B.u0) return A.u0 < B.u0;
            return A.v0 < B.v0;
        });
        for (int j = 0; j < (int)ids.size(); ++j) compSlotId[(size_t)ids[(size_t)j]] = j;
    }
    for (const TriD& t : tris) {
        int rt = dsu.find(t.k);
        auto it = rootIdx.find(rt);
        if (it == rootIdx.end()) continue;
        int id = compSlotId[(size_t)it->second];
        if (id >= 0 && (size_t)t.k < triIsland.size()) triIsland[(size_t)t.k] = id;
    }
    // 计算 areaPct
    for (WtUvIslandRec& r : outIslands) {
        double tot = (r.slot >= 0 && r.slot < (int)slotArea.size()) ? slotArea[(size_t)r.slot] : 0.0;
        (void)tot;
    }
}
static int WtWriteJsonBuf(const std::string& js, char* out, int outCap) {
    int need = (int)js.size() + 1;
    if (out && outCap >= need) { memcpy(out, js.c_str(), (size_t)need); return need; }
    return need;
}
WTAPI int wt_grab_layer_bgra(void* p, int slot, int layer, uint8_t* out, int max_bytes, int* w, int* h) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->hasModel || slot < 0 || slot >= (int)c->model.slots.size() || !out || layer < 0) return 0;
    WtSlot& s = c->model.slots[slot];
    int W = s.W, H = s.H;
    if (w) *w = W; if (h) *h = H;
    long long need = (long long)W * H * 4;
    if ((long long)max_bytes < need) return 0;
    if (layer == 0) {
        if (s.base.size() == (size_t)need) memcpy(out, s.base.data(), (size_t)need);
        else memset(out, 0, (size_t)need);
        return 1;
    }
    if (layer >= (int)s.layers.size()) { memset(out, 0, (size_t)need); return 1; }
    EnsureLayerPx(s, layer);
    WtLayer& L = s.layers[(size_t)layer];
    if (L.px.size() == (size_t)need) memcpy(out, L.px.data(), (size_t)need);
    else memset(out, 0, (size_t)need);
    return 1;
}
WTAPI int wt_uv_islands_json(void* p, int slotFilter, const char* sort, int limit, char* out, int outCap) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->hasModel) return -1;
    WtModel& m = c->model;
    std::vector<WtUvIslandRec> all; std::vector<int> triIsland;
    BuildUvIslands(m, all, triIsland);
    std::vector<double> slotArea(std::max(1, (int)m.slots.size()), 0.0);
    // outIslands 只含各槽位全部岛，可直接汇总
    for (const WtUvIslandRec& r : all) if (r.slot >= 0 && r.slot < (int)slotArea.size()) slotArea[(size_t)r.slot] += r.area;
    std::vector<WtUvIslandRec> list;
    for (const WtUvIslandRec& r : all) if (slotFilter < 0 || r.slot == slotFilter) list.push_back(r);
    std::string srt = sort ? sort : "area";
    if (srt == "u") std::sort(list.begin(), list.end(), [](const WtUvIslandRec& a, const WtUvIslandRec& b) { return a.u0 < b.u0; });
    else if (srt == "v") std::sort(list.begin(), list.end(), [](const WtUvIslandRec& a, const WtUvIslandRec& b) { return a.v0 < b.v0; });
    else std::sort(list.begin(), list.end(), [](const WtUvIslandRec& a, const WtUvIslandRec& b) { return a.area > b.area; });
    if (limit <= 0) limit = 40; if (limit > 500) limit = 500;
    int total = (int)list.size();
    std::string js = "{";
    if (slotFilter >= 0 && slotFilter < (int)m.slots.size()) {
        js += "\"slot\":"; WtJsonEsc(js, WtUtf8(m.slots[(size_t)slotFilter].name)); js += ",\"slotIndex\":"; js += std::to_string(slotFilter);
    } else {
        js += "\"slot\":\"\",\"slotIndex\":-1";
    }
    js += ",\"total\":"; js += std::to_string(total);
    js += ",\"returned\":"; js += std::to_string(std::min(total, limit));
    js += ",\"islands\":[";
    int cnt = std::min(total, limit);
    for (int i = 0; i < cnt; ++i) {
        const WtUvIslandRec& r = list[(size_t)i];
        if (i > 0) js += ",";
        js += "{\"islandId\":"; js += std::to_string(r.id);
        js += ",\"slot\":"; js += std::to_string(r.slot);
        js += ",\"slotName\":"; WtJsonEsc(js, (r.slot >= 0 && r.slot < (int)m.slots.size()) ? WtUtf8(m.slots[(size_t)r.slot].name) : std::string());
        js += ",\"u0\":"; WtJsonNum(js, r.u0); js += ",\"v0\":"; WtJsonNum(js, r.v0); js += ",\"u1\":"; WtJsonNum(js, r.u1); js += ",\"v1\":"; WtJsonNum(js, r.v1);
        js += ",\"area\":"; WtJsonNum(js, r.area); js += ",\"areaPct\":"; WtJsonNum(js, (r.slot >= 0 && r.slot < (int)slotArea.size() && slotArea[(size_t)r.slot] > 0) ? r.area / slotArea[(size_t)r.slot] * 100.0 : 0.0);
        js += ",\"faces\":"; js += std::to_string(r.faces);
        js += ",\"sharedTexel\":"; js += (r.shared ? "true" : "false");
        js += ",\"center\":["; WtJsonNum(js, r.cu); js += ","; WtJsonNum(js, r.cv); js += "]";
        js += ",\"bbox\":["; WtJsonNum(js, r.u0); js += ","; WtJsonNum(js, r.v0); js += ","; WtJsonNum(js, r.u1); js += ","; WtJsonNum(js, r.v1); js += "]}";
    }
    js += "]}";
    return WtWriteJsonBuf(js, out, outCap);
}
WTAPI int wt_uv_lookup_json(void* p, int slotFilter, float u, float v, int limit, char* out, int outCap) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->hasModel) return -1;
    WtModel& m = c->model;
    std::vector<WtUvIslandRec> all; std::vector<int> triIsland;
    BuildUvIslands(m, all, triIsland);
    float yaw = 0, pitch = 0, dist = 0, fov = 0, tx = 0, ty = 0, tz = 0;
    wt_get_camera(p, &yaw, &pitch, &dist, &fov, &tx, &ty, &tz);
    double cp = cos((double)pitch);
    double ex = tx + dist * cp * sin((double)yaw), ey = ty + dist * sin((double)pitch), ez = tz + dist * cp * cos((double)yaw);
    struct Cand { int k = 0, prim = 0, slot = 0; float point[3] = {0,0,0}, normal[3] = {0,0,0}; double area3d = 0, distance = 0; bool facing = false; double w0 = 0, w1 = 0, w2 = 0; };
    std::vector<Cand> cands;
    size_t nv = m.verts.size();
    for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi];
        if (slotFilter >= 0 && pr.slot != slotFilter) continue;
        for (int i = 0; i + 2 < pr.idxCount; i += 3) {
            int k = (pr.idxStart + i) / 3;
            if (k < 0 || (size_t)k >= triIsland.size() || triIsland[(size_t)k] < 0) continue;
            uint32_t ia = m.indices[(size_t)pr.idxStart + i], ib = m.indices[(size_t)pr.idxStart + i + 1], id = m.indices[(size_t)pr.idxStart + i + 2];
            if (ia >= nv || ib >= nv || id >= nv) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& D = m.verts[id];
            float minU = std::min(A.u, std::min(B.u, D.u)), maxU = std::max(A.u, std::max(B.u, D.u));
            float minV = std::min(A.v, std::min(B.v, D.v)), maxV = std::max(A.v, std::max(B.v, D.v));
            if (u < minU - 1.001f || u > maxU + 1.001f || v < minV - 1.001f || v > maxV + 1.001f) continue;
            double den = (double)(B.u - A.u) * (D.v - A.v) - (double)(D.u - A.u) * (B.v - A.v);
            if (fabs(den) < 1e-14) continue;
            bool found = false; double w1 = 0, w2 = 0, w0 = 0, du = 0, dv = 0;
            for (int tu = -1; tu <= 1 && !found; ++tu) for (int tv = -1; tv <= 1 && !found; ++tv) {
                double pu = u + tu, pv = v + tv;
                w1 = ((pu - A.u) * (D.v - A.v) - (D.u - A.u) * (pv - A.v)) / den;
                w2 = ((B.u - A.u) * (pv - A.v) - (pu - A.u) * (B.v - A.v)) / den;
                w0 = 1.0 - w1 - w2;
                if (w0 >= -1e-4 && w1 >= -1e-4 && w2 >= -1e-4) { found = true; du = tu; dv = tv; }
            }
            if (!found) continue;
            Cand cd; cd.k = k; cd.prim = pi; cd.slot = pr.slot; cd.w0 = w0; cd.w1 = w1; cd.w2 = w2;
            cd.point[0] = (float)(w0 * A.px + w1 * B.px + w2 * D.px);
            cd.point[1] = (float)(w0 * A.py + w1 * B.py + w2 * D.py);
            cd.point[2] = (float)(w0 * A.pz + w1 * B.pz + w2 * D.pz);
            double e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
            double e2x = D.px - A.px, e2y = D.py - A.py, e2z = D.pz - A.pz;
            double nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
            double nl = sqrt(nx * nx + ny * ny + nz * nz); if (nl < 1e-12) continue;
            cd.area3d = 0.5 * nl; nx /= nl; ny /= nl; nz /= nl;
            cd.normal[0] = (float)nx; cd.normal[1] = (float)ny; cd.normal[2] = (float)nz;
            double dx = ex - cd.point[0], dy = ey - cd.point[1], dz = ez - cd.point[2];
            cd.distance = sqrt(dx * dx + dy * dy + dz * dz);
            cd.facing = (nx * dx + ny * dy + nz * dz) > 0;
            cands.push_back(cd);
        }
    }
    std::sort(cands.begin(), cands.end(), [](const Cand& a, const Cand& b) {
        if (a.facing != b.facing) return a.facing;
        if (fabs(a.area3d - b.area3d) > 1e-12) return a.area3d > b.area3d;
        return a.distance < b.distance;
    });
    if (limit <= 0) limit = 16; if (limit > 128) limit = 128;
    int total = (int)cands.size();
    std::string js = "{";
    if (slotFilter >= 0 && slotFilter < (int)m.slots.size()) {
        js += "\"slot\":"; WtJsonEsc(js, WtUtf8(m.slots[(size_t)slotFilter].name)); js += ",\"slotIndex\":"; js += std::to_string(slotFilter);
    } else { js += "\"slot\":\"\",\"slotIndex\":-1"; }
    js += ",\"u\":"; WtJsonNum(js, u); js += ",\"v\":"; WtJsonNum(js, v);
    js += ",\"count\":"; js += std::to_string(total);
    js += ",\"candidates\":[";
    int cnt = std::min(total, limit);
    for (int i = 0; i < cnt; ++i) {
        const Cand& cd = cands[(size_t)i];
        if (i > 0) js += ",";
        js += "{\"faceIndex\":"; js += std::to_string(cd.k);
        js += ",\"prim\":"; js += std::to_string(cd.prim);
        js += ",\"slot\":"; js += std::to_string(cd.slot);
        js += ",\"slotName\":"; WtJsonEsc(js, (cd.slot >= 0 && cd.slot < (int)m.slots.size()) ? WtUtf8(m.slots[(size_t)cd.slot].name) : std::string());
        js += ",\"texKey\":"; WtJsonEsc(js, (cd.slot >= 0 && cd.slot < (int)m.slots.size()) ? WtUtf8(m.slots[(size_t)cd.slot].name) : std::string());
        js += ",\"tex\":"; WtJsonEsc(js, ((cd.slot >= 0 && cd.slot < (int)m.slots.size()) ? WtUtf8(m.slots[(size_t)cd.slot].name) : std::string()) + ".dds");
        js += ",\"islandId\":"; js += std::to_string((cd.k >= 0 && (size_t)cd.k < triIsland.size()) ? triIsland[(size_t)cd.k] : -1);
        js += ",\"sharedTexel\":"; js += ((cd.k >= 0 && (size_t)cd.k < m.triShared.size() && m.triShared[(size_t)cd.k]) ? "true" : "false");
        js += ",\"area3d\":"; WtJsonNum(js, cd.area3d);
        js += ",\"normal\":["; WtJsonNum(js, cd.normal[0]); js += ","; WtJsonNum(js, cd.normal[1]); js += ","; WtJsonNum(js, cd.normal[2]); js += "]";
        js += ",\"point\":["; WtJsonNum(js, cd.point[0]); js += ","; WtJsonNum(js, cd.point[1]); js += ","; WtJsonNum(js, cd.point[2]); js += "]";
        js += ",\"distance\":"; WtJsonNum(js, cd.distance);
        js += ",\"facing\":"; js += (cd.facing ? "true" : "false");
        js += ",\"bary\":["; WtJsonNum(js, cd.w0); js += ","; WtJsonNum(js, cd.w1); js += ","; WtJsonNum(js, cd.w2); js += "]}";
    }
    js += "]}";
    return WtWriteJsonBuf(js, out, outCap);
}

// ===== v26：3D→UV 多视图/多槽位受限投影 + UV 岛溢出清理 + 3D 拾取详情 =====
static inline uint32_t Wt26Hash(const uint8_t* px, size_t n) {
    uint32_t h = 2166136261u;
    for (size_t i = 0; i < n; ++i) { h ^= px[i]; h *= 16777619u; }
    return h;
}
struct Wt26View {
    int iw = 0, ih = 0;
    std::vector<uint8_t> data;
    float dir[3] = { 0, 1, 0 };
    float hMin = 0, hMax = 1, vMin = 0, vMax = 1;
    float threshold = 0.15f;
    int priority = 0, sample = 0, hi = 1, vi = 0;
    bool flipH = false, flipV = false;
};
static inline void Wt26Sample(const Wt26View& v, float fx, float fy, uint8_t out[4]) {
    out[0] = out[1] = out[2] = out[3] = 0;
    if (!v.iw || !v.ih || v.data.empty()) return;
    if (v.sample == 1) {
        int x = (int)(fx * v.iw); int y = (int)(fy * v.ih);
        if (x < 0) x = 0; if (x >= v.iw) x = v.iw - 1;
        if (y < 0) y = 0; if (y >= v.ih) y = v.ih - 1;
        const uint8_t* o = &v.data[((size_t)y * v.iw + x) * 4];
        out[0] = o[0]; out[1] = o[1]; out[2] = o[2]; out[3] = o[3]; return;
    }
    float x = fx * v.iw - 0.5f, y = fy * v.ih - 0.5f;
    int x0 = (int)floorf(x), y0 = (int)floorf(y);
    float fx1 = x - x0, fy1 = y - y0;
    float w[4] = { (1 - fx1) * (1 - fy1), fx1 * (1 - fy1), (1 - fx1) * fy1, fx1 * fy1 };
    int cx[4], cy[4];
    cx[0] = x0; cy[0] = y0; cx[1] = x0 + 1; cy[1] = y0; cx[2] = x0; cy[2] = y0 + 1; cx[3] = x0 + 1; cy[3] = y0 + 1;
    float a = 0, rr = 0, gg = 0, bb = 0;
    for (int i = 0; i < 4; ++i) {
        int px = cx[i], py = cy[i];
        if (px < 0) px = 0; if (px >= v.iw) px = v.iw - 1;
        if (py < 0) py = 0; if (py >= v.ih) py = v.ih - 1;
        const uint8_t* o = &v.data[((size_t)py * v.iw + px) * 4];
        float aa = o[3] / 255.0f;
        a += aa * w[i]; bb += o[0] * aa * w[i]; gg += o[1] * aa * w[i]; rr += o[2] * aa * w[i];
    }
    if (a <= 0.003f) return;
    out[0] = (uint8_t)std::max(0, std::min(255, (int)lroundf(bb / a)));
    out[1] = (uint8_t)std::max(0, std::min(255, (int)lroundf(gg / a)));
    out[2] = (uint8_t)std::max(0, std::min(255, (int)lroundf(rr / a)));
    out[3] = (uint8_t)std::max(0, std::min(255, (int)lroundf(a * 255.0f)));
}
WTAPI int wt_project_views(void* p, int slotFilter, const WtProjView* rawViews, int nViews,
                           int hasBase, int br, int bg, int bb, int dryRun,
                           const WtIslandSel* sels, int nSels, const int* triList, int nTris,
                           int applyLayer, float minIslandAreaPct, float minTriArea,
                           char* outJson, int outCap) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->hasModel || !rawViews || nViews <= 0) return -1;
    WtModel& m = c->model;
    uint64_t t0 = GetTickCount64();
    int nSlots = (int)m.slots.size();
    // 读取视图图片
    std::vector<Wt26View> views((size_t)nViews);
    for (int i = 0; i < nViews; ++i) {
        const WtProjView& rv = rawViews[i];
        Wt26View& v = views[(size_t)i];
        v.hi = rv.hAxis; v.vi = rv.vAxis;
        if (v.hi < 0 || v.hi > 2 || v.vi < 0 || v.vi > 2 || v.hi == v.vi) return -1;
        v.hMin = std::min(rv.hMin, rv.hMax); v.hMax = std::max(rv.hMin, rv.hMax);
        v.vMin = std::min(rv.vMin, rv.vMax); v.vMax = std::max(rv.vMin, rv.vMax);
        if (fabsf(v.hMax - v.hMin) < 1e-9f || fabsf(v.vMax - v.vMin) < 1e-9f) return -1;
        v.flipH = rv.flipH != 0; v.flipV = rv.flipV != 0;
        v.threshold = rv.threshold > 0 ? rv.threshold : 0.15f;
        v.priority = rv.priority; v.sample = rv.sample == 1 ? 1 : 0;
        double dl = sqrt((double)rv.dir[0] * rv.dir[0] + (double)rv.dir[1] * rv.dir[1] + (double)rv.dir[2] * rv.dir[2]);
        if (dl < 1e-9) { v.dir[0] = 0; v.dir[1] = 1; v.dir[2] = 0; }
        else { v.dir[0] = (float)(rv.dir[0] / dl); v.dir[1] = (float)(rv.dir[1] / dl); v.dir[2] = (float)(rv.dir[2] / dl); }
        if (!rv.path) return -1;
        std::vector<uint8_t> fileData;
        if (!ReadWholeFile(rv.path, fileData) || fileData.empty()) return -1;
        int iw = 0, ih = 0; std::vector<uint8_t> bgra;
        if (!WicDecode(fileData.data(), fileData.size(), iw, ih, bgra) || iw <= 0 || ih <= 0) return -1;
        v.iw = iw; v.ih = ih; v.data.swap(bgra);
    }
    std::vector<WtUvIslandRec> allIslands; std::vector<int> triIsland;
    BuildUvIslands(m, allIslands, triIsland);
    std::map<uint64_t, double> islandPct;
    {
        std::vector<double> slotTot((size_t)std::max(0, nSlots), 0.0);
        for (const WtUvIslandRec& r : allIslands) if (r.slot >= 0 && r.slot < nSlots) slotTot[(size_t)r.slot] += r.area;
        for (const WtUvIslandRec& r : allIslands) {
            uint64_t key = ((uint64_t)(uint32_t)r.slot << 32) | (uint32_t)r.id;
            islandPct[key] = (r.slot >= 0 && r.slot < nSlots && slotTot[(size_t)r.slot] > 0) ? r.area / slotTot[(size_t)r.slot] * 100.0 : 0.0;
        }
    }
    std::map<uint64_t, char> selSet;
    for (int i = 0; i < nSels; ++i) {
        int sl = sels[i].slot; if (sl < 0) sl = slotFilter;
        if (sl < 0 || sl >= nSlots) continue;
        if (slotFilter >= 0 && sl != slotFilter) continue;
        selSet[((uint64_t)(uint32_t)sl << 32) | (uint32_t)sels[i].islandId] = 1;
    }
    std::unordered_map<int, char> triSet;
    if (triList && nTris > 0) for (int i = 0; i < nTris; ++i) triSet[triList[i]] = 1;

    struct SlotOut {
        int W = 0, H = 0;
        std::vector<float> bestPrio, bestArea;
        std::vector<uint8_t> out;
        int faces = 0, facesSkipped = 0, facesNoView = 0, islandSkipped = 0, areaSkipped = 0, texels = 0, written = 0, baseHits = 0, overwritten = 0;
        std::vector<int> hits;
        int layer = 0, changedPx = 0, x0 = 0, y0 = 0, x1 = -1, y1 = -1;
        uint32_t hash = 0;
        bool applied = false;
    };
    std::vector<SlotOut> st((size_t)nSlots);
    for (int si = 0; si < nSlots; ++si) {
        if (slotFilter >= 0 && si != slotFilter) continue;
        WtSlot& s = m.slots[(size_t)si];
        st[(size_t)si].W = s.W; st[(size_t)si].H = s.H;
        size_t np = (size_t)s.W * s.H;
        st[(size_t)si].bestPrio.assign(np, -2e9f);
        st[(size_t)si].bestArea.assign(np, 0.0f);
        st[(size_t)si].out.assign(np * 4, 0);
        st[(size_t)si].hits.assign((size_t)nViews, 0);
    }
    size_t nv = m.verts.size();
    const float BASE_PRIO = -1e6f;
    for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi];
        int si = pr.slot;
        if (si < 0 || si >= nSlots) continue;
        if (slotFilter >= 0 && si != slotFilter) continue;
        SlotOut& so = st[(size_t)si];
        int W = so.W, H = so.H;
        if (W <= 0 || H <= 0) continue;
        for (int ii = 0; ii + 2 < pr.idxCount; ii += 3) {
            int k = (pr.idxStart + ii) / 3;
            if (k < 0 || (size_t)k >= triIsland.size()) continue;
            int isl = triIsland[(size_t)k];
            if (isl < 0) continue;
            uint64_t key = ((uint64_t)(uint32_t)si << 32) | (uint32_t)isl;
            if (!selSet.empty() && !selSet.count(key)) { so.islandSkipped++; continue; }
            if (minIslandAreaPct > 0) {
                auto itp = islandPct.find(key);
                if (itp == islandPct.end() || itp->second < minIslandAreaPct) { so.islandSkipped++; continue; }
            }
            if (!triSet.empty() && !triSet.count(k)) continue;
            uint32_t ia = m.indices[(size_t)pr.idxStart + ii], ib = m.indices[(size_t)pr.idxStart + ii + 1], ic = m.indices[(size_t)pr.idxStart + ii + 2];
            if (ia >= nv || ib >= nv || ic >= nv) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& C = m.verts[ic];
            so.faces++;
            float duv = std::max(A.u, std::max(B.u, C.u)) - std::min(A.u, std::min(B.u, C.u));
            float dvv = std::max(A.v, std::max(B.v, C.v)) - std::min(A.v, std::min(B.v, C.v));
            if (duv > 0.8f || dvv > 0.8f) { so.facesSkipped++; continue; }
            float p0x = A.u * W, p0y = A.v * H;
            float p1x = B.u * W, p1y = B.v * H;
            float p2x = C.u * W, p2y = C.v * H;
            double area = (double)(p1x - p0x) * (p2y - p0y) - (double)(p1y - p0y) * (p2x - p0x);
            if (!std::isfinite(area) || fabs(area) < 1e-9) { so.facesSkipped++; continue; }
            float invA = (float)(1.0 / area);
            // 3D 法线/面积
            double e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
            double e2x = C.px - A.px, e2y = C.py - A.py, e2z = C.pz - A.pz;
            double nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
            double nl = sqrt(nx * nx + ny * ny + nz * nz);
            if (nl < 1e-12) { so.facesSkipped++; continue; }
            double area3d = 0.5 * nl; nx /= nl; ny /= nl; nz /= nl;
            if (minTriArea > 0 && area3d < minTriArea) { so.areaSkipped++; continue; }
            int vi = -1; double bestDot = -2;
            for (int q = 0; q < nViews; ++q) {
                const Wt26View& vv = views[(size_t)q];
                double dd = nx * vv.dir[0] + ny * vv.dir[1] + nz * vv.dir[2];
                if (dd > bestDot) { bestDot = dd; vi = q; }
            }
            const Wt26View* vw = (vi >= 0 && bestDot >= views[(size_t)vi].threshold) ? &views[(size_t)vi] : nullptr;
            if (!vw) { so.facesNoView++; if (!hasBase) continue; }
            float prio = vw ? (vw->priority != 0 ? (float)vw->priority : (float)(nViews - vi + 1)) : (BASE_PRIO - 1.0f);
            float basePrio = BASE_PRIO;
            int x0 = std::max(0, (int)floorf(std::min(p0x, std::min(p1x, p2x))));
            int x1 = std::min(W - 1, (int)floorf(std::max(p0x, std::max(p1x, p2x))));
            int y0 = std::max(0, (int)floorf(std::min(p0y, std::min(p1y, p2y))));
            int y1 = std::min(H - 1, (int)floorf(std::max(p0y, std::max(p1y, p2y))));
            if (x1 < x0 || y1 < y0) { so.facesSkipped++; continue; }
            float invH = vw ? 1.0f / (vw->hMax - vw->hMin) : 0.0f;
            float invV = vw ? 1.0f / (vw->vMax - vw->vMin) : 0.0f;
            float farea = (float)area3d;
            for (int py = y0; py <= y1; ++py) {
                float cy = py + 0.5f;
                size_t rowBase = (size_t)py * W;
                for (int px = x0; px <= x1; ++px) {
                    float cx = px + 0.5f;
                    float w0 = ((p1x - cx) * (p2y - cy) - (p1y - cy) * (p2x - cx)) * invA;
                    if (w0 < -1e-4f) continue;
                    float w1 = ((p2x - cx) * (p0y - cy) - (p2y - cy) * (p0x - cx)) * invA;
                    if (w1 < -1e-4f) continue;
                    float w2 = 1.0f - w0 - w1;
                    if (w2 < -1e-4f) continue;
                    size_t pi2 = rowBase + (size_t)px;
                    size_t oi = pi2 * 4;
                    uint8_t s4[4] = { 0, 0, 0, 0 };
                    bool got = false;
                    if (vw) {
                        float P[3];
                        P[0] = w0 * A.px + w1 * B.px + w2 * C.px;
                        P[1] = w0 * A.py + w1 * B.py + w2 * C.py;
                        P[2] = w0 * A.pz + w1 * B.pz + w2 * C.pz;
                        float Hv = P[vw->hi], Vv = P[vw->vi];
                        float fx = (Hv - vw->hMin) * invH; if (vw->flipH) fx = 1.0f - fx;
                        float fy = 1.0f - (Vv - vw->vMin) * invV; if (vw->flipV) fy = 1.0f - fy;
                        if (fx >= 0 && fx < 1 && fy >= 0 && fy < 1) {
                            Wt26Sample(*vw, fx, fy, s4);
                            if (s4[3] > 1) got = true;
                        }
                    }
                    if (got) {
                        float cur = so.bestPrio[pi2];
                        if (prio > cur || (prio == cur && farea > so.bestArea[pi2])) {
                            if (cur > BASE_PRIO + 0.5f) so.overwritten++;
                            so.out[oi] = s4[0]; so.out[oi + 1] = s4[1]; so.out[oi + 2] = s4[2]; so.out[oi + 3] = s4[3];
                            so.bestPrio[pi2] = prio; so.bestArea[pi2] = farea;
                            if (vw && vi >= 0) so.hits[(size_t)vi]++;
                            so.texels++;
                        }
                    } else if (hasBase && so.bestPrio[pi2] < basePrio + 0.5f) {
                        so.out[oi] = (uint8_t)bb; so.out[oi + 1] = (uint8_t)bg; so.out[oi + 2] = (uint8_t)br; so.out[oi + 3] = 255;
                        so.bestPrio[pi2] = BASE_PRIO; so.bestArea[pi2] = 0.0f;
                        so.baseHits++;
                        so.texels++;
                    }
                }
            }
        }
    }
    // 写入各槽位活动层（source-over），并记录撤销
    bool anyApplied = false;
    for (int si = 0; si < nSlots; ++si) {
        SlotOut& so = st[(size_t)si];
        if (so.W <= 0 || so.H <= 0) continue;
        WtSlot& s = m.slots[(size_t)si];
        int li = applyLayer > 0 ? applyLayer : (s.active >= 1 ? s.active : 1);
        if (li < 1) li = 1; if (li > 15) li = 15;
        so.layer = li;
        size_t W = (size_t)so.W, H = (size_t)so.H, np = W * H;
        // 当前层像素用于计算变化 / 合成
        std::vector<uint8_t> oldPx;
        bool haveLayer = false;
        if (li < (int)s.layers.size() && s.layers[(size_t)li].px.size() == np * 4) { oldPx = s.layers[(size_t)li].px; haveLayer = true; }
        else {
            oldPx.assign(np * 4, 0);
            // 若层不存在：读取底图作为合成参考（dryRun 统计用；正式写入会创建透明层并按底图已有不透明度合成？）
        }
        std::vector<uint8_t> newPx = oldPx;
        int changed = 0, bx0 = (int)W, by0 = (int)H, bx1 = -1, by1 = -1;
        int written = 0;
        for (size_t i = 0; i < np; ++i) {
            const uint8_t* src = &so.out[i * 4];
            int sa = src[3];
            if (sa <= 0) continue;
            written++;
            size_t o = i * 4;
            int db = newPx[o], dg = newPx[o + 1], dr = newPx[o + 2], da = newPx[o + 3];
            float a = sa / 255.0f, dstA = da / 255.0f;
            float outA = a + dstA * (1.0f - a);
            uint8_t nr, ng, nb, na;
            if (outA <= 0.0001f) { nr = ng = nb = na = 0; }
            else {
                float inv = 1.0f / outA;
                nb = (uint8_t)std::max(0, std::min(255, (int)lroundf((src[0] * a + db * dstA * (1.0f - a)) * inv)));
                ng = (uint8_t)std::max(0, std::min(255, (int)lroundf((src[1] * a + dg * dstA * (1.0f - a)) * inv)));
                nr = (uint8_t)std::max(0, std::min(255, (int)lroundf((src[2] * a + dr * dstA * (1.0f - a)) * inv)));
                na = (uint8_t)std::max(0, std::min(255, (int)lroundf(outA * 255.0f)));
            }
            if (nr != db || ng != dg || nb != dr || na != da) {
                changed++;
                int x = (int)(i % W), y = (int)(i / W);
                if (x < bx0) bx0 = x; if (x > bx1) bx1 = x; if (y < by0) by0 = y; if (y > by1) by1 = y;
            }
            newPx[o] = nb; newPx[o + 1] = ng; newPx[o + 2] = nr; newPx[o + 3] = na;
        }
        so.written = written; so.changedPx = changed;
        so.x0 = bx0; so.y0 = by0; so.x1 = bx1; so.y1 = by1;
        so.hash = Wt26Hash(newPx.data(), newPx.size());
        if (!dryRun && changed > 0) {
            if ((int)s.layers.size() <= li) s.layers.resize((size_t)li + 1);
            EnsureLayerPx(s, li);
            WtLayer& L = s.layers[(size_t)li];
            if (L.px.size() != np * 4) L.px.assign(np * 4, 0);
            // 撤销记录（bbox 切片）
            int uw = bx1 - bx0 + 1, uh = by1 - by0 + 1;
            if (uw > 0 && uh > 0) {
                WtUndo u; u.slot = si; u.layer = li; u.x0 = bx0; u.y0 = by0; u.x1 = bx1 + 1; u.y1 = by1 + 1;
                u.oldPx.resize((size_t)uw * uh * 4); u.newPx.resize((size_t)uw * uh * 4);
                for (int y = 0; y < uh; ++y) {
                    size_t off = ((size_t)(by0 + y) * W + bx0) * 4;
                    memcpy(&u.oldPx[(size_t)y * uw * 4], &oldPx[off], (size_t)uw * 4);
                    memcpy(&u.newPx[(size_t)y * uw * 4], &newPx[off], (size_t)uw * 4);
                }
                c->undoStack.push_back(std::move(u));
                if (c->undoStack.size() > 80) c->undoStack.erase(c->undoStack.begin());
                c->redoStack.clear();
            }
            L.px.swap(newPx);
            L.painted = true;
            MarkSlotDirty(s, bx0, by0, bx1 + 1, by1 + 1);
            FlushSlotDirty(c, s);
            so.applied = true;
            anyApplied = true;
        }
    }
    if (anyApplied) RenderFrame(c);
    // 输出 JSON
    uint64_t elapsed = GetTickCount64() - t0;
    std::string js = "{\"ok\":true,\"dryRun\":"; js += (dryRun ? "true" : "false");
    js += ",\"applied\":"; js += (anyApplied ? "true" : "false");
    js += ",\"spillPx\":0,\"projectedInsideTargetOnly\":true,\"elapsedMs\":"; js += std::to_string(elapsed);
    js += ",\"views\":"; js += std::to_string(nViews);
    js += ",\"perSlot\":[";
    int nSw = 0; long long totalTexels = 0, totalWritten = 0, totalChanged = 0, totalFaces = 0;
    for (int si = 0; si < nSlots; ++si) {
        SlotOut& so = st[(size_t)si];
        if (so.W <= 0) continue;
        if (nSw++ > 0) js += ",";
        js += "{\"slot\":"; js += std::to_string(si);
        js += ",\"slotName\":"; WtJsonEsc(js, WtUtf8(m.slots[(size_t)si].name));
        js += ",\"width\":"; js += std::to_string(so.W);
        js += ",\"height\":"; js += std::to_string(so.H);
        js += ",\"layer\":"; js += std::to_string(so.layer);
        js += ",\"faces\":"; js += std::to_string(so.faces);
        js += ",\"facesSkipped\":"; js += std::to_string(so.facesSkipped);
        js += ",\"facesNoView\":"; js += std::to_string(so.facesNoView);
        js += ",\"islandSkipped\":"; js += std::to_string(so.islandSkipped);
        js += ",\"areaSkipped\":"; js += std::to_string(so.areaSkipped);
        js += ",\"texels\":"; js += std::to_string(so.texels);
        js += ",\"writtenTexels\":"; js += std::to_string(so.written);
        js += ",\"changedPx\":"; js += std::to_string(so.changedPx);
        js += ",\"baseHits\":"; js += std::to_string(so.baseHits);
        js += ",\"overwritten\":"; js += std::to_string(so.overwritten);
        js += ",\"viewHits\":["; for (int q = 0; q < nViews; ++q) { if (q) js += ","; js += std::to_string(so.hits[(size_t)q]); } js += "]";
        js += ",\"bbox\":["; js += std::to_string(so.x0); js += ","; js += std::to_string(so.y0); js += ","; js += std::to_string(so.x1); js += ","; js += std::to_string(so.y1); js += "]";
        js += ",\"applied\":"; js += (so.applied ? "true" : "false");
        char hb[24]; snprintf(hb, sizeof(hb), "%08X", so.hash); js += ",\"hash\":\""; js += hb; js += "\"}";
        totalTexels += so.texels; totalWritten += so.written; totalChanged += so.changedPx; totalFaces += so.faces;
    }
    js += "],\"texels\":"; js += std::to_string(totalTexels);
    js += ",\"writtenTexels\":"; js += std::to_string(totalWritten);
    js += ",\"changedPx\":"; js += std::to_string(totalChanged);
    js += ",\"faces\":"; js += std::to_string(totalFaces);
    js += ",\"islandFilter\":"; js += std::to_string(nSels);
    js += ",\"minIslandAreaPct\":"; WtJsonNum(js, minIslandAreaPct);
    js += "}";
    return WtWriteJsonBuf(js, outJson, outCap);
}

WTAPI int wt_restore_outside_islands(void* p, int slot, int layer, const WtIslandSel* sels, int nSels, int dryRun, char* outJson, int outCap) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->hasModel || slot < 0 || slot >= (int)c->model.slots.size()) return -1;
    WtModel& m = c->model; WtSlot& s = m.slots[(size_t)slot];
    int W = s.W, H = s.H, li = layer;
    if (li <= 0) li = s.active >= 1 ? s.active : 1;
    if (li > 15) li = 15;
    if (li >= (int)s.layers.size()) { EnsureLayerPx(s, li); }
    EnsureLayerPx(s, li);
    WtLayer& L = s.layers[(size_t)li];
    if (L.px.size() != (size_t)W * H * 4) L.px.assign((size_t)W * H * 4, 0);
    std::vector<uint8_t> allowed((size_t)W * H, 0);
    size_t allowedTexels = 0;
    if (nSels > 0) {
        std::vector<WtUvIslandRec> allIslands; std::vector<int> triIsland;
        BuildUvIslands(m, allIslands, triIsland);
        std::map<uint64_t, char> selSet;
        for (int i = 0; i < nSels; ++i) {
            int sl = sels[i].slot; if (sl < 0) sl = slot;
            if (sl == slot) selSet[((uint64_t)(uint32_t)slot << 32) | (uint32_t)sels[i].islandId] = 1;
        }
        if (selSet.empty()) return -1;
        size_t nv = m.verts.size();
        for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
            const WtPrim& pr = m.prims[pi]; if (pr.slot != slot) continue;
            for (int ii = 0; ii + 2 < pr.idxCount; ii += 3) {
                int k = (pr.idxStart + ii) / 3;
                if (k < 0 || (size_t)k >= triIsland.size()) continue;
                int isl = triIsland[(size_t)k];
                uint64_t key = ((uint64_t)(uint32_t)slot << 32) | (uint32_t)isl;
                if (!selSet.count(key)) continue;
                uint32_t ia = m.indices[(size_t)pr.idxStart + ii], ib = m.indices[(size_t)pr.idxStart + ii + 1], ic = m.indices[(size_t)pr.idxStart + ii + 2];
                if (ia >= nv || ib >= nv || ic >= nv) continue;
                const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& C = m.verts[ic];
                float duv = std::max(A.u, std::max(B.u, C.u)) - std::min(A.u, std::min(B.u, C.u));
                float dvv = std::max(A.v, std::max(B.v, C.v)) - std::min(A.v, std::min(B.v, C.v));
                if (duv > 0.8f || dvv > 0.8f) continue;
                float p0x = A.u * W, p0y = A.v * H, p1x = B.u * W, p1y = B.v * H, p2x = C.u * W, p2y = C.v * H;
                double area = (double)(p1x - p0x) * (p2y - p0y) - (double)(p1y - p0y) * (p2x - p0x);
                if (!std::isfinite(area) || fabs(area) < 1e-9) continue;
                float invA = (float)(1.0 / area);
                int x0 = std::max(0, (int)floorf(std::min(p0x, std::min(p1x, p2x))));
                int x1 = std::min(W - 1, (int)floorf(std::max(p0x, std::max(p1x, p2x))));
                int y0 = std::max(0, (int)floorf(std::min(p0y, std::min(p1y, p2y))));
                int y1 = std::min(H - 1, (int)floorf(std::max(p0y, std::max(p1y, p2y))));
                for (int py = y0; py <= y1; ++py) {
                    float cy = py + 0.5f;
                    for (int px = x0; px <= x1; ++px) {
                        float cx = px + 0.5f;
                        float w0 = ((p1x - cx) * (p2y - cy) - (p1y - cy) * (p2x - cx)) * invA;
                        if (w0 < -1e-4f) continue;
                        float w1 = ((p2x - cx) * (p0y - cy) - (p2y - cy) * (p0x - cx)) * invA;
                        if (w1 < -1e-4f) continue;
                        float w2 = 1.0f - w0 - w1;
                        if (w2 < -1e-4f) continue;
                        allowed[(size_t)py * W + px] = 1;
                    }
                }
            }
        }
        for (size_t i = 0; i < allowed.size(); ++i) if (allowed[i]) allowedTexels++;
    } else {
        allowedTexels = (size_t)W * H;
    }
    const std::vector<uint8_t>& base = s.base;
    bool hasBase = base.size() == L.px.size();
    std::vector<uint8_t> oldPx;
    if (!dryRun) oldPx = L.px;
    long long insideChanged = 0, spill = 0; int bx0 = W, by0 = H, bx1 = -1, by1 = -1;
    for (int y = 0; y < H; ++y) for (int x = 0; x < W; ++x) {
        size_t o = ((size_t)y * W + x) * 4;
        bool diff;
        // 透明像素视为未绘制（初始空图层/擦除不算溢出）
        if (L.px[o + 3] == 0) diff = false;
        else if (hasBase) diff = (L.px[o] != base[o] || L.px[o + 1] != base[o + 1] || L.px[o + 2] != base[o + 2] || L.px[o + 3] != base[o + 3]);
        else diff = true;
        if (!diff) continue;
        if (allowed[(size_t)y * W + x]) { insideChanged++; continue; }
        spill++;
        if (x < bx0) bx0 = x; if (x > bx1) bx1 = x; if (y < by0) by0 = y; if (y > by1) by1 = y;
        if (!dryRun && hasBase) {
            L.px[o] = base[o]; L.px[o + 1] = base[o + 1]; L.px[o + 2] = base[o + 2]; L.px[o + 3] = base[o + 3];
        }
    }
    bool applied = false;
    if (!dryRun && spill > 0) {
        if (hasBase && !oldPx.empty()) {
            int uw = bx1 - bx0 + 1, uh = by1 - by0 + 1;
            WtUndo u; u.slot = slot; u.layer = li; u.x0 = bx0; u.y0 = by0; u.x1 = bx1 + 1; u.y1 = by1 + 1;
            u.oldPx.resize((size_t)uw * uh * 4); u.newPx.resize((size_t)uw * uh * 4);
            for (int y = 0; y < uh; ++y) {
                size_t off = ((size_t)(by0 + y) * W + bx0) * 4;
                memcpy(&u.oldPx[(size_t)y * uw * 4], &oldPx[off], (size_t)uw * 4);
                memcpy(&u.newPx[(size_t)y * uw * 4], &L.px[off], (size_t)uw * 4);
            }
            c->undoStack.push_back(std::move(u));
            if (c->undoStack.size() > 80) c->undoStack.erase(c->undoStack.begin());
            c->redoStack.clear();
        }
        if (!hasBase) {
            // 无底图可还原时，直接清透明空白
            for (int y = 0; y < H; ++y) for (int x = 0; x < W; ++x) if (!allowed[(size_t)y * W + x]) {
                size_t o = ((size_t)y * W + x) * 4; L.px[o] = L.px[o + 1] = L.px[o + 2] = L.px[o + 3] = 0;
            }
        }
        L.painted = true;
        MarkSlotDirty(s, bx0, by0, bx1 + 1, by1 + 1);
        FlushSlotDirty(c, s);
        RenderFrame(c);
        applied = true;
    }
    std::string js = "{\"ok\":true,\"slot\":"; js += std::to_string(slot);
    js += ",\"slotName\":"; WtJsonEsc(js, WtUtf8(s.name));
    js += ",\"layer\":"; js += std::to_string(li);
    js += ",\"dryRun\":"; js += (dryRun ? "true" : "false");
    js += ",\"applied\":"; js += (applied ? "true" : "false");
    js += ",\"allowedTexels\":"; js += std::to_string(allowedTexels);
    js += ",\"insideChangedPx\":"; js += std::to_string(insideChanged);
    js += ",\"spillPxBefore\":"; js += std::to_string(spill);
    js += ",\"restoredPx\":"; js += std::to_string(applied ? spill : 0);
    js += ",\"spillPx\":"; js += std::to_string(dryRun ? spill : 0);
    js += ",\"bbox\":["; js += std::to_string(bx1 < 0 ? 0 : bx0); js += ","; js += std::to_string(by1 < 0 ? 0 : by0); js += ","; js += std::to_string(bx1); js += ","; js += std::to_string(by1); js += "]";
    char hb[24]; snprintf(hb, sizeof(hb), "%08X", Wt26Hash(L.px.data(), L.px.size()));
    js += ",\"hash\":\""; js += hb; js += "\"}";
    return WtWriteJsonBuf(js, outJson, outCap);
}

WTAPI int wt_pick_info(void* p, int x, int y, int* outSlot, int* outTri, int* outIsland, float* outU, float* outV) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->hasModel) return 0;
    float u = 0, v = 0; int slot = -1;
    if (!PickPixel(c, x, y, u, v, slot)) return 0;
    if (slot < 0 || slot >= (int)c->model.slots.size()) return 0;
    WtModel& m = c->model;
    std::vector<WtUvIslandRec> allIslands; std::vector<int> triIsland;
    BuildUvIslands(m, allIslands, triIsland);
    size_t nv = m.verts.size();
    int bestK = -1, bestIsl = -1; double bestArea = -1;
    for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi]; if (pr.slot != slot) continue;
        for (int ii = 0; ii + 2 < pr.idxCount; ii += 3) {
            int k = (pr.idxStart + ii) / 3;
            if (k < 0 || (size_t)k >= triIsland.size()) continue;
            uint32_t ia = m.indices[(size_t)pr.idxStart + ii], ib = m.indices[(size_t)pr.idxStart + ii + 1], ic = m.indices[(size_t)pr.idxStart + ii + 2];
            if (ia >= nv || ib >= nv || ic >= nv) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& C = m.verts[ic];
            double den = (double)(B.u - A.u) * (C.v - A.v) - (double)(C.u - A.u) * (B.v - A.v);
            if (fabs(den) < 1e-14) continue;
            bool hit = false;
            for (int tu = -1; tu <= 1 && !hit; ++tu) for (int tv = -1; tv <= 1 && !hit; ++tv) {
                double pu = u + tu, pv = v + tv;
                double w1 = ((pu - A.u) * (C.v - A.v) - (C.u - A.u) * (pv - A.v)) / den;
                double w2 = ((B.u - A.u) * (pv - A.v) - (pu - A.u) * (B.v - A.v)) / den;
                double w0 = 1.0 - w1 - w2;
                if (w0 >= -1e-3 && w1 >= -1e-3 && w2 >= -1e-3) hit = true;
            }
            if (!hit) continue;
            double e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
            double e2x = C.px - A.px, e2y = C.py - A.py, e2z = C.pz - A.pz;
            double nx = e1y * e2z - e1z * e2y, ny = e1z * e2x - e1x * e2z, nz = e1x * e2y - e1y * e2x;
            double a3 = 0.5 * sqrt(nx * nx + ny * ny + nz * nz);
            if (a3 > bestArea) { bestArea = a3; bestK = k; bestIsl = triIsland[(size_t)k]; }
        }
    }
    if (outSlot) *outSlot = slot;
    if (outTri) *outTri = bestK;
    if (outIsland) *outIsland = bestIsl;
    if (outU) *outU = u;
    if (outV) *outV = v;
    return 1;
}

struct Wt26IslGeo {
    int slot = -1, id = -1, faces = 0;
    double area3d = 0, nx = 0, ny = 0, nz = 0;
    double mn[3] = { 1e30, 1e30, 1e30 }, mx[3] = { -1e30, -1e30, -1e30 };
    double csum[3] = { 0, 0, 0 }, carea = 0;
};
WTAPI int wt_island_geo_json(void* p, int slotFilter, char* outJson, int outCap) {
    WtCtx* c = (WtCtx*)p;
    if (!c || !c->hasModel) return -1;
    WtModel& m = c->model;
    std::vector<WtUvIslandRec> allIslands; std::vector<int> triIsland;
    BuildUvIslands(m, allIslands, triIsland);
    std::map<uint64_t, Wt26IslGeo> gm;
    for (const WtUvIslandRec& r : allIslands) {
        if (slotFilter >= 0 && r.slot != slotFilter) continue;
        uint64_t key = ((uint64_t)(uint32_t)r.slot << 32) | (uint32_t)r.id;
        Wt26IslGeo& g = gm[key]; g.slot = r.slot; g.id = r.id;
    }
    size_t nv = m.verts.size();
    for (int pi = 0; pi < (int)m.prims.size(); ++pi) {
        const WtPrim& pr = m.prims[pi];
        if (slotFilter >= 0 && pr.slot != slotFilter) continue;
        for (int ii = 0; ii + 2 < pr.idxCount; ii += 3) {
            int k = (pr.idxStart + ii) / 3;
            if (k < 0 || (size_t)k >= triIsland.size()) continue;
            int isl = triIsland[(size_t)k]; if (isl < 0) continue;
            uint64_t key = ((uint64_t)(uint32_t)pr.slot << 32) | (uint32_t)isl;
            auto it = gm.find(key); if (it == gm.end()) continue;
            uint32_t ia = m.indices[(size_t)pr.idxStart + ii], ib = m.indices[(size_t)pr.idxStart + ii + 1], ic = m.indices[(size_t)pr.idxStart + ii + 2];
            if (ia >= nv || ib >= nv || ic >= nv) continue;
            const WtVertex& A = m.verts[ia]; const WtVertex& B = m.verts[ib]; const WtVertex& C = m.verts[ic];
            double e1x = B.px - A.px, e1y = B.py - A.py, e1z = B.pz - A.pz;
            double e2x = C.px - A.px, e2y = C.py - A.py, e2z = C.pz - A.pz;
            double cx = e1y * e2z - e1z * e2y, cy = e1z * e2x - e1x * e2z, cz = e1x * e2y - e1y * e2x;
            double a2 = sqrt(cx * cx + cy * cy + cz * cz);
            if (a2 < 1e-12) continue;
            Wt26IslGeo& g = it->second;
            g.faces++; g.area3d += 0.5 * a2; g.nx += cx; g.ny += cy; g.nz += cz;
            double pts[3][3] = { { A.px, A.py, A.pz }, { B.px, B.py, B.pz }, { C.px, C.py, C.pz } };
            for (int q = 0; q < 3; ++q) for (int a = 0; a < 3; ++a) { g.mn[a] = std::min(g.mn[a], pts[q][a]); g.mx[a] = std::max(g.mx[a], pts[q][a]); g.csum[a] += (pts[q][a] / 3.0) * (0.5 * a2); }
            g.carea += 0.5 * a2;
        }
    }
    std::vector<WtUvIslandRec> recById(allIslands.size());
    std::map<std::pair<int, int>, const WtUvIslandRec*> recMap;
    std::vector<double> slotTot((size_t)std::max(0, (int)m.slots.size()), 0.0);
    for (const WtUvIslandRec& r : allIslands) if (r.slot >= 0 && r.slot < (int)m.slots.size()) { slotTot[(size_t)r.slot] += r.area; recMap[std::make_pair(r.slot, r.id)] = &r; }
    std::string js = "{\"ok\":true,\"slots\":[";
    bool firstSlot = true;
    for (int si = 0; si < (int)m.slots.size(); ++si) {
        if (slotFilter >= 0 && si != slotFilter) continue;
        if (!firstSlot) js += ","; firstSlot = false;
        js += "{\"slot\":"; js += std::to_string(si);
        js += ",\"slotName\":"; WtJsonEsc(js, WtUtf8(m.slots[(size_t)si].name));
        js += ",\"islands\":[";
        bool first = true;
        for (auto& kv : gm) {
            Wt26IslGeo& g = kv.second; if (g.slot != si) continue;
            if (!first) js += ","; first = false;
            double nl = sqrt(g.nx * g.nx + g.ny * g.ny + g.nz * g.nz); if (nl < 1e-12) nl = 1;
            auto it = recMap.find(std::make_pair(si, g.id));
            double areaPct = (it != recMap.end() && slotTot[(size_t)si] > 0) ? it->second->area / slotTot[(size_t)si] * 100.0 : 0.0;
            js += "{\"islandId\":"; js += std::to_string(g.id);
            js += ",\"faces\":"; js += std::to_string(g.faces);
            js += ",\"area3d\":"; WtJsonNum(js, (float)(g.area3d > 0 ? g.area3d : 0.0));
            js += ",\"areaPct\":"; WtJsonNum(js, (float)areaPct);
            js += ",\"normal\":["; WtJsonNum(js, (float)(g.nx / nl)); js += ","; WtJsonNum(js, (float)(g.ny / nl)); js += ","; WtJsonNum(js, (float)(g.nz / nl)); js += "]";
            js += ",\"center\":[";
            for (int a = 0; a < 3; ++a) { if (a) js += ","; WtJsonNum(js, (float)(g.carea > 0 ? g.csum[a] / g.carea : 0.0)); }
            js += "],\"bbox3d\":["; for (int a = 0; a < 3; ++a) { if (a) js += ","; WtJsonNum(js, (float)g.mn[a]); } js += ","; for (int a = 0; a < 3; ++a) { if (a) js += ","; WtJsonNum(js, (float)g.mx[a]); } js += "]}";
        }
        js += "]}";
    }
    js += "]}";
    return WtWriteJsonBuf(js, outJson, outCap);
}

} // extern "C"

WTAPI int wt_write_dds_bgra(const wchar_t* path, const unsigned char* bgra, int w, int h, int format) {
    if (!path || !bgra || w <= 0 || h <= 0) return 0;
    std::vector<uint8_t> v(bgra, bgra + (size_t)w * h * 4);
    std::wstring err;
    if (!WriteDdsFile(path, v, w, h, format, err)) { SetErrorGlobal(err.c_str()); return 0; }
    return 1;
}
