// 战雷涂装工坊 · 原生内核：WIC 解码/编码、GLB 解析、DDS(BC1/BC3+mip) 编码、BLK 生成
#include "wtcore_internal.h"
#include <cstring>
#include <cstdlib>

// ---------------- 字符串 / 文件 ----------------
std::wstring Utf8ToWide(const std::string& s) {
    if (s.empty()) return L"";
    int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0);
    std::wstring w(n, 0);
    MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &w[0], n);
    return w;
}
std::string WideToUtf8(const std::wstring& s) {
    if (s.empty()) return "";
    int n = WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0, nullptr, nullptr);
    std::string r(n, 0);
    WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), &r[0], n, nullptr, nullptr);
    return r;
}
std::wstring LowerExt(const std::wstring& path) {
    size_t p = path.find_last_of(L'.');
    if (p == std::wstring::npos) return L"";
    std::wstring e = path.substr(p + 1);
    for (auto& ch : e) ch = towlower(ch);
    return e;
}
std::wstring FileName(const std::wstring& path) {
    size_t p = path.find_last_of(L"\\/");
    return p == std::wstring::npos ? path : path.substr(p + 1);
}
std::wstring FileStem(const std::wstring& path) {
    std::wstring f = FileName(path);
    size_t p = f.find_last_of(L'.');
    return p == std::wstring::npos ? f : f.substr(0, p);
}
std::wstring JoinPath(const std::wstring& a, const std::wstring& b) {
    if (a.empty()) return b;
    if (a.back() == L'\\' || a.back() == L'/') return a + b;
    return a + L"\\" + b;
}
bool FileExistsW(const std::wstring& p) {
    DWORD a = GetFileAttributesW(p.c_str());
    return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY);
}
bool MakeDirs(const std::wstring& dir) {
    if (dir.empty()) return false;
    if (GetFileAttributesW(dir.c_str()) != INVALID_FILE_ATTRIBUTES) return true;
    std::wstring tmp = dir;
    for (auto& ch : tmp) if (ch == L'/') ch = L'\\';
    size_t pos = 0;
    if (tmp.size() >= 2 && tmp[1] == L':') pos = 2;
    while (true) {
        size_t p = tmp.find(L'\\', pos + (pos == 0 ? 0 : 1));
        std::wstring sub = (p == std::wstring::npos) ? tmp : tmp.substr(0, p);
        if (!sub.empty() && sub.back() != L':') CreateDirectoryW(sub.c_str(), nullptr);
        if (p == std::wstring::npos) break;
        pos = p;
    }
    return GetFileAttributesW(dir.c_str()) != INVALID_FILE_ATTRIBUTES;
}
void WtLog(const wchar_t* fmt, ...) {
    wchar_t buf[2048];
    va_list ap; va_start(ap, fmt);
    _vsnwprintf_s(buf, _countof(buf), _TRUNCATE, fmt, ap);
    va_end(ap);
    OutputDebugStringW(buf);
    OutputDebugStringW(L"\n");
    static FILE* fp = nullptr;
    static bool tried = false;
    if (!tried) {
        tried = true;
        wchar_t p[MAX_PATH] = { 0 };
        if (GetEnvironmentVariableW(L"WT_LOG", p, MAX_PATH) > 0) {
            fp = _wfopen(p, L"a, ccs=UTF-8");
            if (fp) { fputws(L"---- wtcore log ----\n", fp); fflush(fp); }
        }
    }
    if (fp) { fputws(buf, fp); fputwc(L'\n', fp); fflush(fp); }
}
void WtSetError(WtCtx* c, const wchar_t* fmt, ...) {
    wchar_t buf[1024];
    va_list ap; va_start(ap, fmt);
    _vsnwprintf_s(buf, _countof(buf), _TRUNCATE, fmt, ap);
    va_end(ap);
    if (c) c->lastError = buf;
    WtLog(L"[err] %s", buf);
}
bool ReadWholeFile(const wchar_t* path, std::vector<uint8_t>& out) {
    FILE* f = _wfopen(path, L"rb");
    if (!f) return false;
    _fseeki64(f, 0, SEEK_END);
    long long len = _ftelli64(f);
    _fseeki64(f, 0, SEEK_SET);
    if (len < 0) { fclose(f); return false; }
    out.resize((size_t)len);
    size_t rd = len > 0 ? fread(out.data(), 1, (size_t)len, f) : 0;
    fclose(f);
    return rd == (size_t)len;
}
bool WriteTextFileUtf8(const wchar_t* path, const std::wstring& text) {
    FILE* f = _wfopen(path, L"wb");
    if (!f) return false;
    std::string u = WideToUtf8(text);
    // 去掉 UTF-8 BOM（如果有）
    if (u.size() >= 3 && (unsigned char)u[0] == 0xEF && (unsigned char)u[1] == 0xBB && (unsigned char)u[2] == 0xBF) u = u.substr(3);
    size_t wr = fwrite(u.data(), 1, u.size(), f);
    fclose(f);
    return wr == u.size();
}

// ---------------- WIC ----------------
bool WicDecode(const uint8_t* data, size_t len, int& W, int& H, std::vector<uint8_t>& bgra) {
    IWICImagingFactory* fac = nullptr;
    HRESULT hr = CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&fac));
    if (FAILED(hr) || !fac) return false;
    IWICStream* st = nullptr; IWICBitmapDecoder* dec = nullptr; IWICBitmapFrameDecode* fr = nullptr; IWICFormatConverter* cv = nullptr;
    bool ok = false;
    do {
        if (FAILED(fac->CreateStream(&st))) break;
        if (FAILED(st->InitializeFromMemory((BYTE*)data, (DWORD)len))) break;
        if (FAILED(fac->CreateDecoderFromStream(st, nullptr, WICDecodeMetadataCacheOnLoad, &dec))) break;
        if (FAILED(dec->GetFrame(0, &fr))) break;
        UINT w = 0, h = 0;
        if (FAILED(fr->GetSize(&w, &h)) || w == 0 || h == 0) break;
        if (FAILED(fac->CreateFormatConverter(&cv))) break;
        if (FAILED(cv->Initialize(fr, GUID_WICPixelFormat32bppBGRA, WICBitmapDitherTypeNone, nullptr, 0.0, WICBitmapPaletteTypeCustom))) break;
        W = (int)w; H = (int)h;
        bgra.resize((size_t)W * H * 4);
        if (FAILED(cv->CopyPixels(nullptr, W * 4, (UINT)bgra.size(), bgra.data()))) break;
        ok = true;
    } while (false);
    if (cv) cv->Release();
    if (fr) fr->Release();
    if (dec) dec->Release();
    if (st) st->Release();
    fac->Release();
    return ok;
}
bool WicSavePng(const wchar_t* path, const uint8_t* bgra, int W, int H, int stride) {
    IWICImagingFactory* fac = nullptr;
    HRESULT hr = CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&fac));
    if (FAILED(hr) || !fac) return false;
    IWICStream* st = nullptr; IWICBitmapEncoder* enc = nullptr; IWICBitmapFrameEncode* frm = nullptr;
    IWICBitmap* bmp = nullptr; bool ok = false;
    do {
        if (FAILED(fac->CreateStream(&st))) break;
        if (FAILED(st->InitializeFromFilename(path, GENERIC_WRITE))) break;
        if (FAILED(fac->CreateEncoder(GUID_ContainerFormatPng, nullptr, &enc))) break;
        if (FAILED(enc->Initialize(st, WICBitmapEncoderNoCache))) break;
        if (FAILED(enc->CreateNewFrame(&frm, nullptr))) break;
        if (FAILED(frm->Initialize(nullptr))) break;
        if (FAILED(frm->SetSize(W, H))) break;
        WICPixelFormatGUID pf = GUID_WICPixelFormat32bppBGRA;
        if (FAILED(frm->SetPixelFormat(&pf))) break;
        if (FAILED(fac->CreateBitmapFromMemory(W, H, GUID_WICPixelFormat32bppBGRA, stride, (UINT)(stride * H), (BYTE*)bgra, &bmp))) break;
        if (FAILED(frm->WriteSource(bmp, nullptr))) break;
        if (FAILED(frm->Commit())) break;
        if (FAILED(enc->Commit())) break;
        ok = true;
    } while (false);
    if (bmp) bmp->Release();
    if (frm) frm->Release();
    if (enc) enc->Release();
    if (st) st->Release();
    fac->Release();
    return ok;
}

// ---------------- 极简 JSON ----------------
struct JVal {
    enum T { JNULL, JBOOL, JNUM, JSTR, JARR, JOBJ } t = JNULL;
    bool b = false; double n = 0; std::string s;
    std::vector<JVal> a; std::vector<std::pair<std::string, JVal>> o;
    const JVal* get(const char* k) const {
        if (t != JOBJ) return nullptr;
        for (auto& kv : o) if (kv.first == k) return &kv.second;
        return nullptr;
    }
    int i(int def = 0) const { return t == JNUM ? (int)n : def; }
    double d(double def = 0) const { return t == JNUM ? n : def; }
    std::string str(const char* def = "") const { return t == JSTR ? s : def; }
    size_t size() const { return t == JARR ? a.size() : (t == JOBJ ? o.size() : 0); }
};
struct JParser {
    const char* p; const char* e;
    void ws() { while (p < e && (*p == ' ' || *p == '\t' || *p == '\n' || *p == '\r')) ++p; }
    static void PutUtf8(std::string& out, unsigned cp) {
        if (cp < 0x80) out.push_back((char)cp);
        else if (cp < 0x800) { out.push_back((char)(0xC0 | (cp >> 6))); out.push_back((char)(0x80 | (cp & 0x3F))); }
        else if (cp < 0x10000) { out.push_back((char)(0xE0 | (cp >> 12))); out.push_back((char)(0x80 | ((cp >> 6) & 0x3F))); out.push_back((char)(0x80 | (cp & 0x3F))); }
        else { out.push_back((char)(0xF0 | (cp >> 18))); out.push_back((char)(0x80 | ((cp >> 12) & 0x3F))); out.push_back((char)(0x80 | ((cp >> 6) & 0x3F))); out.push_back((char)(0x80 | (cp & 0x3F))); }
    }
    bool parseStr(std::string& out) {
        if (p >= e || *p != '"') return false;
        ++p;
        while (p < e && *p != '"') {
            char ch = *p++;
            if (ch == '\\') {
                if (p >= e) return false;
                char x = *p++;
                switch (x) {
                case '"': out.push_back('"'); break;
                case '\\': out.push_back('\\'); break;
                case '/': out.push_back('/'); break;
                case 'b': out.push_back('\b'); break;
                case 'f': out.push_back('\f'); break;
                case 'n': out.push_back('\n'); break;
                case 'r': out.push_back('\r'); break;
                case 't': out.push_back('\t'); break;
                case 'u': {
                    if (p + 4 > e) return false;
                    unsigned cp = 0;
                    for (int k = 0; k < 4; ++k) { char h = *p++; cp <<= 4; if (h >= '0' && h <= '9') cp |= (h - '0'); else if (h >= 'a' && h <= 'f') cp |= (h - 'a' + 10); else if (h >= 'A' && h <= 'F') cp |= (h - 'A' + 10); else return false; }
                    if (cp >= 0xD800 && cp <= 0xDBFF && p + 6 <= e && p[0] == '\\' && p[1] == 'u') {
                        unsigned lo = 0; const char* q = p + 2; bool ok2 = true;
                        for (int k = 0; k < 4; ++k) { char h = q[k]; lo <<= 4; if (h >= '0' && h <= '9') lo |= (h - '0'); else if (h >= 'a' && h <= 'f') lo |= (h - 'a' + 10); else if (h >= 'A' && h <= 'F') lo |= (h - 'A' + 10); else { ok2 = false; break; } }
                        if (ok2 && lo >= 0xDC00 && lo <= 0xDFFF) { cp = 0x10000 + ((cp - 0xD800) << 10) + (lo - 0xDC00); p += 6; }
                    }
                    PutUtf8(out, cp);
                } break;
                default: out.push_back(x); break;
                }
            } else out.push_back(ch);
        }
        if (p >= e || *p != '"') return false;
        ++p;
        return true;
    }
    bool parse(JVal& v, int depth) {
        if (depth > 64) return false;
        ws();
        if (p >= e) return false;
        char ch = *p;
        if (ch == '{') {
            v.t = JVal::JOBJ; ++p; ws();
            if (p < e && *p == '}') { ++p; return true; }
            while (true) {
                ws(); std::string k;
                if (!parseStr(k)) return false;
                ws(); if (p >= e || *p != ':') return false; ++p;
                JVal val; if (!parse(val, depth + 1)) return false;
                v.o.emplace_back(std::move(k), std::move(val));
                ws(); if (p < e && *p == ',') { ++p; continue; }
                if (p < e && *p == '}') { ++p; return true; }
                return false;
            }
        }
        if (ch == '[') {
            v.t = JVal::JARR; ++p; ws();
            if (p < e && *p == ']') { ++p; return true; }
            while (true) {
                JVal val; if (!parse(val, depth + 1)) return false;
                v.a.push_back(std::move(val));
                ws(); if (p < e && *p == ',') { ++p; continue; }
                if (p < e && *p == ']') { ++p; return true; }
                return false;
            }
        }
        if (ch == '"') { v.t = JVal::JSTR; return parseStr(v.s); }
        if (e - p >= 4 && !strncmp(p, "true", 4)) { v.t = JVal::JBOOL; v.b = true; p += 4; return true; }
        if (e - p >= 5 && !strncmp(p, "false", 5)) { v.t = JVal::JBOOL; v.b = false; p += 5; return true; }
        if (e - p >= 4 && !strncmp(p, "null", 4)) { v.t = JVal::JNULL; p += 4; return true; }
        {
            char* endp = nullptr;
            double d = strtod(p, &endp);
            if (endp == p) return false;
            v.t = JVal::JNUM; v.n = d; p = endp; return true;
        }
    }
};

// ---------------- GLB 加载 ----------------
static int CompSize(int ct) {
    switch (ct) { case 5120: case 5121: return 1; case 5122: case 5123: return 2; case 5125: case 5126: return 4; }
    return 0;
}
static float ReadCompF(const uint8_t* p, int ct, bool norm, int k) {
    switch (ct) {
    case 5126: return ((const float*)p)[k];
    case 5123: { uint16_t u; memcpy(&u, p + k * 2, 2); return norm ? u / 65535.0f : (float)u; }
    case 5121: return norm ? p[k] / 255.0f : (float)p[k];
    case 5122: { int16_t s; memcpy(&s, p + k * 2, 2); return norm ? std::max(s / 32767.0f, -1.0f) : (float)s; }
    case 5120: return norm ? std::max((int8_t)p[k] / 127.0f, -1.0f) : (float)(int8_t)p[k];
    case 5125: { uint32_t u; memcpy(&u, p + k * 4, 4); return (float)u; }
    }
    return 0;
}

static std::vector<uint8_t> Base64Decode(const std::string& s, size_t startAt) {
    static int8_t tab[256]; static bool init = false;
    if (!init) { memset(tab, -1, sizeof(tab)); const char* a = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/"; for (int i = 0; i < 64; ++i) tab[(uint8_t)a[i]] = (int8_t)i; init = true; }
    std::vector<uint8_t> out; out.reserve((s.size() - startAt) * 3 / 4 + 4);
    int val = 0, bits = 0;
    for (size_t i = startAt; i < s.size(); ++i) {
        unsigned char c = (unsigned char)s[i];
        if (c == '=') break;
        int d = tab[c];
        if (d < 0) continue;
        val = (val << 6) | d; bits += 6;
        if (bits >= 8) { bits -= 8; out.push_back((uint8_t)((val >> bits) & 0xFF)); }
    }
    return out;
}
static std::string PercentDecode(const std::string& s) {
    std::string r;
    for (size_t i = 0; i < s.size(); ++i) {
        if (s[i] == '%' && i + 2 < s.size() && isxdigit((unsigned char)s[i + 1]) && isxdigit((unsigned char)s[i + 2])) {
            auto hv = [](char c) { return c >= '0' && c <= '9' ? c - '0' : (c >= 'a' && c <= 'f' ? c - 'a' + 10 : c - 'A' + 10); };
            r.push_back((char)((hv(s[i + 1]) << 4) | hv(s[i + 2]))); i += 2;
        } else r.push_back(s[i]);
    }
    return r;
}
static std::wstring DirOfPath(const wchar_t* path) {
    std::wstring p(path ? path : L"");
    size_t pos = p.find_last_of(L"\\/");
    return pos == std::wstring::npos ? std::wstring(L".") : p.substr(0, pos);
}
static std::wstring UriToWidePath(const std::wstring& dir, const std::string& uri) {
    std::string dec = PercentDecode(uri);
    std::wstring w = Utf8ToWide(dec);
    for (auto& ch : w) if (ch == L'/') ch = L'\\';
    return dir + L"\\" + w;
}

bool LoadGlbIntoModel(const wchar_t* path, WtModel& m, std::wstring& err) {
    std::vector<uint8_t> file;
    if (!ReadWholeFile(path, file) || file.size() < 20) { err = L"无法读取模型文件"; return false; }
    bool isGlb = memcmp(file.data(), "glTF", 4) == 0;
    uint32_t total = 0;
    const uint8_t* jsonPtr = nullptr; size_t jsonLen = 0;
    const uint8_t* binPtr = nullptr; size_t binLen = 0;
    std::vector<uint8_t> ownedBin;
    std::vector<size_t> bufBase;
    std::wstring modelDir = DirOfPath(path);
    if (isGlb)
    {
        uint32_t ver = 0; memcpy(&ver, file.data() + 4, 4);
        if (ver != 2) { err = L"仅支持 glTF 2.0"; return false; }
        memcpy(&total, file.data() + 8, 4);
        if (total > file.size()) total = (uint32_t)file.size();
        size_t off = 12;
        while (off + 8 <= total) {
            uint32_t clen = 0, ctype = 0;
            memcpy(&clen, file.data() + off, 4); memcpy(&ctype, file.data() + off + 4, 4);
            off += 8;
            if (off + clen > total) break;
            if (ctype == 0x4E4F534A) { jsonPtr = file.data() + off; jsonLen = clen; }
            else if (ctype == 0x004E4942) { binPtr = file.data() + off; binLen = clen; }
            off += clen;
        }
        if (!jsonPtr || !binPtr) { err = L"GLB 缺少 JSON 或 BIN 块"; return false; }
    }
    else
    {
        jsonPtr = file.data(); jsonLen = file.size();
    }
    JVal root;
    JParser jp{ (const char*)jsonPtr, (const char*)jsonPtr + jsonLen };
    if (!jp.parse(root, 0) || root.t != JVal::JOBJ) { err = isGlb ? L"GLB JSON 解析失败" : L"glTF JSON 解析失败"; return false; }
    if (!isGlb)
    {
        // 直读 .gltf：拼接 buffers（内嵌 data URI 或外部 .bin）
        const JVal* jBuffers = root.get("buffers");
        if (!jBuffers || jBuffers->a.empty()) { err = L"glTF 缺少 buffers（外部 .bin 或内嵌 data URI）"; return false; }
        for (size_t bi = 0; bi < jBuffers->a.size(); ++bi) {
            const JVal& b = jBuffers->a[bi];
            std::vector<uint8_t> data;
            std::string uri = b.get("uri") ? b.get("uri")->str() : "";
            if (uri.rfind("data:", 0) == 0) {
                size_t comma = uri.find(',');
                if (comma == std::string::npos) { err = L"glTF buffer data URI 无效"; return false; }
                std::string meta = uri.substr(0, comma);
                if (meta.find(";base64") != std::string::npos) data = Base64Decode(uri, comma + 1);
                else { std::string raw = PercentDecode(uri.substr(comma + 1)); data.assign(raw.begin(), raw.end()); }
            } else if (!uri.empty()) {
                std::wstring fp = UriToWidePath(modelDir, uri);
                if (!ReadWholeFile(fp.c_str(), data)) { err = L"无法读取外部 buffer：" + fp; return false; }
            } else { err = L"glTF buffer 缺少 uri"; return false; }
            bufBase.push_back(ownedBin.size());
            ownedBin.insert(ownedBin.end(), data.begin(), data.end());
        }
        binPtr = ownedBin.data(); binLen = ownedBin.size();
    }
    const JVal* jAccessors = root.get("accessors");
    const JVal* jViews = root.get("bufferViews");
    const JVal* jMeshes = root.get("meshes");
    const JVal* jNodes = root.get("nodes");
    const JVal* jScenes = root.get("scenes");
    const JVal* jMaterials = root.get("materials");
    const JVal* jTextures = root.get("textures");
    const JVal* jImages = root.get("images");
    if (!jAccessors || !jViews || !jMeshes) { err = L"GLB 缺少 meshes/accessors/bufferViews"; return false; }

    struct AccInfo { const uint8_t* ptr = nullptr; int compType = 0, ncomp = 0, count = 0; size_t stride = 0; bool norm = false; };
    auto getAcc = [&](int idx, AccInfo& ai) -> bool {
        if (!jAccessors || idx < 0 || (size_t)idx >= jAccessors->a.size()) return false;
        const JVal& a = jAccessors->a[idx];
        int bv = a.get("bufferView") ? a.get("bufferView")->i() : -1;
        if (bv < 0 || (size_t)bv >= jViews->a.size()) return false;
        const JVal& v = jViews->a[bv];
        int ct = a.get("componentType") ? a.get("componentType")->i() : 0;
        std::string ty = a.get("type") ? a.get("type")->str() : "";
        int nc = ty == "SCALAR" ? 1 : ty == "VEC2" ? 2 : ty == "VEC3" ? 3 : ty == "VEC4" ? 4 : ty == "MAT4" ? 16 : 0;
        int cs = CompSize(ct);
        if (!cs || !nc) return false;
        int bvi = v.get("buffer") ? v.get("buffer")->i() : 0;
        size_t vbase = (bvi >= 0 && (size_t)bvi < bufBase.size()) ? bufBase[bvi] : 0;
        size_t vo = v.get("byteOffset") ? (size_t)v.get("byteOffset")->d() : 0;
        size_t ao = a.get("byteOffset") ? (size_t)a.get("byteOffset")->d() : 0;
        size_t stride = v.get("byteStride") ? (size_t)v.get("byteStride")->d() : (size_t)(cs * nc);
        size_t cnt = a.get("count") ? (size_t)a.get("count")->d() : 0;
        size_t len = v.get("byteLength") ? (size_t)v.get("byteLength")->d() : 0;
        size_t start = vbase + vo + ao;
        if (cnt == 0 || start + (cnt - 1) * stride + (size_t)(cs * nc) > binLen || vbase + vo + len > binLen) return false;
        ai.ptr = binPtr + start; ai.compType = ct; ai.ncomp = nc; ai.count = (int)cnt; ai.stride = stride;
        ai.norm = a.get("normalized") && a.get("normalized")->b;
        return true;
    };
    auto readIndices = [&](int accIdx, std::vector<uint32_t>& out) -> bool {
        AccInfo ai;
        if (!getAcc(accIdx, ai) || ai.ncomp != 1) return false;
        out.resize(ai.count);
        for (int i = 0; i < ai.count; ++i) {
            const uint8_t* p = ai.ptr + (size_t)i * ai.stride;
            switch (ai.compType) {
            case 5123: { uint16_t u; memcpy(&u, p, 2); out[i] = u; } break;
            case 5125: { uint32_t u; memcpy(&u, p, 4); out[i] = u; } break;
            case 5121: out[i] = p[0]; break;
            default: return false;
            }
        }
        return true;
    };

    // 图片 -> 槽位
    struct SlotBuild { std::wstring name; int W = 0, H = 0; std::vector<uint8_t> base; bool ok = false; };
    std::vector<SlotBuild> slotBuilds;
    std::unordered_map<int, int> imageToSlot;
    std::unordered_map<std::string, int> usedNames;
    auto slotForImage = [&](int imgIdx) -> int {
        auto it = imageToSlot.find(imgIdx);
        if (it != imageToSlot.end()) return it->second;
        if (!jImages || imgIdx < 0 || (size_t)imgIdx >= jImages->a.size()) return -1;
        const JVal& im = jImages->a[imgIdx];
        SlotBuild sb;
        std::string imUri = im.get("uri") ? im.get("uri")->str() : "";
        if (!imUri.empty())
        {
            std::vector<uint8_t> tmp;
            const uint8_t* dataPtr = nullptr; size_t dataLen = 0;
            if (imUri.rfind("data:", 0) == 0) {
                size_t comma = imUri.find(',');
                if (comma == std::string::npos) return -1;
                tmp = Base64Decode(imUri, comma + 1);
                dataPtr = tmp.data(); dataLen = tmp.size();
            } else {
                std::wstring fp = UriToWidePath(modelDir, imUri);
                if (!ReadWholeFile(fp.c_str(), tmp)) { WtLog(L"read image failed: %ls", fp.c_str()); return -1; }
                dataPtr = tmp.data(); dataLen = tmp.size();
            }
            if (!dataPtr || !WicDecode(dataPtr, dataLen, sb.W, sb.H, sb.base)) { WtLog(L"decode image %d failed", imgIdx); return -1; }
        }
        else
        {
            int bv = im.get("bufferView") ? im.get("bufferView")->i() : -1;
            if (bv < 0 || (size_t)bv >= jViews->a.size()) return -1;
            const JVal& v = jViews->a[bv];
            int bvi = v.get("buffer") ? v.get("buffer")->i() : 0;
            size_t vbase = (bvi >= 0 && (size_t)bvi < bufBase.size()) ? bufBase[bvi] : 0;
            size_t vo = v.get("byteOffset") ? (size_t)v.get("byteOffset")->d() : 0;
            size_t vl = v.get("byteLength") ? (size_t)v.get("byteLength")->d() : 0;
            if (vbase + vo + vl > binLen) return -1;
            if (!WicDecode(binPtr + vbase + vo, vl, sb.W, sb.H, sb.base)) { WtLog(L"decode image %d failed", imgIdx); return -1; }
        }
        std::string nm = im.get("name") ? im.get("name")->str() : "";
        size_t cut = nm.find("__");
        if (cut != std::string::npos) nm = nm.substr(0, cut);
        size_t dot = nm.find_last_of('.');
        if (dot != std::string::npos) nm = nm.substr(0, dot);
        // 清理非法字符
        std::string clean;
        for (char ch : nm) if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '_' || ch == '-') clean.push_back(ch);
        if (clean.empty()) clean = "slot_" + std::to_string(imgIdx);
        if (usedNames.count(clean)) clean += "_" + std::to_string(imgIdx);
        usedNames[clean] = 1;
        sb.name = Utf8ToWide(clean);
        sb.ok = true;
        int sidx = (int)slotBuilds.size();
        slotBuilds.push_back(std::move(sb));
        imageToSlot[imgIdx] = sidx;
        return sidx;
    };
    auto slotForMaterial = [&](int matIdx) -> int {
        if (!jMaterials || matIdx < 0 || (size_t)matIdx >= jMaterials->a.size()) return -1;
        const JVal& mat = jMaterials->a[matIdx];
        const JVal* pbr = mat.get("pbrMetallicRoughness");
        if (!pbr) return -1;
        const JVal* bct = pbr->get("baseColorTexture");
        if (!bct) return -1;
        int ti = bct->get("index") ? bct->get("index")->i() : -1;
        if (!jTextures || ti < 0 || (size_t)ti >= jTextures->a.size()) return -1;
        int src = jTextures->a[ti].get("source") ? jTextures->a[ti].get("source")->i() : -1;
        if (src < 0) return -1;
        return slotForImage(src);
    };

    // 遍历节点
    XMMATRIX identity = XMMatrixIdentity();
    std::function<void(int, XMMATRIX, int)> visitNode = [&](int nodeIdx, XMMATRIX parentMat, int depth) {
        if (!jNodes || nodeIdx < 0 || (size_t)nodeIdx >= jNodes->a.size() || depth > 32) return;
        const JVal& nd = jNodes->a[nodeIdx];
        XMMATRIX local = identity;
        if (const JVal* mm = nd.get("matrix"); mm && mm->t == JVal::JARR && mm->a.size() == 16) {
            float f[16]; for (int i = 0; i < 16; ++i) f[i] = (float)mm->a[i].d();
            local = XMMatrixSet(f[0], f[4], f[8], f[12],
                                f[1], f[5], f[9], f[13],
                                f[2], f[6], f[10], f[14],
                                f[3], f[7], f[11], f[15]);
        } else {
            XMMATRIX S = identity, R = identity, T = identity;
            if (const JVal* sc = nd.get("scale"); sc && sc->a.size() == 3)
                S = XMMatrixScaling((float)sc->a[0].d(), (float)sc->a[1].d(), (float)sc->a[2].d());
            if (const JVal* q = nd.get("rotation"); q && q->a.size() == 4)
                R = XMMatrixRotationQuaternion(XMVectorSet((float)q->a[0].d(), (float)q->a[1].d(), (float)q->a[2].d(), (float)q->a[3].d()));
            if (const JVal* t = nd.get("translation"); t && t->a.size() == 3)
                T = XMMatrixTranslation((float)t->a[0].d(), (float)t->a[1].d(), (float)t->a[2].d());
            local = S * R * T;
        }
        XMMATRIX world = parentMat * local;
        XMFLOAT4X4 wm; XMStoreFloat4x4(&wm, world);
        if (const JVal* meshJ = nd.get("mesh")) {
            int meshIdx = meshJ->i();
            if (meshIdx >= 0 && (size_t)meshIdx < jMeshes->a.size()) {
                const JVal& mesh = jMeshes->a[meshIdx];
                const JVal* primsJ = mesh.get("primitives");
                if (primsJ) {
                    for (const JVal& pr : primsJ->a) {
                        const JVal* attrs = pr.get("attributes");
                        if (!attrs) continue;
                        int posAcc = attrs->get("POSITION") ? attrs->get("POSITION")->i() : -1;
                        int nrmAcc = attrs->get("NORMAL") ? attrs->get("NORMAL")->i() : -1;
                        int uvAcc = attrs->get("TEXCOORD_0") ? attrs->get("TEXCOORD_0")->i() : -1;
                        AccInfo pa, na, ua;
                        if (!getAcc(posAcc, pa) || pa.ncomp != 3) continue;
                        bool hasN = getAcc(nrmAcc, na) && na.ncomp == 3 && na.count == pa.count;
                        bool hasUv = getAcc(uvAcc, ua) && ua.ncomp == 2 && ua.count == pa.count;
                        int baseVert = (int)m.verts.size();
                        m.verts.resize(baseVert + pa.count);
                        for (int i = 0; i < pa.count; ++i) {
                            const uint8_t* pp = pa.ptr + (size_t)i * pa.stride;
                            float x = ReadCompF(pp, pa.compType, pa.norm, 0), y = ReadCompF(pp, pa.compType, pa.norm, 1), z = ReadCompF(pp, pa.compType, pa.norm, 2);
                            float nx = 0, ny = 1, nz = 0;
                            if (hasN) {
                                const uint8_t* np = na.ptr + (size_t)i * na.stride;
                                nx = ReadCompF(np, na.compType, na.norm, 0); ny = ReadCompF(np, na.compType, na.norm, 1); nz = ReadCompF(np, na.compType, na.norm, 2);
                            }
                            float u = 0, v = 0;
                            if (hasUv) {
                                const uint8_t* up = ua.ptr + (size_t)i * ua.stride;
                                u = ReadCompF(up, ua.compType, ua.norm, 0); v = ReadCompF(up, ua.compType, ua.norm, 1);
                            }
                            XMVECTOR P = XMVector3TransformCoord(XMVectorSet(x, y, z, 1), world);
                            XMVECTOR N = XMVector3Normalize(XMVector3TransformNormal(XMVectorSet(nx, ny, nz, 0), world));
                            XMFLOAT3 pf, nf; XMStoreFloat3(&pf, P); XMStoreFloat3(&nf, N);
                            WtVertex& vtx = m.verts[baseVert + i];
                            vtx.px = pf.x; vtx.py = pf.y; vtx.pz = pf.z;
                            vtx.nx = nf.x; vtx.ny = nf.y; vtx.nz = nf.z;
                            vtx.u = u; vtx.v = v;
                        }
                        WtPrim prim; prim.idxStart = (int)m.indices.size();
                        int matIdx = pr.get("material") ? pr.get("material")->i() : -1;
                        int slot = slotForMaterial(matIdx);
                        prim.slot = slot >= 0 ? slot : 0;
                        if (const JVal* indJ = pr.get("indices")) {
                            std::vector<uint32_t> idx;
                            if (readIndices(indJ->i(), idx)) {
                                for (uint32_t id : idx) if ((int)id < pa.count) m.indices.push_back((uint32_t)baseVert + id);
                            }
                        } else {
                            for (int i = 0; i < pa.count; ++i) m.indices.push_back((uint32_t)(baseVert + i));
                        }
                        prim.idxCount = (int)m.indices.size() - prim.idxStart;
                        if (prim.idxCount > 0) m.prims.push_back(prim);
                    }
                }
            }
        }
        if (const JVal* children = nd.get("children"); children && children->t == JVal::JARR) {
            for (const JVal& ch : children->a) visitNode(ch.i(), world, depth + 1);
        }
    };
    if (jScenes && jScenes->a.size() > 0) {
        const JVal* nodes = jScenes->a[0].get("nodes");
        if (nodes) for (const JVal& n : nodes->a) visitNode(n.i(), identity, 0);
    } else if (jNodes) {
        for (size_t i = 0; i < jNodes->a.size(); ++i) visitNode((int)i, identity, 0);
    }

    if (m.verts.empty() || m.indices.empty()) { err = L"GLB 中没有可渲染的网格"; return false; }
    m.tris = (int)(m.indices.size() / 3);
    // 包围盒
    for (int k = 0; k < 3; ++k) { m.minb[k] = 1e30f; m.maxb[k] = -1e30f; }
    for (auto& v : m.verts) {
        m.minb[0] = std::min(m.minb[0], v.px); m.maxb[0] = std::max(m.maxb[0], v.px);
        m.minb[1] = std::min(m.minb[1], v.py); m.maxb[1] = std::max(m.maxb[1], v.py);
        m.minb[2] = std::min(m.minb[2], v.pz); m.maxb[2] = std::max(m.maxb[2], v.pz);
    }
    m.cx = (m.minb[0] + m.maxb[0]) * 0.5f; m.cy = (m.minb[1] + m.maxb[1]) * 0.5f; m.cz = (m.minb[2] + m.maxb[2]) * 0.5f;
    float dx = m.maxb[0] - m.minb[0], dy = m.maxb[1] - m.minb[1], dz = m.maxb[2] - m.minb[2];
    m.radius = std::max(0.1f, 0.5f * std::sqrt(dx * dx + dy * dy + dz * dz));
    m.name = FileStem(path);
    m.path = path;
    // 槽位
    m.slots.clear();
    for (auto& sb : slotBuilds) {
        if (!sb.ok || sb.base.empty()) continue;
        WtSlot s;
        s.name = sb.name; s.W = sb.W; s.H = sb.H;
        s.base = std::move(sb.base);
        s.layers.resize(1);
        s.layers[0].visible = true; s.layers[0].opacity = 1.0f; s.layers[0].painted = true;
        { WtLayer L; L.visible = true; L.opacity = 1.0f; L.painted = false; s.layers.push_back(std::move(L)); }
        s.active = 1;
        s.comp = s.base;
        m.slots.push_back(std::move(s));
    }
    if (m.slots.empty()) { err = L"模型没有可用的基础贴图（baseColorTexture）"; return false; }
    // 修正指向被丢弃图片的图元
    for (auto& p : m.prims) if (p.slot < 0 || p.slot >= (int)m.slots.size()) p.slot = 0;
    return true;
}

// ---------------- DDS 编码 (BC1/BC3 + mip) ----------------
static inline uint16_t To565(int r, int g, int b) {
    return (uint16_t)(((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3));
}
static inline void From565(uint16_t c, int& r, int& g, int& b) {
    int r5 = (c >> 11) & 31, g6 = (c >> 5) & 63, b5 = c & 31;
    r = (r5 << 3) | (r5 >> 2); g = (g6 << 2) | (g6 >> 4); b = (b5 << 3) | (b5 >> 2);
}
static void EncodeColorBlock(const uint8_t* R, const uint8_t* G, const uint8_t* B, uint8_t* out) {
    int imax = 0, imin = 0; float lmax = -1, lmin = 1e9f;
    for (int i = 0; i < 16; ++i) {
        float l = 0.299f * R[i] + 0.587f * G[i] + 0.114f * B[i];
        if (l > lmax) { lmax = l; imax = i; }
        if (l < lmin) { lmin = l; imin = i; }
    }
    uint16_t c0 = To565(R[imax], G[imax], B[imax]);
    uint16_t c1 = To565(R[imin], G[imin], B[imin]);
    if (c0 < c1) std::swap(c0, c1);
    if (c0 == c1) {
        out[0] = (uint8_t)(c0 & 0xFF); out[1] = (uint8_t)(c0 >> 8);
        out[2] = out[0]; out[3] = out[1];
        out[4] = out[5] = out[6] = out[7] = 0;
        return;
    }
    int pr[4], pg[4], pb[4];
    From565(c0, pr[0], pg[0], pb[0]);
    From565(c1, pr[1], pg[1], pb[1]);
    // 4-color palette: p2=(2c0+c1)/3, p3=(c0+2c1)/3
    pr[2] = (2 * pr[0] + pr[1] + 1) / 3; pg[2] = (2 * pg[0] + pg[1] + 1) / 3; pb[2] = (2 * pb[0] + pb[1] + 1) / 3;
    pr[3] = (pr[0] + 2 * pr[1] + 1) / 3; pg[3] = (pg[0] + 2 * pg[1] + 1) / 3; pb[3] = (pb[0] + 2 * pb[1] + 1) / 3;
    uint32_t bits = 0;
    for (int i = 0; i < 16; ++i) {
        int best = 0; int bd = INT32_MAX;
        for (int k = 0; k < 4; ++k) {
            int dr = R[i] - pr[k], dg = G[i] - pg[k], db = B[i] - pb[k];
            int d = dr * dr + dg * dg + db * db;
            if (d < bd) { bd = d; best = k; }
        }
        bits |= ((uint32_t)best) << (2 * i);
    }
    out[0] = (uint8_t)(c0 & 0xFF); out[1] = (uint8_t)(c0 >> 8);
    out[2] = (uint8_t)(c1 & 0xFF); out[3] = (uint8_t)(c1 >> 8);
    out[4] = (uint8_t)(bits & 0xFF); out[5] = (uint8_t)((bits >> 8) & 0xFF);
    out[6] = (uint8_t)((bits >> 16) & 0xFF); out[7] = (uint8_t)((bits >> 24) & 0xFF);
}
static void EncodeAlphaBlock(const uint8_t* A, uint8_t* out) {
    int amax = A[0], amin = A[0];
    for (int i = 1; i < 16; ++i) { amax = std::max(amax, (int)A[i]); amin = std::min(amin, (int)A[i]); }
    if (amax == amin) { out[0] = out[1] = (uint8_t)amax; out[2] = out[3] = out[4] = out[5] = out[6] = out[7] = 0; return; }
    out[0] = (uint8_t)amax; out[1] = (uint8_t)amin;
    int pal[8]; pal[0] = amax; pal[1] = amin;
    for (int k = 2; k < 8; ++k) pal[k] = ((8 - k) * amax + (k - 1) * amin) / 7;
    uint64_t bits = 0;
    for (int i = 0; i < 16; ++i) {
        int best = 0, bd = INT32_MAX;
        for (int k = 0; k < 8; ++k) { int d = std::abs((int)A[i] - pal[k]); if (d < bd) { bd = d; best = k; } }
        bits |= ((uint64_t)best) << (3 * i);
    }
    for (int b = 0; b < 6; ++b) out[2 + b] = (uint8_t)((bits >> (8 * b)) & 0xFF);
}
static void EncodeSurface(const std::vector<uint8_t>& px, int w, int h, int fmt, std::vector<uint8_t>& out) {
    int bw = (w + 3) / 4, bh = (h + 3) / 4;
    size_t bsz = fmt == 2 ? 16 : 8;
    out.resize((size_t)bw * bh * bsz);
    uint8_t* o = out.data();
    for (int by = 0; by < bh; ++by) {
        for (int bx = 0; bx < bw; ++bx) {
            uint8_t R[16], G[16], B[16], A[16];
            for (int i = 0; i < 16; ++i) {
                int x = std::min(w - 1, bx * 4 + (i & 3)), y = std::min(h - 1, by * 4 + (i >> 2));
                const uint8_t* p = &px[((size_t)y * w + x) * 4];
                B[i] = p[0]; G[i] = p[1]; R[i] = p[2]; A[i] = p[3];
            }
            if (fmt == 2) { EncodeAlphaBlock(A, o); o += 8; }
            EncodeColorBlock(R, G, B, o);
            o += 8;
        }
    }
}
#pragma pack(push, 1)
struct DDS_PIXELFORMAT { uint32_t size, flags, fourCC, rgbBitCount, rMask, gMask, bMask, aMask; };
struct DDS_HEADER {
    uint32_t size, flags, height, width, pitchOrLinearSize, depth, mipCount, reserved1[11];
    DDS_PIXELFORMAT ddspf;
    uint32_t caps, caps2, caps3, caps4, reserved2;
};
#pragma pack(pop)

bool WriteDdsFileEx(const wchar_t* path, const std::vector<uint8_t>& bgra, int W, int H, int format, int mipMode, std::wstring& err) {
    if (W <= 0 || H <= 0 || bgra.size() < (size_t)W * H * 4) { err = L"贴图为空"; return false; }
    if (format == 0) {
        bool hasAlpha = false;
        for (size_t i = 3; i < (size_t)W * H * 4; i += 4) if (bgra[i] < 250) { hasAlpha = true; break; }
        format = hasAlpha ? 2 : 1;
    }
    int mips = 1;
    if (mipMode != 1) { int mx = std::max(W, H); while (mx > 1) { mx >>= 1; ++mips; } }
    std::vector<std::vector<uint8_t>> levels;
    std::vector<std::pair<int, int>> dims;
    std::vector<uint8_t> cur = bgra;
    for (int lv = 0; lv < mips; ++lv) {
        int w = std::max(1, W >> lv), h = std::max(1, H >> lv);
        std::vector<uint8_t> enc;
        if (format == 3) enc = cur; else EncodeSurface(cur, w, h, format, enc);
        dims.emplace_back(w, h);
        levels.push_back(std::move(enc));
        if (lv + 1 < mips) {
            int nw = std::max(1, w / 2), nh = std::max(1, h / 2);
            std::vector<uint8_t> nxt((size_t)nw * nh * 4);
            for (int y = 0; y < nh; ++y) for (int x = 0; x < nw; ++x) {
                int sx0 = std::min(w - 1, x * 2), sy0 = std::min(h - 1, y * 2);
                int sx1 = std::min(w - 1, sx0 + 1), sy1 = std::min(h - 1, sy0 + 1);
                for (int ch = 0; ch < 4; ++ch) {
                    int s = cur[((size_t)sy0 * w + sx0) * 4 + ch] + cur[((size_t)sy0 * w + sx1) * 4 + ch]
                          + cur[((size_t)sy1 * w + sx0) * 4 + ch] + cur[((size_t)sy1 * w + sx1) * 4 + ch];
                    nxt[((size_t)y * nw + x) * 4 + ch] = (uint8_t)((s + 2) / 4);
                }
            }
            cur.swap(nxt);
        }
    }
    DDS_HEADER hd; memset(&hd, 0, sizeof(hd));
    hd.size = 124;
    bool mipFlag = mips > 1;
    hd.flags = 0x1 | 0x2 | 0x4 | 0x1000 | (format == 3 ? 0x8 : 0x80000) | (mipFlag ? 0x20000 : 0);
    hd.height = H; hd.width = W;
    hd.pitchOrLinearSize = (uint32_t)levels[0].size();
    hd.mipCount = mips;
    hd.ddspf.size = 32;
    if (format == 3) {
        hd.ddspf.flags = 0x41; // DDPF_RGB | DDPF_ALPHAPIXELS
        hd.ddspf.fourCC = 0;
        hd.ddspf.rgbBitCount = 32;
        hd.ddspf.rMask = 0x00ff0000u; hd.ddspf.gMask = 0x0000ff00u; hd.ddspf.bMask = 0x000000ffu; hd.ddspf.aMask = 0xff000000u;
    } else {
        hd.ddspf.flags = 0x4;
        hd.ddspf.fourCC = format == 2 ? 0x35545844u : 0x31545844u; // 'DXT5' / 'DXT1'
    }
    hd.caps = 0x1000 | (mipFlag ? (0x8 | 0x400000) : 0);
    if (mipFlag) hd.caps2 = 0;
    FILE* f = _wfopen(path, L"wb");
    if (!f) { err = L"无法写入 DDS 文件"; return false; }
    uint32_t magic = 0x20534444u; // 'DDS '
    fwrite(&magic, 4, 1, f);
    fwrite(&hd, sizeof(hd), 1, f);
    for (auto& lv : levels) fwrite(lv.data(), 1, lv.size(), f);
    fclose(f);
    return true;
}
bool WriteDdsFile(const wchar_t* path, const std::vector<uint8_t>& bgra, int W, int H, int format, std::wstring& err) {
    return WriteDdsFileEx(path, bgra, W, H, format, 0, err);
}

// ---------------- BLK 生成 ----------------
static std::wstring TrimW(const std::wstring& s) {
    size_t a = 0, b = s.size();
    while (a < b && (s[a] == L' ' || s[a] == L'\t' || s[a] == L'\r' || s[a] == L'\n')) ++a;
    while (b > a && (s[b - 1] == L' ' || s[b - 1] == L'\t' || s[b - 1] == L'\r' || s[b - 1] == L'\n')) --b;
    return s.substr(a, b - a);
}
static bool ExtractToValue(const std::wstring& block, std::wstring& val, size_t& valStart, size_t& valEnd) {
    size_t p = block.find(L"to:t=");
    if (p == std::wstring::npos) p = block.find(L"to:");
    if (p == std::wstring::npos) return false;
    size_t q1 = block.find(L'"', p);
    if (q1 == std::wstring::npos) return false;
    size_t q2 = block.find(L'"', q1 + 1);
    if (q2 == std::wstring::npos) return false;
    valStart = q1 + 1; valEnd = q2;
    val = block.substr(q1 + 1, q2 - q1 - 1);
    return true;
}
std::wstring BuildBlkText(const std::wstring& tmpl, const std::vector<std::wstring>& paintedSlots) {
    auto isPainted = [&](const std::wstring& stem) {
        for (auto& s : paintedSlots) if (_wcsicmp(s.c_str(), stem.c_str()) == 0) return true;
        return false;
    };
    std::vector<std::wstring> headers, blocks, outBlocks;
    std::vector<bool> blockPainted;
    std::vector<bool> blockSeen;
    if (!tmpl.empty()) {
        // 按行解析顶层块
        std::vector<std::wstring> lines; std::wstring curLine; 
        for (wchar_t ch : tmpl) {
            if (ch == L'\r') continue;
            if (ch == L'\n') { lines.push_back(curLine); curLine.clear(); } else curLine.push_back(ch);
        }
        if (!curLine.empty()) lines.push_back(curLine);
        std::wstring inBlock; int depth = 0;
        for (auto& ln : lines) {
            if (depth == 0) {
                std::wstring t = TrimW(ln);
                if (t.empty()) continue;
                // 是否块起始
                size_t br = t.find(L'{');
                bool isBlock = false; std::wstring name;
                if (br != std::wstring::npos) {
                    name = TrimW(t.substr(0, br));
                    std::wstring low; for (auto& ch : name) low.push_back(towlower(ch));
                    if (low == L"set_tex" || low == L"replace_tex" || low.rfind(L"replace_tex", 0) == 0 || low.rfind(L"set_tex", 0) == 0) isBlock = true;
                }
                if (isBlock) {
                    inBlock = ln; depth = 0;
                    for (wchar_t ch : ln) { if (ch == L'{') ++depth; else if (ch == L'}') --depth; }
                    if (depth <= 0) { blocks.push_back(inBlock); inBlock.clear(); depth = 0; }
                } else {
                    // 块外的 header（name:t="user" 等）
                    if (t.find(L'{') == std::wstring::npos) headers.push_back(ln);
                }
            } else {
                inBlock += L"\r\n" + ln;
                for (wchar_t ch : ln) { if (ch == L'{') ++depth; else if (ch == L'}') --depth; }
                if (depth <= 0) { blocks.push_back(inBlock); inBlock.clear(); depth = 0; }
            }
        }
        std::wstring headerText;
        for (auto& h : headers) headerText += TrimW(h) + L"\r\n";
        if (headerText.empty()) headerText = L"name:t=\"user\"\r\n";
        else {
            // 保证 name 行存在
            std::wstring low = headerText; for (auto& ch : low) ch = towlower(ch);
            if (low.find(L"name:") == std::wstring::npos) headerText = L"name:t=\"user\"\r\n" + headerText;
        }
        std::wstring out = headerText;
        std::vector<bool> covered(paintedSlots.size(), false);
        for (auto& blk : blocks) {
            std::wstring low = blk; for (auto& ch : low) ch = towlower(ch);
            size_t nsp = low.find_first_not_of(L" \t");
            bool isSetTex = low.compare(nsp, 7, L"set_tex") == 0;
            if (!isSetTex) continue; // replace_tex 等不导出
            std::wstring val; size_t vs = 0, ve = 0;
            if (!ExtractToValue(blk, val, vs, ve)) continue;
            std::wstring stem = FileStem(val);
            if (!isPainted(stem)) continue;
            std::wstring nb = blk.substr(0, vs) + stem + L".dds" + blk.substr(ve);
            // 统一换行
            out += L"\r\n" + nb + L"\r\n";
            for (size_t i = 0; i < paintedSlots.size(); ++i) if (_wcsicmp(paintedSlots[i].c_str(), stem.c_str()) == 0) covered[i] = true;
        }
        for (size_t i = 0; i < paintedSlots.size(); ++i) {
            if (covered[i]) continue;
            std::wstring stem = paintedSlots[i];
            std::wstring low = stem; for (auto& ch : low) ch = towlower(ch);
            std::wstring b = L"set_tex{\r\n  from:t=\"" + stem + L"*\"\r\n  to:t=\"" + stem + L".dds\"\r\n";
            if (low.find(L"body") != std::wstring::npos) b += L"  param:t=\"camo_skin_tex\"\r\n";
            b += L"}";
            out += L"\r\n" + b + L"\r\n";
        }
        return out;
    }
    std::wstring out = L"name:t=\"user\"\r\n";
    for (auto& stem : paintedSlots) {
        std::wstring low = stem; for (auto& ch : low) ch = towlower(ch);
        std::wstring b = L"set_tex{\r\n  from:t=\"" + stem + L"*\"\r\n  to:t=\"" + stem + L".dds\"\r\n";
        if (low.find(L"body") != std::wstring::npos) b += L"  param:t=\"camo_skin_tex\"\r\n";
        b += L"}";
        out += L"\r\n" + b + L"\r\n";
    }
    return out;
}
WTAPI int wt_shared_overlay(void* ctxp, int slot, int size, uint8_t* outBgra) {
    WtCtx* c = (WtCtx*)ctxp;
    if (!c || !c->hasModel || !outBgra || size < 32 || size > 1024) return 0;
    WtModel& m = c->model;
    if (slot < 0 || slot >= (int)m.slots.size()) return 0;
    WtBuildSharedInfo(m);
    WtSlot& s = m.slots[slot];
    int W = s.W, H = s.H;
    if (W < 1 || H < 1 || s.covMask.size() != (size_t)W * H) return 0;
    int n = size;
    // 叠加层（与 3D 共用区同一份判定）：红=共用面覆盖区（禁画），黄=接缝安全区（独占 texel 中距红区 2 格内）
    std::vector<uint8_t> red((size_t)n * n, 0), yel((size_t)n * n, 0);
    for (int oy = 0; oy < n; ++oy) {
        int sy = (int)(((double)oy + 0.5) * H / n); if (sy < 0) sy = 0; if (sy >= H) sy = H - 1;
        for (int ox = 0; ox < n; ++ox) {
            int sx = (int)(((double)ox + 0.5) * W / n); if (sx < 0) sx = 0; if (sx >= W) sx = W - 1;
            size_t si = (size_t)sy * W + sx;
            if (s.covMask[si] && !s.exclMask[si]) red[(size_t)oy * n + ox] = 1;
            else if (s.exclMask[si]) yel[(size_t)oy * n + ox] = 1;
        }
    }
    int band = 2;
    memset(outBgra, 0, (size_t)n * n * 4);
    for (int y = 0; y < n; ++y) for (int x = 0; x < n; ++x) {
        size_t idx = ((size_t)y * n + x) * 4;
        if (red[(size_t)y * n + x]) {
            outBgra[idx + 0] = 30; outBgra[idx + 1] = 40; outBgra[idx + 2] = 240; outBgra[idx + 3] = 165;
        } else if (yel[(size_t)y * n + x]) {
            bool isNear = false;
            for (int dy = -band; dy <= band && !isNear; ++dy) for (int dx = -band; dx <= band; ++dx) {
                int nx2 = x + dx, ny2 = y + dy;
                if (nx2 < 0 || ny2 < 0 || nx2 >= n || ny2 >= n) continue;
                if (red[(size_t)ny2 * n + nx2]) { isNear = true; break; }
            }
            if (isNear) { outBgra[idx + 0] = 0; outBgra[idx + 1] = 190; outBgra[idx + 2] = 255; outBgra[idx + 3] = 130; }
        }
    }
    return 1;
}