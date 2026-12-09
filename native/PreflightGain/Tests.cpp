#define PREFLIGHT_GAIN_TEST
#include "PreflightGain.cpp"
#include <iostream>
#include <stdexcept>
static int checks = 0;
static void Check(bool ok, const char* name) { if (!ok) throw std::runtime_error(name); ++checks; }
struct Fake { void** table; DWORD gain = 5000; Model effect; DWORD lastFlags = 0; ULONG refs = 1; };
static HRESULT STDMETHODCALLTYPE FakeQI(void* p, REFIID, void** out) { *out = p; ++((Fake*)p)->refs; return S_OK; }
static ULONG STDMETHODCALLTYPE FakeRelease(void* p) { return --((Fake*)p)->refs; }
static ULONG STDMETHODCALLTYPE FakeAddRef(void* p) { return ++((Fake*)p)->refs; }
static HRESULT STDMETHODCALLTYPE FakeSetProp(void* p, REFGUID, LPCDIPROPHEADER v) { ((Fake*)p)->gain = ((const DIPROPDWORD*)v)->dwData; return DI_OK; }
static HRESULT STDMETHODCALLTYPE FakeGetProp(void* p, REFGUID, LPDIPROPHEADER v) { ((DIPROPDWORD*)v)->dwData = ((Fake*)p)->gain; return DI_OK; }
static HRESULT STDMETHODCALLTYPE FakeSet(void* p, LPCDIEFFECT v, DWORD flags) { auto f = (Fake*)p; Merge(f->effect, v, flags); f->lastFlags = flags; return DI_OK; }
static HRESULT STDMETHODCALLTYPE FakeGet(void* p, LPDIEFFECT v, DWORD flags) { auto f = (Fake*)p; if (flags & DIEP_GAIN) v->dwGain = f->effect.gain; return DI_OK; }
static HRESULT STDMETHODCALLTYPE FakeStart(void*, DWORD, DWORD) { return DI_OK; }
static HRESULT STDMETHODCALLTYPE FakeStop(void*) { return DI_OK; }
static HRESULT STDMETHODCALLTYPE FakeCommand(void*, DWORD) { return DI_OK; }
int main() {
    try {
        for (long v = -10000; v <= 10000; v += 25) {
            Check(GainMath::Scale(v, 1) == v, "100% identity");
            auto s = GainMath::Scale(v, 2);
            Check(std::abs(s) <= 10000 && (v == 0 ? s == 0 : (v < 0) == (s < 0)), "sign and limit");
            Check(std::abs(s) >= std::abs(v), "never weakens original force");
        }
        Check(GainMath::LinearGain(5000, 2) == 10000, "device/effect gain headroom first");
        DICONSTANTFORCE c{ 2000 }; DIEFFECT e{}; e.dwSize = sizeof e; e.dwGain = 10000; e.dwDuration = INFINITE; e.dwTriggerButton = DIEB_NOTRIGGER; e.cbTypeSpecificParams = sizeof c; e.lpvTypeSpecificParams = &c;
        Model m; m.type = GUID_ConstantForce; Merge(m, &e, DIEP_ALLPARAMS); bool known;
        Check(Bound(m, known) == 2000 && known, "constant bound");
        Scaled unchanged(&e, m, DIEP_ALLPARAMS, 1); Check(memcmp(&e, &unchanged.e, sizeof e) == 0, "measurement arguments unchanged");
        Scaled doubled(&e, m, DIEP_ALLPARAMS, 2); Check(Read<DICONSTANTFORCE>(doubled.data).lMagnitude == 4000, "constant boost");
        DIPERIODIC p{ 4000, -3000, 100, 5000 }; e.cbTypeSpecificParams = sizeof p; e.lpvTypeSpecificParams = &p; m.type = GUID_Sine; Merge(m, &e, DIEP_ALLPARAMS);
        Scaled periodic(&e, m, DIEP_ALLPARAMS, 2); auto po = Read<DIPERIODIC>(periodic.data);
        Check(po.dwMagnitude + std::abs(po.lOffset) <= 10000 && po.dwPeriod == p.dwPeriod && po.dwPhase == p.dwPhase, "periodic combined cap and timing");
        DICONDITION cond{ 400, 2000, -3000, 5000, 6000, 800 }; e.cbTypeSpecificParams = sizeof cond; e.lpvTypeSpecificParams = &cond; m.type = GUID_Spring; Merge(m, &e, DIEP_ALLPARAMS);
        Scaled condition(&e, m, DIEP_ALLPARAMS, 2); auto co = Read<DICONDITION>(condition.data);
        Check(co.lOffset == cond.lOffset && co.lDeadBand == cond.lDeadBand && co.lPositiveCoefficient == 4000, "condition preserves position and deadband");
        DIENVELOPE env{ sizeof env, 1000, 123, 2000, 456 }; e.lpEnvelope = &env; Merge(m, &e, DIEP_ENVELOPE);
        Scaled envelope(&e, m, DIEP_ENVELOPE, 2); Check(envelope.envelope.dwAttackLevel == 2000 && envelope.envelope.dwAttackTime == 123 && envelope.envelope.dwFadeTime == 456, "envelope levels only");
        e.dwTriggerButton = 1; Merge(m, &e, DIEP_TRIGGERBUTTON); Bound(m, known); Check(!known, "hardware triggers cannot qualify unseen force");
        e.dwTriggerButton = DIEB_NOTRIGGER; e.lpEnvelope = nullptr; e.cbTypeSpecificParams = sizeof c; e.lpvTypeSpecificParams = &c; m = Model{}; m.type = GUID_ConstantForce; Merge(m, &e, DIEP_ALLPARAMS);
        void* dt[32]{}; dt[0] = (void*)&FakeQI; dt[1] = (void*)&FakeAddRef; dt[2] = (void*)&FakeRelease; dt[5] = (void*)&FakeGetProp; dt[6] = (void*)&FakeSetProp; dt[22] = (void*)&FakeCommand;
        void* ft[13]{}; ft[0] = (void*)&FakeQI; ft[1] = (void*)&FakeAddRef; ft[2] = (void*)&FakeRelease; ft[5] = (void*)&FakeGet; ft[6] = (void*)&FakeSet; ft[7] = (void*)&FakeStart; ft[8] = ft[11] = (void*)&FakeStop;
        Fake dev{ dt }, fx{ ft }; fx.effect = m;
        auto d = std::make_shared<DeviceState>(); d->object = &dev; d->gain = d->sentGain = 5000; d->gainKnown = true; d->autoCenterKnown = d->autoCenterOff = true;
        auto pd = Patch(&dev, Kind::Device, d); d->object = pd; auto pf = Patch(&fx, Kind::Effect, d, &m.type); Find(pf)->model = m; devices.push_back(d);
        percent = 100; DWORD flags = DIEP_GAIN; DIEFFECT gain{}; gain.dwSize = sizeof gain; gain.dwGain = 8000;
        SetParameters(pf, &gain, flags); Check(fx.lastFlags == flags && fx.effect.gain == 8000, "measurement partial update retains flags");
        percent = 200; SetParameters(pf, &gain, flags);
        Check(dev.gain == 10000 && fx.effect.gain == 8000, "device gain consumed before effect gain");
        DIEFFECT read{}; read.dwSize = sizeof read; GetParameters(pf, &read, DIEP_GAIN); Check(read.dwGain == 8000, "game reads original effect gain");
        DIPROPDWORD prop{}; prop.diph.dwSize = sizeof prop; GetProp(pd, DIPROP_FFGAIN, &prop.diph); Check(prop.dwData == 5000, "game reads original device gain");
        void* alias = nullptr; Query(pf, IID_IDirectInputEffect, &alias); Check(alias == pf && !opaque, "QueryInterface identity"); Release(pf);
        Start(pf, 1, 0); Sample(); Check(activeSamples > 0 && peak > 0, "active effect measured");
        StopEffect<8>(pf); Check(!Find(pf)->model.playing, "stop removes active force");
        Start(pf, INFINITE, 0); Command(pd, DISFFC_PAUSE); Check(d->paused, "pause tracked"); Command(pd, DISFFC_CONTINUE); Command(pd, DISFFC_STOPALL); Check(!Find(pf)->model.playing, "stop all tracked");
        CheckOwner(); Check(percent == 100 && dev.gain == 5000 && fx.effect.gain == 8000, "owner exit restores original game values");
        percent = 200; Reapply(d);
        Opaque(d); Check(opaque && dev.gain == 5000 && fx.effect.gain == 8000, "unknown escape restores game values");
        Command(pd, DISFFC_RESET); Check(d->passthrough && !d->gainKnown, "reset invalidates gain assumptions");
        Check(Release(pf) == 0 && !Find(pf), "effect release bookkeeping"); Check(Release(pd) == 0 && !Find(pd), "device release bookkeeping");
        opaque = false; fault = false; percent = 200;
        Fake lateDev{ dt }, lateFx{ ft }; lateFx.effect = m;
        auto late = std::make_shared<DeviceState>(); late->gain = late->sentGain = 5000; late->gainKnown = late->autoCenterKnown = late->autoCenterOff = true;
        auto lp = Patch(&lateDev, Kind::Device, late); late->object = lp;
        auto lf = Patch(&lateFx, Kind::Effect, late, &m.type); Find(lf)->model = m;
        Reapply(late); Check(lateDev.gain == 10000, "late-effect boosted device gain");
        Release(lp); Check(lateDev.refs == 1, "effects retain real device after app releases proxy");
        percent = 100; Reapply(late); Check(lateDev.gain == 5000, "restore after device proxy was released");
        Release(lf); late.reset(); Check(lateDev.refs == 0, "private device reference released");
        LPDIRECTINPUT8W real = nullptr;
        auto hr = DirectInput8Create(GetModuleHandleW(nullptr), DIRECTINPUT_VERSION, IID_IDirectInput8W, (void**)&real, nullptr);
        Check(SUCCEEDED(hr) && real && !enabled && !Find(real), "no ini forwards to real Windows DirectInput without hooks");
        real->Release();
        wchar_t host[32768]{}; GetModuleFileNameW(nullptr, host, 32768); std::wstring dll(host); dll = dll.substr(0, dll.find_last_of(L"\\/") + 1) + L"PreflightGain.dll";
        HMODULE proxy = LoadLibraryW(dll.c_str()); Check(proxy != nullptr, "load built proxy DLL");
        for (auto name : { "DirectInput8Create", "DllCanUnloadNow", "DllGetClassObject", "DllRegisterServer", "DllUnregisterServer", "GetdfDIJoystick", "PreflightGainMarker" }) Check(GetProcAddress(proxy, name) != nullptr, "forwarded export exists");
        using Factory = HRESULT(WINAPI*)(HINSTANCE, DWORD, REFIID, void**, LPUNKNOWN);
        real = nullptr; hr = ((Factory)GetProcAddress(proxy, "DirectInput8Create"))(GetModuleHandleW(nullptr), DIRECTINPUT_VERSION, IID_IDirectInput8W, (void**)&real, nullptr);
        Check(SUCCEEDED(hr) && real, "built DLL forwards Windows factory without ini"); real->Release(); FreeLibrary(proxy);
        std::cout << "PASS " << checks << " assertions (no physical forces sent)\n"; return 0;
    } catch (const std::exception& ex) { std::cerr << "FAIL " << ex.what() << "\n"; return 1; }
}
