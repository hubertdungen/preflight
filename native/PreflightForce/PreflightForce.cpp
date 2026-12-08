// PreflightForce: holds a light centring spring and damping on a steering wheel while a game runs.
// For games that send no force feedback of their own (Arma 3 and the like), so the wheel doesn't
// flop loose in your hands. Preflight starts it once the game has opened the wheel, and it stops
// on its own when the game closes, when Preflight closes its input, or after --seconds.
//
//   PreflightForce.exe --vidpid 346E:0006 --spring 35 --damper 25 --pid 1234
//   PreflightForce.exe --list                 (lists force-feedback devices)
//   PreflightForce.exe --spring 30 --seconds 10   (first force-feedback wheel, for 10 seconds)
//
// Exit codes: 0 done, 2 bad arguments, 3 another program (the game) already drives the wheel's
// force feedback, 4 DirectInput unavailable.
#define DIRECTINPUT_VERSION 0x0800
#include <windows.h>
#include <dinput.h>
#include <stdio.h>
#include <stdlib.h>
#include <stdarg.h>
#include <wchar.h>

static const LONG MaxPercent = 60;   // never more than 60% of the wheel's force

static bool g_list = false;
static volatile LONG g_quit = 0;

static void Out(const char* fmt, ...)
{
    va_list a;
    va_start(a, fmt);
    vprintf(fmt, a);
    va_end(a);
    printf("\n");
    fflush(stdout);
}

static const char* Utf8(const wchar_t* w)
{
    static char buf[4][512];
    static int n = 0;
    char* b = buf[n++ & 3];
    if (!WideCharToMultiByte(CP_UTF8, 0, w, -1, b, 512, nullptr, nullptr)) b[0] = 0;
    return b;
}

struct Found
{
    WORD vid = 0, pid = 0;
    bool any = true, ok = false;
    GUID inst = {};
    wchar_t name[MAX_PATH] = {};
};

static BOOL CALLBACK OnDevice(LPCDIDEVICEINSTANCEW d, LPVOID p)
{
    Found* f = (Found*)p;
    WORD vid = LOWORD(d->guidProduct.Data1), pid = HIWORD(d->guidProduct.Data1);
    if (g_list)
    {
        Out("ffb-device %04X:%04X %s", vid, pid, Utf8(d->tszProductName));
        return DIENUM_CONTINUE;
    }
    if (f->any || (vid == f->vid && pid == f->pid))
    {
        f->inst = d->guidInstance;
        wcsncpy_s(f->name, d->tszProductName, _TRUNCATE);
        f->ok = true;
        return DIENUM_STOP;
    }
    return DIENUM_CONTINUE;
}

static BOOL CALLBACK OnAxis(LPCDIDEVICEOBJECTINSTANCEW o, LPVOID p)
{
    if (o->dwFlags & DIDOI_FFACTUATOR) { *(DWORD*)p = o->dwType; return DIENUM_STOP; }
    return DIENUM_CONTINUE;
}

static DWORD WINAPI WatchInput(LPVOID)
{
    // Preflight keeps our standard input open while it wants the force on; when it closes it
    // (or Preflight itself goes away), the read ends and we let go of the wheel.
    char buf[64];
    DWORD got;
    HANDLE in = GetStdHandle(STD_INPUT_HANDLE);
    while (ReadFile(in, buf, sizeof buf, &got, nullptr) && got > 0) {}
    InterlockedExchange(&g_quit, 1);
    return 0;
}

struct Wheel
{
    IDirectInputDevice8W* dev = nullptr;
    IDirectInputEffect* spring = nullptr;
    IDirectInputEffect* damper = nullptr;
    wchar_t name[MAX_PATH] = {};

    void Start()
    {
        if (spring) spring->Start(1, 0);
        if (damper) damper->Start(1, 0);
    }

    void Close()
    {
        IDirectInputEffect** all[2] = { &spring, &damper };
        for (IDirectInputEffect** e : all)
            if (*e) { (*e)->Stop(); (*e)->Unload(); (*e)->Release(); *e = nullptr; }
        if (dev) { dev->Unacquire(); dev->Release(); dev = nullptr; }
    }
};

static IDirectInputEffect* MakeCondition(IDirectInputDevice8W* dev, REFGUID kind, DWORD axis, bool byId, LONG percent)
{
    DIEFFECTINFOW info = { sizeof info };
    if (FAILED(dev->GetEffectInfo(&info, kind))) return nullptr;
    LONG k = percent * 100;
    DICONDITION c = {};
    c.lOffset = 0;
    c.lPositiveCoefficient = c.lNegativeCoefficient = k;
    c.dwPositiveSaturation = c.dwNegativeSaturation = MaxPercent * 100;
    c.lDeadBand = 0;
    DWORD axes[1] = { axis };
    LONG dir[1] = { 0 };
    DIEFFECT e = {};
    e.dwSize = sizeof e;
    e.dwFlags = DIEFF_CARTESIAN | (byId ? DIEFF_OBJECTIDS : DIEFF_OBJECTOFFSETS);
    e.dwDuration = INFINITE;
    e.dwGain = DI_FFNOMINALMAX;
    e.dwTriggerButton = DIEB_NOTRIGGER;
    e.cAxes = 1;
    e.rgdwAxes = axes;
    e.rglDirection = dir;
    e.cbTypeSpecificParams = sizeof c;
    e.lpvTypeSpecificParams = &c;
    IDirectInputEffect* fx = nullptr;
    if (FAILED(dev->CreateEffect(kind, &e, &fx, nullptr))) return nullptr;
    return fx;
}

// 0 = holding, 1 = not there yet (try again later), 3 = the game drives the force itself
static int Open(IDirectInput8W* di, HWND hwnd, const Found& want, LONG springPct, LONG damperPct, Wheel& w, HRESULT& why)
{
    Found f = want;
    why = di->EnumDevices(DI8DEVCLASS_GAMECTRL, OnDevice, &f, DIEDFL_ATTACHEDONLY | DIEDFL_FORCEFEEDBACK);
    if (!f.ok) return 1;
    if (FAILED(why = di->CreateDevice(f.inst, &w.dev, nullptr))) return 1;
    wcsncpy_s(w.name, f.name, _TRUNCATE);
    if (FAILED(why = w.dev->SetDataFormat(&c_dfDIJoystick2)) ||
        FAILED(why = w.dev->SetCooperativeLevel(hwnd, DISCL_EXCLUSIVE | DISCL_BACKGROUND)))
    {
        w.Close();
        return 1;
    }
    DIPROPDWORD ac = {};
    ac.diph.dwSize = sizeof ac;
    ac.diph.dwHeaderSize = sizeof ac.diph;
    ac.diph.dwHow = DIPH_DEVICE;
    ac.dwData = DIPROPAUTOCENTER_OFF;
    w.dev->SetProperty(DIPROP_AUTOCENTER, &ac.diph);
    why = w.dev->Acquire();
    if (why == DIERR_OTHERAPPHASPRIO) { w.Close(); return 3; }
    if (FAILED(why)) { w.Close(); return 1; }

    DWORD axis = 0;
    w.dev->EnumObjects(OnAxis, &axis, DIDFT_AXIS | DIDFT_FFACTUATOR);
    bool byId = axis != 0;
    if (!byId) axis = DIJOFS_X;
    if (springPct > 0) w.spring = MakeCondition(w.dev, GUID_Spring, axis, byId, springPct);
    if (damperPct > 0) w.damper = MakeCondition(w.dev, GUID_Damper, axis, byId, damperPct);
    if (!w.spring && !w.damper)
    {
        why = E_NOTIMPL;
        w.Close();
        return 1;
    }
    w.Start();
    return 0;
}

static LONG Clamp(LONG v) { return v < 0 ? 0 : v > MaxPercent ? MaxPercent : v; }

int wmain(int argc, wchar_t** argv)
{
    Found want;
    LONG springPct = 30, damperPct = 20;
    DWORD gamePid = 0, seconds = 0;
    for (int i = 1; i < argc; i++)
    {
        const wchar_t* a = argv[i];
        const wchar_t* v = i + 1 < argc ? argv[i + 1] : nullptr;
        if (!_wcsicmp(a, L"--list")) g_list = true;
        else if (!_wcsicmp(a, L"--vidpid") && v)
        {
            unsigned vid = 0, pid = 0;
            if (swscanf_s(v, L"%x:%x", &vid, &pid) != 2) { Out("error bad --vidpid %s", Utf8(v)); return 2; }
            want.vid = (WORD)vid; want.pid = (WORD)pid; want.any = false; i++;
        }
        else if (!_wcsicmp(a, L"--spring") && v) { springPct = Clamp(_wtol(v)); i++; }
        else if (!_wcsicmp(a, L"--damper") && v) { damperPct = Clamp(_wtol(v)); i++; }
        else if (!_wcsicmp(a, L"--pid") && v) { gamePid = (DWORD)_wtol(v); i++; }
        else if (!_wcsicmp(a, L"--seconds") && v) { seconds = (DWORD)_wtol(v); i++; }
        else { Out("error unknown argument %s", Utf8(a)); return 2; }
    }

    HINSTANCE hi = GetModuleHandleW(nullptr);
    IDirectInput8W* di = nullptr;
    if (FAILED(DirectInput8Create(hi, DIRECTINPUT_VERSION, IID_IDirectInput8W, (void**)&di, nullptr)))
    {
        Out("error DirectInput is not available");
        return 4;
    }
    if (g_list)
    {
        Found f;
        di->EnumDevices(DI8DEVCLASS_GAMECTRL, OnDevice, &f, DIEDFL_ATTACHEDONLY | DIEDFL_FORCEFEEDBACK);
        Out("done");
        di->Release();
        return 0;
    }

    // Exclusive access, which force feedback needs, has to name a top-level window of ours.
    WNDCLASSW wc = {};
    wc.lpfnWndProc = DefWindowProcW;
    wc.hInstance = hi;
    wc.lpszClassName = L"PreflightForce";
    RegisterClassW(&wc);
    HWND hwnd = CreateWindowExW(WS_EX_TOOLWINDOW, wc.lpszClassName, L"Preflight force", WS_POPUP,
                                0, 0, 1, 1, nullptr, nullptr, hi, nullptr);

    HANDLE game = gamePid ? OpenProcess(SYNCHRONIZE, FALSE, gamePid) : nullptr;
    if (gamePid && !game) { Out("stopped the game (pid %lu) is not running", gamePid); di->Release(); return 0; }
    if (GetFileType(GetStdHandle(STD_INPUT_HANDLE)) == FILE_TYPE_PIPE)
        CloseHandle(CreateThread(nullptr, 0, WatchInput, nullptr, 0, nullptr));

    ULONGLONG until = seconds ? GetTickCount64() + seconds * 1000ULL : 0;
    ULONGLONG nextTry = 0;
    HRESULT lastWhy = S_OK;
    Wheel w;
    int code = 0;
    bool waitedSaid = false;
    for (;;)
    {
        MSG m;
        while (PeekMessageW(&m, nullptr, 0, 0, PM_REMOVE)) DispatchMessageW(&m);
        if (g_quit) { Out("stopped Preflight let go"); break; }
        if (game && WaitForSingleObject(game, 0) == WAIT_OBJECT_0) { Out("stopped the game closed"); break; }
        if (until && GetTickCount64() >= until) { Out("stopped time is up"); break; }

        if (!w.dev)
        {
            if (GetTickCount64() >= nextTry)
            {
                HRESULT why = S_OK;
                int r = Open(di, hwnd, want, springPct, damperPct, w, why);
                if (r == 0)
                {
                    Out("holding %s: spring %ld%%, damping %ld%%%s%s", Utf8(w.name), w.spring ? springPct : 0L,
                        w.damper ? damperPct : 0L, springPct > 0 && !w.spring ? " (this wheel takes no spring effect)" : "",
                        damperPct > 0 && !w.damper ? " (this wheel takes no damping effect)" : "");
                    waitedSaid = false;
                }
                else if (r == 3)
                {
                    Out("busy another program already drives this wheel's force feedback, so the game has its own");
                    code = 3;
                    break;
                }
                else if (!waitedSaid || why != lastWhy)
                {
                    if (why == E_NOTIMPL) Out("waiting the wheel takes neither a spring nor a damping effect");
                    else if (SUCCEEDED(why)) Out("waiting no force-feedback wheel%s is connected", want.any ? "" : " with that id");
                    else Out("waiting no force-feedback wheel%s is ready yet (0x%08lX)", want.any ? "" : " with that id", (unsigned long)why);
                    waitedSaid = true;
                    lastWhy = why;
                }
                nextTry = GetTickCount64() + 3000;
            }
        }
        else
        {
            HRESULT hr = w.dev->Poll();
            if (hr == DIERR_INPUTLOST || hr == DIERR_NOTACQUIRED)
            {
                hr = w.dev->Acquire();
                if (SUCCEEDED(hr)) { w.Start(); Out("holding again"); }
                else if (hr == DIERR_OTHERAPPHASPRIO) { Out("busy another program took the wheel's force feedback"); w.Close(); code = 3; break; }
                else { Out("lost the wheel (0x%08lX), looking for it again", (unsigned long)hr); w.Close(); nextTry = GetTickCount64() + 3000; }
            }
        }
        Sleep(250);
    }
    w.Close();
    if (game) CloseHandle(game);
    if (hwnd) DestroyWindow(hwnd);
    di->Release();
    return code;
}
