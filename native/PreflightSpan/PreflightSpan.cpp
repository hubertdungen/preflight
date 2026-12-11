// PreflightSpan: lets a game that sizes itself to one monitor draw over a row of monitors.
//
// Preflight copies this file next to the game's exe as version.dll only for a Triple screen session and
// removes it afterwards. Without preflight-span.ini beside it, it only forwards version.dll and changes nothing.
//
// What it does when active: the primary monitor is reported as the whole row (e.g. 7680x1440 at -2560,0) to the
// game's own calls (GetMonitorInfo, MonitorFromRect, EnumDisplaySettings, GetSystemMetrics and DXGI's output
// description and mode list), so the game sizes its window and picture to the row. It never writes to the game's
// files and does not touch anything outside the game process. Everything it sees is logged to
// %LOCALAPPDATA%\Preflight\logs\span-<exe>.log.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <dxgi1_6.h>
#include <d3d11.h>
#include <stdio.h>
#include <share.h>
#include <stdarg.h>
#include <wchar.h>

// Preflight recognises its own file by this text (it never replaces a version.dll that lacks it).
extern "C" const char PreflightSpanMarker[] = "PreflightSpan-DLForge-1";

// ============================================================ version.dll forwarding

static HMODULE RealVersion()
{
    static HMODULE h = nullptr;
    if (!h)
    {
        wchar_t path[MAX_PATH];
        UINT n = GetSystemDirectoryW(path, MAX_PATH);
        if (n == 0 || n > MAX_PATH - 20) return nullptr;
        wcscat_s(path, L"\\version.dll");
        h = LoadLibraryW(path);
    }
    return h;
}

// Every version.dll export takes at most 8 integer or pointer arguments, so on x64 one generic forwarder fits all.
typedef INT_PTR(WINAPI* Fwd8)(INT_PTR, INT_PTR, INT_PTR, INT_PTR, INT_PTR, INT_PTR, INT_PTR, INT_PTR);
#define FORWARD(name)                                                                                                   \
    extern "C" INT_PTR WINAPI Proxy_##name(INT_PTR a, INT_PTR b, INT_PTR c, INT_PTR d, INT_PTR e, INT_PTR f, INT_PTR g, \
                                           INT_PTR h)                                                                   \
    {                                                                                                                   \
        static Fwd8 p = nullptr;                                                                                        \
        if (!p) { HMODULE m = RealVersion(); p = m ? (Fwd8)GetProcAddress(m, #name) : nullptr; }                         \
        if (!p) { SetLastError(ERROR_PROC_NOT_FOUND); return 0; }                                                       \
        return p(a, b, c, d, e, f, g, h);                                                                               \
    }
FORWARD(GetFileVersionInfoA)
FORWARD(GetFileVersionInfoByHandle)
FORWARD(GetFileVersionInfoExA)
FORWARD(GetFileVersionInfoExW)
FORWARD(GetFileVersionInfoSizeA)
FORWARD(GetFileVersionInfoSizeExA)
FORWARD(GetFileVersionInfoSizeExW)
FORWARD(GetFileVersionInfoSizeW)
FORWARD(GetFileVersionInfoW)
FORWARD(VerFindFileA)
FORWARD(VerFindFileW)
FORWARD(VerInstallFileA)
FORWARD(VerInstallFileW)
FORWARD(VerLanguageNameA)
FORWARD(VerLanguageNameW)
FORWARD(VerQueryValueA)
FORWARD(VerQueryValueW)

// ============================================================ settings and log

static struct
{
    bool on;
    RECT span;
    bool forceSwapChain;   // also force the swap chain's buffers to the span size (off unless the ini says so)
} g;

static int W() { return g.span.right - g.span.left; }
static int H() { return g.span.bottom - g.span.top; }

static CRITICAL_SECTION g_logLock;
static FILE* g_log;
static volatile LONG g_onceMask;

static void Log(const char* fmt, ...)
{
    if (!g_log) return;
    EnterCriticalSection(&g_logLock);
    SYSTEMTIME t;
    GetLocalTime(&t);
    fprintf(g_log, "[%02d:%02d:%02d.%03d] ", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds);
    va_list a;
    va_start(a, fmt);
    vfprintf(g_log, fmt, a);
    va_end(a);
    fputc('\n', g_log);
    fflush(g_log);
    LeaveCriticalSection(&g_logLock);
}

// Logs a line the first time something happens (bit = 0..31).
#define ONCE(bit, ...) do { if (!(InterlockedOr(&g_onceMask, 1L << (bit)) & (1L << (bit)))) Log(__VA_ARGS__); } while (0)

static bool ReadIni(const wchar_t* ini, const wchar_t* key, int& out)
{
    wchar_t buf[32];
    if (!GetPrivateProfileStringW(L"span", key, L"", buf, 32, ini) || !buf[0]) return false;
    out = _wtoi(buf);   // GetPrivateProfileInt turns negative numbers into 0
    return true;
}

static bool ReadConfig(HMODULE self)
{
    wchar_t ini[MAX_PATH];
    DWORD n = GetModuleFileNameW(self, ini, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return false;
    wchar_t* slash = wcsrchr(ini, L'\\');
    if (!slash || (slash - ini) > MAX_PATH - 24) return false;
    wcscpy_s(slash + 1, MAX_PATH - (slash + 1 - ini), L"preflight-span.ini");
    if (GetFileAttributesW(ini) == INVALID_FILE_ATTRIBUTES) return false;

    // Only inside the game named in the ini (the game folder also holds a crash reporter, which loads us too).
    wchar_t want[MAX_PATH] = L"", exe[MAX_PATH];
    GetPrivateProfileStringW(L"span", L"exe", L"", want, MAX_PATH, ini);
    if (!GetModuleFileNameW(nullptr, exe, MAX_PATH)) return false;
    const wchar_t* exeName = wcsrchr(exe, L'\\');
    exeName = exeName ? exeName + 1 : exe;
    if (!want[0] || _wcsicmp(want, exeName) != 0) return false;

    int x, y, w, h, force = 0;
    if (!ReadIni(ini, L"x", x) || !ReadIni(ini, L"y", y) || !ReadIni(ini, L"w", w) || !ReadIni(ini, L"h", h)) return false;
    if (w < 640 || h < 360) return false;
    ReadIni(ini, L"force_swapchain", force);
    g.span = { x, y, x + w, y + h };
    g.forceSwapChain = force != 0;
    return true;
}

static void OpenLog()
{
    wchar_t dir[MAX_PATH], exe[MAX_PATH], path[MAX_PATH];
    if (!GetEnvironmentVariableW(L"LOCALAPPDATA", dir, MAX_PATH)) return;
    if (!GetModuleFileNameW(nullptr, exe, MAX_PATH)) return;
    const wchar_t* name = wcsrchr(exe, L'\\');
    name = name ? name + 1 : exe;
    swprintf_s(path, L"%s\\Preflight\\logs", dir);
    CreateDirectoryW(path, nullptr);
    swprintf_s(path, L"%s\\Preflight\\logs\\span-%s.log", dir, name);
    wchar_t* dot = wcsrchr(path, L'.');
    if (dot) { *dot = 0; wcscat_s(path, L".log"); }
    // e.g. span-SnowRunner.log (the .exe part dropped)
    wchar_t* exeDot = wcsstr(path, L".exe");
    if (exeDot) memmove(exeDot, exeDot + 4, (wcslen(exeDot + 4) + 1) * sizeof(wchar_t));
    g_log = _wfsopen(path, L"w", _SH_DENYNO);   // shared, so it can be read while the game runs
}

// ============================================================ helpers

static HMONITOR Primary()
{
    const POINT p = { 0, 0 };
    return MonitorFromPoint(p, MONITOR_DEFAULTTOPRIMARY);
}

static bool PrimaryDeviceA(LPCSTR dev)
{
    if (!dev || !dev[0]) return true;
    MONITORINFOEXA mi = {};
    mi.cbSize = sizeof(mi);
    return GetMonitorInfoA(Primary(), &mi) && _stricmp(dev, mi.szDevice) == 0;
}

static bool Overlaps(const RECT& a, const RECT& b)
{
    return a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
}

static bool PatchPointer(void** where, void* value)
{
    DWORD old;
    if (!VirtualProtect(where, sizeof(void*), PAGE_READWRITE, &old)) return false;
    *where = value;
    VirtualProtect(where, sizeof(void*), old, &old);
    return true;
}

// ============================================================ user32 hooks
// The hooks call user32 through this DLL's own imports, which are never patched.

static BOOL WINAPI Hk_GetMonitorInfoW(HMONITOR m, LPMONITORINFO mi)
{
    BOOL ok = GetMonitorInfoW(m, mi);
    if (ok && mi && (mi->dwFlags & MONITORINFOF_PRIMARY))
    {
        mi->rcMonitor = g.span;
        mi->rcWork = g.span;
        ONCE(0, "GetMonitorInfoW: primary monitor reported as %dx%d at %d,%d", W(), H(), g.span.left, g.span.top);
    }
    return ok;
}

static BOOL WINAPI Hk_GetMonitorInfoA(HMONITOR m, LPMONITORINFO mi)
{
    BOOL ok = GetMonitorInfoA(m, mi);
    if (ok && mi && (mi->dwFlags & MONITORINFOF_PRIMARY))
    {
        mi->rcMonitor = g.span;
        mi->rcWork = g.span;
        ONCE(1, "GetMonitorInfoA: primary monitor reported as %dx%d at %d,%d", W(), H(), g.span.left, g.span.top);
    }
    return ok;
}

static HMONITOR WINAPI Hk_MonitorFromRect(LPCRECT r, DWORD flags)
{
    if (r && Overlaps(*r, g.span)) { ONCE(2, "MonitorFromRect: answered with the primary monitor"); return Primary(); }
    return MonitorFromRect(r, flags);
}

static void SpanModeA(DEVMODEA* dm)
{
    dm->dmPelsWidth = W();
    dm->dmPelsHeight = H();
    dm->dmPosition.x = g.span.left;
    dm->dmPosition.y = g.span.top;
    dm->dmFields |= DM_PELSWIDTH | DM_PELSHEIGHT | DM_POSITION;
}

static BOOL WINAPI Hk_EnumDisplaySettingsA(LPCSTR dev, DWORD mode, DEVMODEA* dm)
{
    BOOL ok = EnumDisplaySettingsA(dev, mode, dm);
    if (!dm || !PrimaryDeviceA(dev)) return ok;
    if (mode == ENUM_CURRENT_SETTINGS || mode == ENUM_REGISTRY_SETTINGS)
    {
        if (ok) { SpanModeA(dm); ONCE(3, "EnumDisplaySettingsA: current mode reported as %dx%d", W(), H()); }
        return ok;
    }
    // Mode list: one extra entry after the last real one, so the span size counts as a valid resolution.
    if (!ok && mode > 0)
    {
        DEVMODEA prev = {};
        prev.dmSize = sizeof(prev);
        if (EnumDisplaySettingsA(dev, mode - 1, &prev))
        {
            DEVMODEA cur = {};
            cur.dmSize = sizeof(cur);
            if (!EnumDisplaySettingsA(dev, ENUM_CURRENT_SETTINGS, &cur)) cur = prev;
            dm->dmBitsPerPel = cur.dmBitsPerPel;
            dm->dmDisplayFrequency = cur.dmDisplayFrequency;
            dm->dmDisplayFlags = cur.dmDisplayFlags;
            dm->dmFields = cur.dmFields;
            SpanModeA(dm);
            ONCE(4, "EnumDisplaySettingsA: added %dx%d@%lu as mode %lu", W(), H(), cur.dmDisplayFrequency, mode);
            return TRUE;
        }
    }
    return ok;
}

static LONG WINAPI Hk_ChangeDisplaySettingsExA(LPCSTR dev, DEVMODEA* dm, HWND hwnd, DWORD flags, LPVOID param)
{
    if (dm && PrimaryDeviceA(dev) && (dm->dmFields & DM_PELSWIDTH) && (int)dm->dmPelsWidth == W() && (int)dm->dmPelsHeight == H())
    {
        Log("ChangeDisplaySettingsExA to %lux%lu: nothing to change (the row is already that size)", dm->dmPelsWidth, dm->dmPelsHeight);
        return DISP_CHANGE_SUCCESSFUL;
    }
    return ChangeDisplaySettingsExA(dev, dm, hwnd, flags, param);
}

static int WINAPI Hk_GetSystemMetrics(int i)
{
    switch (i)
    {
    case SM_CXSCREEN: case SM_CXFULLSCREEN: case SM_CXMAXIMIZED: ONCE(5, "GetSystemMetrics: screen width reported as %d", W()); return W();
    case SM_CYSCREEN: case SM_CYFULLSCREEN: case SM_CYMAXIMIZED: return H();
    case SM_CXMAXTRACK: { int v = GetSystemMetrics(i); return v > W() + 32 ? v : W() + 32; }
    case SM_CYMAXTRACK: { int v = GetSystemMetrics(i); return v > H() + 64 ? v : H() + 64; }
    }
    return GetSystemMetrics(i);
}

// ============================================================ DXGI hooks

// Points one method of a COM class at a hook. The table is shared by every object of that class in the process,
// which is what we want. If a second class has a different method in that slot, it is left alone.
static void PatchVtbl(void* obj, int slot, void* hook, void** orig, const char* what)
{
    void** vt = *(void***)obj;
    if (vt[slot] == hook) return;
    if (*orig && vt[slot] != *orig) { Log("%s: another class has its own method here; left alone", what); return; }
    *orig = vt[slot];
    if (PatchPointer(&vt[slot], hook)) Log("hooked %s", what);
    else Log("could not hook %s (error %lu)", what, GetLastError());
}

typedef HRESULT(STDMETHODCALLTYPE* OutGetDesc_t)(IDXGIOutput*, DXGI_OUTPUT_DESC*);
typedef HRESULT(STDMETHODCALLTYPE* OutGetModes_t)(IDXGIOutput*, DXGI_FORMAT, UINT, UINT*, DXGI_MODE_DESC*);
typedef HRESULT(STDMETHODCALLTYPE* OutFind_t)(IDXGIOutput*, const DXGI_MODE_DESC*, DXGI_MODE_DESC*, IUnknown*);
typedef HRESULT(STDMETHODCALLTYPE* OutGetModes1_t)(IDXGIOutput1*, DXGI_FORMAT, UINT, UINT*, DXGI_MODE_DESC1*);
typedef HRESULT(STDMETHODCALLTYPE* OutFind1_t)(IDXGIOutput1*, const DXGI_MODE_DESC1*, DXGI_MODE_DESC1*, IUnknown*);
typedef HRESULT(STDMETHODCALLTYPE* OutGetDesc1_t)(IDXGIOutput6*, DXGI_OUTPUT_DESC1*);
typedef HRESULT(STDMETHODCALLTYPE* CreateSwapChain_t)(IDXGIFactory*, IUnknown*, DXGI_SWAP_CHAIN_DESC*, IDXGISwapChain**);
typedef HRESULT(STDMETHODCALLTYPE* CreateSwapChainForHwnd_t)(IDXGIFactory2*, IUnknown*, HWND, const DXGI_SWAP_CHAIN_DESC1*,
                                                             const DXGI_SWAP_CHAIN_FULLSCREEN_DESC*, IDXGIOutput*, IDXGISwapChain1**);
typedef HRESULT(STDMETHODCALLTYPE* SetFullscreen_t)(IDXGISwapChain*, BOOL, IDXGIOutput*);
typedef HRESULT(STDMETHODCALLTYPE* ResizeBuffers_t)(IDXGISwapChain*, UINT, UINT, UINT, DXGI_FORMAT, UINT);
typedef HRESULT(STDMETHODCALLTYPE* ResizeTarget_t)(IDXGISwapChain*, const DXGI_MODE_DESC*);
typedef HRESULT(WINAPI* CreateDXGIFactory1_t)(REFIID, void**);
typedef HRESULT(WINAPI* CreateDXGIFactory2_t)(UINT, REFIID, void**);
typedef HRESULT(WINAPI* D3D11CreateDevice_t)(IDXGIAdapter*, D3D_DRIVER_TYPE, HMODULE, UINT, const D3D_FEATURE_LEVEL*, UINT, UINT,
                                             ID3D11Device**, D3D_FEATURE_LEVEL*, ID3D11DeviceContext**);

static OutGetDesc_t R_OutGetDesc;
static OutGetModes_t R_OutGetModes;
static OutFind_t R_OutFind;
static OutGetModes1_t R_OutGetModes1;
static OutFind1_t R_OutFind1;
static OutGetDesc1_t R_OutGetDesc1;
static CreateSwapChain_t R_CreateSwapChain;
static CreateSwapChainForHwnd_t R_CreateSwapChainForHwnd;
static SetFullscreen_t R_SetFullscreen;
static ResizeBuffers_t R_ResizeBuffers;
static ResizeTarget_t R_ResizeTarget;
static CreateDXGIFactory1_t R_CreateDXGIFactory1;
static CreateDXGIFactory2_t R_CreateDXGIFactory2;
static D3D11CreateDevice_t R_D3D11CreateDevice;

// The primary output, asked through the object's own interface (always safe, hooked or not).
static bool IsPrimary(IDXGIOutput* o)
{
    DXGI_OUTPUT_DESC d = {};
    return SUCCEEDED(o->GetDesc(&d)) && d.Monitor == Primary();
}

static HRESULT STDMETHODCALLTYPE Hk_OutGetDesc(IDXGIOutput* o, DXGI_OUTPUT_DESC* d)
{
    HRESULT hr = R_OutGetDesc(o, d);
    if (SUCCEEDED(hr) && d && d->Monitor == Primary())
    {
        d->DesktopCoordinates = g.span;
        ONCE(6, "DXGI output GetDesc: primary reported as %dx%d at %d,%d", W(), H(), g.span.left, g.span.top);
    }
    return hr;
}

static HRESULT STDMETHODCALLTYPE Hk_OutGetDesc1(IDXGIOutput6* o, DXGI_OUTPUT_DESC1* d)
{
    HRESULT hr = R_OutGetDesc1(o, d);
    if (SUCCEEDED(hr) && d && d->Monitor == Primary())
    {
        d->DesktopCoordinates = g.span;
        ONCE(7, "DXGI output GetDesc1: primary reported as %dx%d", W(), H());
    }
    return hr;
}

template <typename Mode>
static void SpanMode(Mode& m, const Mode* like)
{
    if (like) m = *like;
    else { m = {}; m.RefreshRate.Numerator = 60; m.RefreshRate.Denominator = 1; }
    m.Width = W();
    m.Height = H();
}

// One extra mode, the span size, after the real ones.
template <typename Out, typename Mode, typename Fn>
static HRESULT ModesWithSpan(Fn real, Out* o, DXGI_FORMAT fmt, UINT flags, UINT* num, Mode* desc, int onceBit)
{
    if (!num || !IsPrimary((IDXGIOutput*)o)) return real(o, fmt, flags, num, desc);
    UINT n = 0;
    HRESULT hr = real(o, fmt, flags, &n, nullptr);
    if (FAILED(hr) || n == 0) return real(o, fmt, flags, num, desc);
    if (!desc) { *num = n + 1; return hr; }
    if (*num < n + 1) return real(o, fmt, flags, num, desc);
    UINT m = n;
    hr = real(o, fmt, flags, &m, desc);
    if (FAILED(hr)) return hr;
    // the widest real mode at this format is the template (refresh rate, scaling)
    UINT best = 0;
    for (UINT i = 1; i < m; i++) if (desc[i].Width * desc[i].Height >= desc[best].Width * desc[best].Height) best = i;
    Mode extra;
    SpanMode(extra, m ? &desc[best] : nullptr);
    if (!m) extra.Format = fmt;
    desc[m] = extra;
    *num = m + 1;
    ONCE(onceBit, "DXGI mode list (format %d): added %dx%d", (int)fmt, W(), H());
    return hr;
}

static HRESULT STDMETHODCALLTYPE Hk_OutGetModes(IDXGIOutput* o, DXGI_FORMAT f, UINT fl, UINT* n, DXGI_MODE_DESC* d)
{
    return ModesWithSpan(R_OutGetModes, o, f, fl, n, d, 8);
}

static HRESULT STDMETHODCALLTYPE Hk_OutGetModes1(IDXGIOutput1* o, DXGI_FORMAT f, UINT fl, UINT* n, DXGI_MODE_DESC1* d)
{
    return ModesWithSpan(R_OutGetModes1, o, f, fl, n, d, 9);
}

template <typename Mode>
static bool AnswerSpan(const Mode* want, Mode* closest)
{
    if (!want || !closest || (int)want->Width != W() || (int)want->Height != H()) return false;
    *closest = *want;
    if (!closest->RefreshRate.Numerator)
    {
        DEVMODEA cur = {};
        cur.dmSize = sizeof(cur);
        closest->RefreshRate.Numerator = EnumDisplaySettingsA(nullptr, ENUM_CURRENT_SETTINGS, &cur) && cur.dmDisplayFrequency > 1 ? cur.dmDisplayFrequency : 60;
        closest->RefreshRate.Denominator = 1;
    }
    if (closest->Format == DXGI_FORMAT_UNKNOWN) closest->Format = DXGI_FORMAT_R8G8B8A8_UNORM;
    if (closest->ScanlineOrdering == DXGI_MODE_SCANLINE_ORDER_UNSPECIFIED) closest->ScanlineOrdering = DXGI_MODE_SCANLINE_ORDER_PROGRESSIVE;
    return true;
}

static HRESULT STDMETHODCALLTYPE Hk_OutFind(IDXGIOutput* o, const DXGI_MODE_DESC* want, DXGI_MODE_DESC* closest, IUnknown* dev)
{
    if (IsPrimary(o) && AnswerSpan(want, closest)) { ONCE(10, "DXGI FindClosestMatchingMode: answered %dx%d", W(), H()); return S_OK; }
    return R_OutFind(o, want, closest, dev);
}

static HRESULT STDMETHODCALLTYPE Hk_OutFind1(IDXGIOutput1* o, const DXGI_MODE_DESC1* want, DXGI_MODE_DESC1* closest, IUnknown* dev)
{
    if (IsPrimary((IDXGIOutput*)o) && AnswerSpan(want, closest)) { ONCE(11, "DXGI FindClosestMatchingMode1: answered %dx%d", W(), H()); return S_OK; }
    return R_OutFind1(o, want, closest, dev);
}

static volatile LONG g_resizeLogs;
static volatile LONG g_pictureLogs;

// The size the game really draws, read back from the swap chain (a resize with 0x0 means "the window's size").
// Preflight reads this line and spreads the window only once the picture is as wide as the row.
static void LogPicture(IDXGISwapChain* sc)
{
    DXGI_SWAP_CHAIN_DESC d = {};
    if (InterlockedIncrement(&g_pictureLogs) <= 200 && SUCCEEDED(sc->GetDesc(&d)))
        Log("picture now %ux%u", d.BufferDesc.Width, d.BufferDesc.Height);
}

static HRESULT STDMETHODCALLTYPE Hk_SetFullscreen(IDXGISwapChain* sc, BOOL full, IDXGIOutput* target)
{
    Log("SetFullscreenState(%d)", full);
    return R_SetFullscreen(sc, full, target);
}

static HRESULT STDMETHODCALLTYPE Hk_ResizeBuffers(IDXGISwapChain* sc, UINT count, UINT w, UINT h, DXGI_FORMAT f, UINT flags)
{
    if (InterlockedIncrement(&g_resizeLogs) <= 40) Log("ResizeBuffers %ux%u%s", w, h, g.forceSwapChain ? " (forced to the span)" : "");
    if (g.forceSwapChain) { w = W(); h = H(); }
    HRESULT hr = R_ResizeBuffers(sc, count, w, h, f, flags);
    if (SUCCEEDED(hr)) LogPicture(sc);
    return hr;
}

static HRESULT STDMETHODCALLTYPE Hk_ResizeTarget(IDXGISwapChain* sc, const DXGI_MODE_DESC* m)
{
    if (m) Log("ResizeTarget %ux%u", m->Width, m->Height);
    return R_ResizeTarget(sc, m);
}

// Frame rate and video memory, written to the log every 20 seconds: a drawn row of three monitors is about three
// times the pixels of one, so this shows at a glance whether the game ran short of video memory.
typedef HRESULT(STDMETHODCALLTYPE* Present_t)(IDXGISwapChain*, UINT, UINT);
static Present_t R_Present;
static volatile LONG g_frames;
static volatile LONG g_fpsReports;
static ULONGLONG g_since;

static void ReportFrames(IDXGISwapChain* sc, ULONGLONG now)
{
    LONG frames = InterlockedExchange(&g_frames, 0);
    double secs = (now - g_since) / 1000.0;
    g_since = now;
    DXGI_SWAP_CHAIN_DESC d = {};
    sc->GetDesc(&d);
    char mem[160] = "";
    IDXGIDevice* dev = nullptr;
    if (SUCCEEDED(sc->GetDevice(IID_PPV_ARGS(&dev))))
    {
        IDXGIAdapter* ad = nullptr;
        if (SUCCEEDED(dev->GetAdapter(&ad)))
        {
            IDXGIAdapter3* a3 = nullptr;
            if (SUCCEEDED(ad->QueryInterface(IID_PPV_ARGS(&a3))))
            {
                DXGI_QUERY_VIDEO_MEMORY_INFO local = {}, sys = {};
                a3->QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &local);
                a3->QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_NON_LOCAL, &sys);
                sprintf_s(mem, "; video memory used %llu MB of a %llu MB budget%s, %llu MB in system memory",
                          local.CurrentUsage >> 20, local.Budget >> 20, local.CurrentUsage > local.Budget ? " (OVER BUDGET)" : "",
                          sys.CurrentUsage >> 20);
                a3->Release();
            }
            ad->Release();
        }
        dev->Release();
    }
    Log("%.1f fps over %.0f s, picture %ux%u%s", secs > 0 ? frames / secs : 0.0, secs, d.BufferDesc.Width, d.BufferDesc.Height, mem);
}

static HRESULT STDMETHODCALLTYPE Hk_Present(IDXGISwapChain* sc, UINT sync, UINT flags)
{
    if (!(flags & DXGI_PRESENT_TEST))
    {
        InterlockedIncrement(&g_frames);
        ULONGLONG now = GetTickCount64();
        if (!g_since) g_since = now;
        else if (now - g_since >= 20000 && InterlockedIncrement(&g_fpsReports) <= 1000) ReportFrames(sc, now);
    }
    return R_Present(sc, sync, flags);
}

static void HookSwapChain(IDXGISwapChain* sc)
{
    PatchVtbl(sc, 8, (void*)Hk_Present, (void**)&R_Present, "IDXGISwapChain::Present");
    PatchVtbl(sc, 10, (void*)Hk_SetFullscreen, (void**)&R_SetFullscreen, "IDXGISwapChain::SetFullscreenState");
    PatchVtbl(sc, 13, (void*)Hk_ResizeBuffers, (void**)&R_ResizeBuffers, "IDXGISwapChain::ResizeBuffers");
    PatchVtbl(sc, 14, (void*)Hk_ResizeTarget, (void**)&R_ResizeTarget, "IDXGISwapChain::ResizeTarget");
}

static HRESULT STDMETHODCALLTYPE Hk_CreateSwapChain(IDXGIFactory* f, IUnknown* dev, DXGI_SWAP_CHAIN_DESC* d, IDXGISwapChain** sc)
{
    DXGI_SWAP_CHAIN_DESC copy;
    if (d)
    {
        Log("CreateSwapChain %ux%u windowed=%d", d->BufferDesc.Width, d->BufferDesc.Height, d->Windowed);
        if (g.forceSwapChain) { copy = *d; copy.BufferDesc.Width = W(); copy.BufferDesc.Height = H(); d = &copy; Log("  forced to %dx%d", W(), H()); }
    }
    HRESULT hr = R_CreateSwapChain(f, dev, d, sc);
    if (SUCCEEDED(hr) && sc && *sc) { HookSwapChain(*sc); LogPicture(*sc); }
    else Log("  failed 0x%08lx", hr);
    return hr;
}

static HRESULT STDMETHODCALLTYPE Hk_CreateSwapChainForHwnd(IDXGIFactory2* f, IUnknown* dev, HWND hwnd, const DXGI_SWAP_CHAIN_DESC1* d,
                                                           const DXGI_SWAP_CHAIN_FULLSCREEN_DESC* fs, IDXGIOutput* only, IDXGISwapChain1** sc)
{
    DXGI_SWAP_CHAIN_DESC1 copy;
    if (d)
    {
        Log("CreateSwapChainForHwnd %ux%u", d->Width, d->Height);
        if (g.forceSwapChain) { copy = *d; copy.Width = W(); copy.Height = H(); d = &copy; Log("  forced to %dx%d", W(), H()); }
    }
    HRESULT hr = R_CreateSwapChainForHwnd(f, dev, hwnd, d, fs, only, sc);
    if (SUCCEEDED(hr) && sc && *sc) { HookSwapChain(*sc); LogPicture(*sc); }
    else Log("  failed 0x%08lx", hr);
    return hr;
}

static void HookFactoryAndOutputs(IDXGIFactory1* fac)
{
    PatchVtbl(fac, 10, (void*)Hk_CreateSwapChain, (void**)&R_CreateSwapChain, "IDXGIFactory::CreateSwapChain");
    IDXGIFactory2* f2 = nullptr;
    if (SUCCEEDED(fac->QueryInterface(IID_PPV_ARGS(&f2))))
    {
        PatchVtbl(f2, 15, (void*)Hk_CreateSwapChainForHwnd, (void**)&R_CreateSwapChainForHwnd, "IDXGIFactory2::CreateSwapChainForHwnd");
        f2->Release();
    }
    IDXGIAdapter1* ad = nullptr;
    for (UINT i = 0; fac->EnumAdapters1(i, &ad) != DXGI_ERROR_NOT_FOUND; i++)
    {
        if (!ad) continue;
        IDXGIOutput* out = nullptr;
        for (UINT j = 0; ad->EnumOutputs(j, &out) != DXGI_ERROR_NOT_FOUND; j++)
        {
            if (!out) continue;
            PatchVtbl(out, 7, (void*)Hk_OutGetDesc, (void**)&R_OutGetDesc, "IDXGIOutput::GetDesc");
            PatchVtbl(out, 8, (void*)Hk_OutGetModes, (void**)&R_OutGetModes, "IDXGIOutput::GetDisplayModeList");
            PatchVtbl(out, 9, (void*)Hk_OutFind, (void**)&R_OutFind, "IDXGIOutput::FindClosestMatchingMode");
            IDXGIOutput1* o1 = nullptr;
            if (SUCCEEDED(out->QueryInterface(IID_PPV_ARGS(&o1))))
            {
                PatchVtbl(o1, 19, (void*)Hk_OutGetModes1, (void**)&R_OutGetModes1, "IDXGIOutput1::GetDisplayModeList1");
                PatchVtbl(o1, 20, (void*)Hk_OutFind1, (void**)&R_OutFind1, "IDXGIOutput1::FindClosestMatchingMode1");
                o1->Release();
            }
            IDXGIOutput6* o6 = nullptr;
            if (SUCCEEDED(out->QueryInterface(IID_PPV_ARGS(&o6))))
            {
                PatchVtbl(o6, 27, (void*)Hk_OutGetDesc1, (void**)&R_OutGetDesc1, "IDXGIOutput6::GetDesc1");
                o6->Release();
            }
            out->Release();
            out = nullptr;
        }
        ad->Release();
        ad = nullptr;
    }
}

// Hooks DXGI's classes once, through a factory of our own (the game's factories share the same method tables).
static void EnsureDxgi()
{
    static volatile LONG done = 0;
    if (InterlockedExchange(&done, 1)) return;
    HMODULE dxgi = LoadLibraryW(L"dxgi.dll");
    auto create = dxgi ? (CreateDXGIFactory1_t)GetProcAddress(dxgi, "CreateDXGIFactory1") : nullptr;
    IDXGIFactory1* fac = nullptr;
    if (!create || FAILED(create(IID_PPV_ARGS(&fac))) || !fac) { Log("DXGI: could not make a factory to hook"); return; }
    HookFactoryAndOutputs(fac);
    fac->Release();
}

static HRESULT WINAPI Hk_CreateDXGIFactory1(REFIID riid, void** out)
{
    EnsureDxgi();
    ONCE(12, "CreateDXGIFactory1 called by the game");
    return R_CreateDXGIFactory1(riid, out);
}

// DirectX 12 games (Wreckfest 2) make their factory this way and may never call the two entry points around it.
static HRESULT WINAPI Hk_CreateDXGIFactory2(UINT flags, REFIID riid, void** out)
{
    EnsureDxgi();
    ONCE(14, "CreateDXGIFactory2 called by the game");
    return R_CreateDXGIFactory2(flags, riid, out);
}

static HRESULT WINAPI Hk_D3D11CreateDevice(IDXGIAdapter* a, D3D_DRIVER_TYPE t, HMODULE sw, UINT flags, const D3D_FEATURE_LEVEL* fl, UINT nfl,
                                           UINT sdk, ID3D11Device** dev, D3D_FEATURE_LEVEL* got, ID3D11DeviceContext** ctx)
{
    EnsureDxgi();
    ONCE(13, "D3D11CreateDevice called by the game");
    return R_D3D11CreateDevice(a, t, sw, flags, fl, nfl, sdk, dev, got, ctx);
}

// ============================================================ import table of the game's exe

struct ImportHook
{
    const char* dll;
    const char* func;
    void* hook;
    void** orig;   // where to keep the address the game had (needed only for the DXGI/D3D11 entry points)
    void** slot;
};

static ImportHook g_hooks[] = {
    { "user32.dll", "GetMonitorInfoW", (void*)Hk_GetMonitorInfoW, nullptr, nullptr },
    { "user32.dll", "GetMonitorInfoA", (void*)Hk_GetMonitorInfoA, nullptr, nullptr },
    { "user32.dll", "MonitorFromRect", (void*)Hk_MonitorFromRect, nullptr, nullptr },
    { "user32.dll", "EnumDisplaySettingsA", (void*)Hk_EnumDisplaySettingsA, nullptr, nullptr },
    { "user32.dll", "ChangeDisplaySettingsExA", (void*)Hk_ChangeDisplaySettingsExA, nullptr, nullptr },
    { "user32.dll", "GetSystemMetrics", (void*)Hk_GetSystemMetrics, nullptr, nullptr },
    { "dxgi.dll", "CreateDXGIFactory1", (void*)Hk_CreateDXGIFactory1, (void**)&R_CreateDXGIFactory1, nullptr },
    { "dxgi.dll", "CreateDXGIFactory2", (void*)Hk_CreateDXGIFactory2, (void**)&R_CreateDXGIFactory2, nullptr },
    { "d3d11.dll", "D3D11CreateDevice", (void*)Hk_D3D11CreateDevice, (void**)&R_D3D11CreateDevice, nullptr },
};

static void** FindImport(HMODULE mod, const char* dll, const char* func)
{
    auto base = (BYTE*)mod;
    auto dos = (IMAGE_DOS_HEADER*)base;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE) return nullptr;
    auto nt = (IMAGE_NT_HEADERS*)(base + dos->e_lfanew);
    auto dir = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
    if (!dir.VirtualAddress) return nullptr;
    for (auto imp = (IMAGE_IMPORT_DESCRIPTOR*)(base + dir.VirtualAddress); imp->Name; imp++)
    {
        if (_stricmp((const char*)(base + imp->Name), dll) != 0) continue;
        auto slots = (IMAGE_THUNK_DATA*)(base + imp->FirstThunk);
        if (imp->OriginalFirstThunk)
        {
            auto names = (IMAGE_THUNK_DATA*)(base + imp->OriginalFirstThunk);
            for (; names->u1.AddressOfData; names++, slots++)
            {
                if (IMAGE_SNAP_BY_ORDINAL(names->u1.Ordinal)) continue;
                auto byName = (IMAGE_IMPORT_BY_NAME*)(base + names->u1.AddressOfData);
                if (strcmp((const char*)byName->Name, func) == 0) return (void**)&slots->u1.Function;
            }
        }
        else
        {
            // No name table: match on the resolved address instead.
            HMODULE m = GetModuleHandleA(dll);
            void* target = m ? (void*)GetProcAddress(m, func) : nullptr;
            for (; target && slots->u1.Function; slots++)
                if ((void*)slots->u1.Function == target) return (void**)&slots->u1.Function;
        }
    }
    return nullptr;
}

static int PatchImports(bool firstTime)
{
    HMODULE exe = GetModuleHandleW(nullptr);
    int changed = 0;
    for (auto& h : g_hooks)
    {
        if (!h.slot) h.slot = FindImport(exe, h.dll, h.func);
        if (!h.slot) { if (firstTime) Log("the game does not import %s!%s", h.dll, h.func); continue; }
        void* now = *h.slot;
        if (now == h.hook || !now) continue;
        if (h.orig) *h.orig = now;   // what the loader (or an overlay) put there
        if (PatchPointer(h.slot, h.hook))
        {
            changed++;
            Log(firstTime ? "hooked %s!%s" : "hooked %s!%s again (it was reset)", h.dll, h.func);
        }
    }
    return changed;
}

// Steam's DRM wrapper unpacks the game after we load: keep the hooks in place for the first minute.
static DWORD WINAPI Repatcher(LPVOID)
{
    for (int i = 0; i < 600; i++)
    {
        Sleep(100);
        PatchImports(false);
    }
    return 0;
}

BOOL APIENTRY DllMain(HMODULE self, DWORD reason, LPVOID)
{
    if (reason != DLL_PROCESS_ATTACH) return TRUE;
    DisableThreadLibraryCalls(self);
    if (!ReadConfig(self)) return TRUE;   // not a Preflight session: plain version.dll
    InitializeCriticalSection(&g_logLock);
    OpenLog();
    g.on = true;
    Log("%s active: the primary monitor becomes %dx%d at %d,%d%s", PreflightSpanMarker, W(), H(), g.span.left, g.span.top,
        g.forceSwapChain ? "; swap chain forced to that size" : "");
    PatchImports(true);
    HANDLE t = CreateThread(nullptr, 0, Repatcher, nullptr, 0, nullptr);
    if (t) CloseHandle(t);
    return TRUE;
}
