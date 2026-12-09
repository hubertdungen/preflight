// PreflightGain: owned DirectInput COM proxies, restricted to opted-in wheel games. MIT.
// No ini = pure forwarding. Measurement never changes a DirectInput argument.
// The report is a conservative command-envelope bound, NOT measured physical torque.
#define DIRECTINPUT_VERSION 0x0800
#define NOMINMAX
#include <windows.h>
#include <dinput.h>
#include <algorithm>
#include <atomic>
#include <memory>
#include <mutex>
#include <unordered_map>
#include <vector>
#include <string>
#include <sstream>
#include <iomanip>
#include <cstring>
#include "GainMath.h"

extern "C" __declspec(dllexport) const char PreflightGainMarker[] = "PreflightGain-DLForge-1";
static HMODULE selfModule, systemModule;
static INIT_ONCE initOnce = INIT_ONCE_STATIC_INIT;
// Enabled modules are pinned for process lifetime. Keep live method tables and
// their lock alive through CRT/DLL teardown: DirectInput may release its objects
// after this module's C++ destructors would otherwise have freed those tables.
static auto& gate = *new std::recursive_mutex();
static bool enabled = false;
static unsigned percent = 100;
static std::wstring iniPath, reportPath, sessionId, exeName, exeHash, selectedId;
static ULONGLONG started = 0;
static unsigned long long samples = 0, activeSamples = 0, unknownSamples = 0, highSamples = 0, outputHighSamples = 0, updates = 0;
static double peak = 0, outputPeak = 0;
static unsigned typeMask = 0, deviceCount = 0;
static bool opaque = false, fault = false;
static HANDLE ownerProcess = nullptr;
static ULONGLONG lastSample = 0, activeMillis = 0;
static unsigned configuredPercent = 100;

enum class Kind { Input, Device, Effect };
struct Model {
    GUID type{};
    DWORD gain = 10000, duration = INFINITE, delay = 0, trigger = DIEB_NOTRIGGER;
    bool gainKnown = false, typeKnown = false, envelopeKnown = false, hasEnvelope = false, playing = false;
    DIENVELOPE envelope{};
    std::vector<unsigned char> data;
    ULONGLONG playAt = 0;
    DWORD loops = 1;
};
struct Hook;
struct DeviceState {
    void* object = nullptr;
    void* real = nullptr;
    void** original = nullptr;
    DWORD gain = 10000, sentGain = 10000;
    bool gainKnown = false, passthrough = false, paused = false, actuatorsOff = false, boosted = false;
    bool autoCenterKnown = false, autoCenterOff = false;
    std::vector<std::weak_ptr<Hook>> effects;
    ~DeviceState() {
        if (!real) return;
        if (gainKnown && sentGain != gain) {
            DIPROPDWORD p{}; p.diph.dwSize = sizeof p; p.diph.dwHeaderSize = sizeof p.diph; p.diph.dwHow = DIPH_DEVICE; p.dwData = gain;
            ((HRESULT(STDMETHODCALLTYPE*)(void*, REFGUID, LPCDIPROPHEADER))original[6])(real, DIPROP_FFGAIN, &p.diph);
        }
        ((ULONG(STDMETHODCALLTYPE*)(void*))original[2])(real);
    }
};
struct Hook {
    void* object = nullptr;
    void* real = nullptr;
    ULONG refs = 1;
    Kind kind = Kind::Input;
    void** original = nullptr;
    std::vector<void*> storage;
    void** table = nullptr;
    std::shared_ptr<DeviceState> device;
    Model model;
};
static auto& hooks = *new std::unordered_map<void*, std::shared_ptr<Hook>>();
static auto& devices = *new std::vector<std::weak_ptr<DeviceState>>();
static void Sample();
static std::shared_ptr<Hook> Find(void* object) {
    auto i = hooks.find(object); return i == hooks.end() ? nullptr : i->second;
}
template<class T> static T Original(const std::shared_ptr<Hook>& h, size_t index) { return (T)h->original[index]; }
static unsigned Type(REFGUID g) {
    if (g == GUID_ConstantForce) return 1;
    if (g == GUID_RampForce) return 2;
    if (g == GUID_Sine || g == GUID_Square || g == GUID_Triangle || g == GUID_SawtoothUp || g == GUID_SawtoothDown) return 4;
    if (g == GUID_Spring || g == GUID_Damper || g == GUID_Inertia || g == GUID_Friction) return 8;
    return 0;
}
static bool FullSize(LPCDIEFFECT e) { return e && e->dwSize >= offsetof(DIEFFECT, dwStartDelay); }
static void Merge(Model& m, LPCDIEFFECT e, DWORD flags) {
    if (!FullSize(e)) return;
    if (flags & DIEP_GAIN) { m.gain = e->dwGain; m.gainKnown = e->dwGain <= 10000; }
    if (flags & DIEP_DURATION) m.duration = e->dwDuration;
    if (flags & DIEP_STARTDELAY) m.delay = e->dwSize >= sizeof(DIEFFECT) ? e->dwStartDelay : 0;
    if (flags & DIEP_TRIGGERBUTTON) m.trigger = e->dwTriggerButton;
    if (flags & DIEP_ENVELOPE) {
        m.envelopeKnown = true; m.hasEnvelope = e->lpEnvelope != nullptr;
        if (m.hasEnvelope) { m.envelope = *e->lpEnvelope; m.envelopeKnown = m.envelope.dwSize >= sizeof(DIENVELOPE); }
    }
    if (flags & DIEP_TYPESPECIFICPARAMS) {
        m.data.clear(); m.typeKnown = false;
        DWORD n = e->cbTypeSpecificParams; auto t = Type(m.type);
        bool size = t == 1 ? n == sizeof(DICONSTANTFORCE) : t == 2 ? n == sizeof(DIRAMPFORCE) : t == 4 ? n == sizeof(DIPERIODIC) : t == 8 ? n >= sizeof(DICONDITION) && n <= 32 * sizeof(DICONDITION) && n % sizeof(DICONDITION) == 0 : false;
        if (size && e->lpvTypeSpecificParams) {
            auto p = (const unsigned char*)e->lpvTypeSpecificParams;
            m.data.assign(p, p + n); m.typeKnown = true;
        }
    }
}
template<class T> static T Read(const std::vector<unsigned char>& b, size_t offset = 0) { T v{}; if (b.size() >= offset + sizeof v) memcpy(&v, b.data() + offset, sizeof v); return v; }
template<class T> static void Write(std::vector<unsigned char>& b, const T& v, size_t offset = 0) { memcpy(b.data() + offset, &v, sizeof v); }
static double Bound(const Model& m, bool& known) {
    known = m.typeKnown && m.gainKnown && m.envelopeKnown && m.trigger == DIEB_NOTRIGGER;
    if (!known) return 10000;
    double v = 0;
    switch (Type(m.type)) {
    case 1: v = std::abs((double)Read<DICONSTANTFORCE>(m.data).lMagnitude); break;
    case 2: { auto p = Read<DIRAMPFORCE>(m.data); v = std::max(std::abs((double)p.lStart), std::abs((double)p.lEnd)); break; }
    case 4: { auto p = Read<DIPERIODIC>(m.data); v = p.dwMagnitude + std::abs((double)p.lOffset); break; }
    case 8:
        // Position/velocity/condition input is not measured. Use a conservative bound over its full range.
        for (size_t i = 0; i < m.data.size(); i += sizeof(DICONDITION)) {
            auto p = Read<DICONDITION>(m.data, i);
            if (std::abs((double)p.lOffset) > 10000 || p.lDeadBand < 0 || p.lDeadBand > 10000 || std::abs((double)p.lPositiveCoefficient) > 10000 || std::abs((double)p.lNegativeCoefficient) > 10000 || p.dwPositiveSaturation > 10000 || p.dwNegativeSaturation > 10000) known = false;
            v += std::max(std::min((double)p.dwPositiveSaturation, 2 * std::abs((double)p.lPositiveCoefficient)), std::min((double)p.dwNegativeSaturation, 2 * std::abs((double)p.lNegativeCoefficient)));
        }
        break;
    default: known = false; return 10000;
    }
    if (m.hasEnvelope) v = std::max(v, (double)std::max(m.envelope.dwAttackLevel, m.envelope.dwFadeLevel));
    if (v > 10000 || m.gain > 10000) known = false;
    return v * m.gain / 10000.0;
}
static double Factor(const std::shared_ptr<DeviceState>& d) { return d->passthrough || !d->autoCenterKnown || !d->autoCenterOff || opaque || fault ? 1 : std::max(1.0, std::min(2.0, percent / 100.0)); }
struct Scaled {
    DIEFFECT e{}; DIENVELOPE envelope{}; std::vector<unsigned char> data;
    Scaled(LPCDIEFFECT source, const Model& model, DWORD flags, double factor) {
        memcpy(&e, source, std::min((size_t)source->dwSize, sizeof e));
        if (factor <= 1) return;
        // Device gain first, then effect gain, then type-specific force fields.
        DWORD outGain = GainMath::LinearGain(model.gain, factor);
        double rest = GainMath::Remainder(model.gain, outGain, factor);
        if (flags & DIEP_GAIN) e.dwGain = outGain;
        if ((flags & DIEP_TYPESPECIFICPARAMS) && model.typeKnown) {
            data = model.data;
            switch (Type(model.type)) {
            case 1: { auto p = Read<DICONSTANTFORCE>(data); p.lMagnitude = GainMath::Scale(p.lMagnitude, rest); Write(data, p); break; }
            case 2: { auto p = Read<DIRAMPFORCE>(data); p.lStart = GainMath::Scale(p.lStart, rest); p.lEnd = GainMath::Scale(p.lEnd, rest); Write(data, p); break; }
            case 4: {
                auto p = Read<DIPERIODIC>(data);
                double total = p.dwMagnitude + std::abs((double)p.lOffset);
                double ratio = total ? GainMath::Scale((long)std::min(total, 10000.0), rest) / total : 1;
                p.lOffset = (LONG)std::lround(p.lOffset * ratio);
                p.dwMagnitude = (DWORD)std::min(10000L - std::abs(p.lOffset), (long)std::lround(p.dwMagnitude * ratio));
                Write(data, p); break;
            }
            case 8:
                for (size_t i = 0; i < data.size(); i += sizeof(DICONDITION)) {
                    auto p = Read<DICONDITION>(data, i);
                    p.lPositiveCoefficient = GainMath::Scale(p.lPositiveCoefficient, rest); p.lNegativeCoefficient = GainMath::Scale(p.lNegativeCoefficient, rest);
                    p.dwPositiveSaturation = (DWORD)GainMath::Scale((long)p.dwPositiveSaturation, rest); p.dwNegativeSaturation = (DWORD)GainMath::Scale((long)p.dwNegativeSaturation, rest);
                    Write(data, p, i); // Offset and dead band are deliberately unchanged.
                }
            }
            e.lpvTypeSpecificParams = data.data();
        }
        if ((flags & DIEP_ENVELOPE) && model.hasEnvelope) {
            envelope = model.envelope;
            envelope.dwAttackLevel = (DWORD)GainMath::Scale((long)envelope.dwAttackLevel, rest); envelope.dwFadeLevel = (DWORD)GainMath::Scale((long)envelope.dwFadeLevel, rest);
            e.lpEnvelope = &envelope;
        }
    }
};
using QIFn = HRESULT (STDMETHODCALLTYPE*)(void*, REFIID, void**);
using ReleaseFn = ULONG (STDMETHODCALLTYPE*)(void*);
using PropSetFn = HRESULT (STDMETHODCALLTYPE*)(void*, REFGUID, LPCDIPROPHEADER);
using PropGetFn = HRESULT (STDMETHODCALLTYPE*)(void*, REFGUID, LPDIPROPHEADER);
using SetFn = HRESULT (STDMETHODCALLTYPE*)(void*, LPCDIEFFECT, DWORD);
static void* Patch(void*, Kind, std::shared_ptr<DeviceState> = nullptr, const GUID* = nullptr);
static void Reapply(const std::shared_ptr<DeviceState>& d);
static void Opaque(const std::shared_ptr<DeviceState>& d);
static HRESULT SetDeviceGain(const std::shared_ptr<DeviceState>& d) {
    if (!d->real) return E_UNEXPECTED;
    DWORD target = GainMath::LinearGain(d->gain, Factor(d));
    if (target == d->sentGain) return DI_OK;
    DIPROPDWORD p{}; p.diph.dwSize = sizeof p; p.diph.dwHeaderSize = sizeof p.diph; p.diph.dwHow = DIPH_DEVICE; p.dwData = target;
    auto hr = ((PropSetFn)d->original[6])(d->real, DIPROP_FFGAIN, &p.diph);
    if (SUCCEEDED(hr)) d->sentGain = target;
    else { d->passthrough = true; fault = true; }
    return hr;
}
static double Residual(const std::shared_ptr<DeviceState>& d) { return GainMath::Remainder(d->gain, d->sentGain, Factor(d)); }
static void Reapply(const std::shared_ptr<DeviceState>& d) {
    if (Factor(d) <= 1 && !d->boosted) return;
    if (Factor(d) > 1) for (auto& weak : d->effects) if (auto h = weak.lock()) {
        bool known; Bound(h->model, known);
        if (!known) { Opaque(d); return; }
    }
    d->boosted = Factor(d) > 1 || d->boosted;
    SetDeviceGain(d);
    for (auto& weak : d->effects) if (auto h = weak.lock()) {
        auto& m = h->model;
        if (!m.typeKnown || !m.gainKnown || !m.envelopeKnown) continue;
        DIEFFECT e{}; e.dwSize = sizeof e; e.dwGain = m.gain; e.cbTypeSpecificParams = (DWORD)m.data.size(); e.lpvTypeSpecificParams = m.data.data(); e.lpEnvelope = m.hasEnvelope ? &m.envelope : nullptr;
        auto flags = DIEP_GAIN | DIEP_TYPESPECIFICPARAMS | DIEP_ENVELOPE;
        Scaled out(&e, m, flags, Residual(d));
        if (FAILED(Original<SetFn>(h, 6)(h->real, &out.e, flags))) { fault = true; d->passthrough = true; }
    }
}
static void Opaque(const std::shared_ptr<DeviceState>& d) {
    opaque = true;
    // Unknown/vendor-specific force data must not be amplified through a raised device gain.
    if (d) { d->passthrough = true; Reapply(d); }
    for (auto& weak : devices) if (auto other = weak.lock()) if (other != d) { other->passthrough = true; Reapply(other); }
}
static HRESULT STDMETHODCALLTYPE Query(void* object, REFIID iid, void** output) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    if (!output) return E_POINTER;
    if (iid == IID_IUnknown) { Original<ULONG(STDMETHODCALLTYPE*)(void*)>(h, 1)(h->real); ++h->refs; *output = object; return S_OK; }
    auto hr = Original<QIFn>(h, 0)(h->real, iid, output);
    if (SUCCEEDED(hr) && output && *output) {
        // A distinct COM interface may bypass this object's effect bookkeeping.
        // Keep its identity and forwarding intact, but invalidate amplification.
        if (*output != h->real) { Opaque(h->device); return hr; }
        *output = object; ++h->refs;
    }
    return hr;
}
static ULONG STDMETHODCALLTYPE Release(void* object) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return 0;
    auto realRemaining = Original<ReleaseFn>(h, 2)(h->real);
    auto remaining = --h->refs;
    if (!remaining && realRemaining && h->kind == Kind::Effect && h->model.playing) Opaque(h->device);
    if (!remaining) { hooks.erase(object); h->model.playing = false; delete (void***)object; }
    return remaining;
}
static ULONG STDMETHODCALLTYPE AddRef(void* object) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return 0;
    Original<ReleaseFn>(h, 1)(h->real); return ++h->refs;
}
template<int index, typename... A> static HRESULT STDMETHODCALLTYPE Forward(void* object, A... args) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    if ((h->kind == Kind::Device && index == 23) || (h->kind == Kind::Input && (index == 9 || index == 10)) || (h->kind == Kind::Effect && index == 3)) Opaque(h->device);
    return Original<HRESULT(STDMETHODCALLTYPE*)(void*, A...)>(h, index)(h->real, args...);
}
static HRESULT STDMETHODCALLTYPE GetProp(void* object, REFGUID prop, LPDIPROPHEADER p) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    auto hr = Original<PropGetFn>(h, 5)(h->real, prop, p);
    if (SUCCEEDED(hr) && &prop == &DIPROP_FFGAIN && p && p->dwSize >= sizeof(DIPROPDWORD) && h->device->gainKnown) ((DIPROPDWORD*)p)->dwData = h->device->gain;
    return hr;
}
static HRESULT STDMETHODCALLTYPE SetProp(void* object, REFGUID prop, LPCDIPROPHEADER p) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    Sample();
    if (&prop == &DIPROP_AUTOCENTER && p && p->dwSize == sizeof(DIPROPDWORD)) {
        auto hr = Original<PropSetFn>(h, 6)(h->real, prop, p);
        if (SUCCEEDED(hr)) { h->device->autoCenterKnown = true; h->device->autoCenterOff = ((const DIPROPDWORD*)p)->dwData == DIPROPAUTOCENTER_OFF; Reapply(h->device); }
        return hr;
    }
    if (&prop != &DIPROP_FFGAIN || !p || p->dwSize != sizeof(DIPROPDWORD) || p->dwHow != DIPH_DEVICE) return Original<PropSetFn>(h, 6)(h->real, prop, p);
    auto d = h->device; auto out = *(const DIPROPDWORD*)p;
    if (out.dwData > 10000) return Original<PropSetFn>(h, 6)(h->real, prop, p);
    DWORD requested = out.dwData; out.dwData = GainMath::LinearGain(requested, Factor(d));
    auto hr = Original<PropSetFn>(h, 6)(h->real, prop, &out.diph);
    if (SUCCEEDED(hr)) { d->gain = requested; d->sentGain = out.dwData; d->gainKnown = true; ++updates; Reapply(d); Sample(); }
    return hr;
}
static HRESULT STDMETHODCALLTYPE SetParameters(void* object, LPCDIEFFECT p, DWORD flags) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    auto original = Original<SetFn>(h, 6);
    Sample();
    if (!FullSize(p)) return original(h->real, p, flags);
    Model next = h->model; Merge(next, p, flags);
    bool known; Bound(next, known);
    if (!known && Factor(h->device) > 1) Opaque(h->device);
    SetDeviceGain(h->device);
    if (Factor(h->device) > 1) h->device->boosted = true;
    DWORD sendFlags = flags;
    DIEFFECT full{}; memcpy(&full, p, std::min((size_t)p->dwSize, sizeof full));
    // A gain-only change can consume headroom previously supplied by magnitude: resend both coherently.
    if (Factor(h->device) > 1 && known) {
        sendFlags |= DIEP_GAIN | DIEP_TYPESPECIFICPARAMS | DIEP_ENVELOPE;
        full.dwGain = next.gain; full.cbTypeSpecificParams = (DWORD)next.data.size(); full.lpvTypeSpecificParams = next.data.data(); full.lpEnvelope = next.hasEnvelope ? &next.envelope : nullptr;
    }
    Scaled out(&full, next, sendFlags, Residual(h->device));
    auto hr = original(h->real, &out.e, sendFlags);
    if (SUCCEEDED(hr)) {
        if (flags & DIEP_START) { next.playing = true; next.playAt = GetTickCount64(); next.loops = 1; }
        h->model = std::move(next); ++updates; Sample();
    }
    return hr;
}
static HRESULT STDMETHODCALLTYPE GetParameters(void* object, LPDIEFFECT p, DWORD flags) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    using F = HRESULT(STDMETHODCALLTYPE*)(void*, LPDIEFFECT, DWORD);
    DWORD capacity = FullSize(p) ? p->cbTypeSpecificParams : 0;
    auto hr = Original<F>(h, 5)(h->real, p, flags);
    if (SUCCEEDED(hr) && FullSize(p)) {
        auto& m = h->model;
        if ((flags & DIEP_GAIN) && m.gainKnown) p->dwGain = m.gain;
        if ((flags & DIEP_TYPESPECIFICPARAMS) && m.typeKnown && p->lpvTypeSpecificParams && capacity >= m.data.size()) { memcpy(p->lpvTypeSpecificParams, m.data.data(), m.data.size()); p->cbTypeSpecificParams = (DWORD)m.data.size(); }
        if ((flags & DIEP_ENVELOPE) && m.hasEnvelope && p->lpEnvelope && m.envelopeKnown) *p->lpEnvelope = m.envelope;
    }
    return hr;
}
static HRESULT STDMETHODCALLTYPE Start(void* object, DWORD loops, DWORD flags) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    bool known; Bound(h->model, known); if (!known && Factor(h->device) > 1) Opaque(h->device);
    using F = HRESULT(STDMETHODCALLTYPE*)(void*, DWORD, DWORD);
    auto hr = Original<F>(h, 7)(h->real, loops, flags);
    if (SUCCEEDED(hr)) {
        if (flags & DIES_SOLO) for (auto& weak : h->device->effects) if (auto fx = weak.lock()) fx->model.playing = false;
        h->model.playing = true; h->model.playAt = GetTickCount64(); h->model.loops = loops; ++updates; Sample();
    }
    return hr;
}
template<int index> static HRESULT STDMETHODCALLTYPE StopEffect(void* object) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    Sample();
    using F = HRESULT(STDMETHODCALLTYPE*)(void*); auto hr = Original<F>(h, index)(h->real);
    if (SUCCEEDED(hr)) h->model.playing = false;
    return hr;
}
static HRESULT STDMETHODCALLTYPE Command(void* object, DWORD command) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    Sample();
    using F = HRESULT(STDMETHODCALLTYPE*)(void*, DWORD); auto hr = Original<F>(h, 22)(h->real, command);
    if (SUCCEEDED(hr)) {
        auto d = h->device;
        if (command == DISFFC_STOPALL || command == DISFFC_RESET) for (auto& weak : d->effects) if (auto fx = weak.lock()) fx->model.playing = false;
        if (command == DISFFC_RESET) { d->gain = d->sentGain = 10000; d->gainKnown = false; d->passthrough = true; }
        if (command == DISFFC_PAUSE) d->paused = true;
        if (command == DISFFC_CONTINUE) d->paused = false;
        if (command == DISFFC_SETACTUATORSOFF) d->actuatorsOff = true;
        if (command == DISFFC_SETACTUATORSON) d->actuatorsOff = false;
    }
    return hr;
}
template<int index> static HRESULT STDMETHODCALLTYPE EffectEscape(void* object, LPDIEFFESCAPE value) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    Opaque(h->device); using F = HRESULT(STDMETHODCALLTYPE*)(void*, LPDIEFFESCAPE); return Original<F>(h, index)(h->real, value);
}
static HRESULT STDMETHODCALLTYPE CreateEffect(void* object, REFGUID type, LPCDIEFFECT p, LPDIRECTINPUTEFFECT* effect, LPUNKNOWN outer) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    using F = HRESULT(STDMETHODCALLTYPE*)(void*, REFGUID, LPCDIEFFECT, LPDIRECTINPUTEFFECT*, LPUNKNOWN);
    auto original = Original<F>(h, 18);
    if (outer) Opaque(h->device);
    Model model; model.type = type; Merge(model, p, DIEP_ALLPARAMS);
    bool known; Bound(model, known);
    if (!Type(type)) Opaque(h->device);
    if (!known && Factor(h->device) > 1) Opaque(h->device);
    SetDeviceGain(h->device);
    if (Factor(h->device) > 1) h->device->boosted = true;
    HRESULT hr;
    if (FullSize(p)) { Scaled out(p, model, DIEP_ALLPARAMS, Residual(h->device)); hr = original(h->real, type, &out.e, effect, outer); }
    else hr = original(h->real, type, p, effect, outer);
    if (SUCCEEDED(hr) && effect && *effect && !outer) {
        *effect = (LPDIRECTINPUTEFFECT)Patch(*effect, Kind::Effect, h->device, &type);
        auto fx = Find(*effect); if (fx) fx->model = std::move(model);
        typeMask |= Type(type); ++updates;
    }
    return hr;
}
static HRESULT STDMETHODCALLTYPE CreateDevice(void* object, REFGUID id, void** device, LPUNKNOWN outer) {
    std::lock_guard<std::recursive_mutex> lock(gate); auto h = Find(object); if (!h) return E_UNEXPECTED;
    using F = HRESULT(STDMETHODCALLTYPE*)(void*, REFGUID, void**, LPUNKNOWN);
    auto hr = Original<F>(h, 3)(h->real, id, device, outer);
    if (SUCCEEDED(hr) && device && *device && !outer) {
        void** table = *(void***)*device;
        using Caps = HRESULT(STDMETHODCALLTYPE*)(void*, LPDIDEVCAPS);
        using Info = HRESULT(STDMETHODCALLTYPE*)(void*, LPVOID);
        DIDEVCAPS caps{}; caps.dwSize = sizeof caps;
        // A/W device info have different string widths, but GUID fields share their offsets.
        struct Prefix { DWORD size; GUID instance, product; DWORD type; };
        unsigned char info[sizeof(DIDEVICEINSTANCEW)]{}; *(DWORD*)info = sizeof(DIDEVICEINSTANCEW);
        auto getInfo = (Info)table[15];
        HRESULT infoHr = getInfo(*device, info);
        if (FAILED(infoHr)) { memset(info, 0, sizeof info); *(DWORD*)info = sizeof(DIDEVICEINSTANCEA); infoHr = getInfo(*device, info); }
        auto prefix = (Prefix*)info;
        wchar_t vidpid[16]{}; swprintf_s(vidpid, L"%04X:%04X", LOWORD(prefix->product.Data1), HIWORD(prefix->product.Data1));
        if (SUCCEEDED(infoHr) && SUCCEEDED(((Caps)table[3])(*device, &caps)) && (caps.dwFlags & DIDC_FORCEFEEDBACK) && selectedId == vidpid) {
            auto d = std::make_shared<DeviceState>(); d->object = *device;
            DIPROPDWORD p{}; p.diph.dwSize = sizeof p; p.diph.dwHeaderSize = sizeof p.diph; p.diph.dwHow = DIPH_DEVICE;
            if (SUCCEEDED(((PropGetFn)table[5])(*device, DIPROP_FFGAIN, &p.diph)) && p.dwData <= 10000) { d->gain = d->sentGain = p.dwData; d->gainKnown = true; }
            else d->passthrough = true;
            if (SUCCEEDED(((PropGetFn)table[5])(*device, DIPROP_AUTOCENTER, &p.diph))) { d->autoCenterKnown = true; d->autoCenterOff = p.dwData == DIPROPAUTOCENTER_OFF; }
            *device = Patch(*device, Kind::Device, d); d->object = *device; devices.push_back(d); ++deviceCount;
            if (deviceCount > 1) Opaque(d);
        }
    }
    return hr;
}
static void* Patch(void* object, Kind kind, std::shared_ptr<DeviceState> device, const GUID* type) {
    if (!object || Find(object)) return object;
    auto h = std::make_shared<Hook>(); h->real = object; h->kind = kind; h->device = device;
    h->original = *(void***)object;
    if (kind == Kind::Device && device && !device->real) {
        device->real = object; device->original = h->original;
        ((ReleaseFn)h->original[1])(object); // Keep the device alive while its effects outlive the app's device interface.
    }
    const size_t count = kind == Kind::Input ? 11 : kind == Kind::Device ? 32 : 13;
    // Own COM proxy; leave every Windows/driver object's method table untouched.
    // All forwarding thunks translate proxy this -> the real COM interface.
    h->storage.resize(count); h->table = h->storage.data();
    auto proxy = new void**(h->table); h->object = proxy;
    h->table[0] = (void*)&Query; h->table[1] = (void*)&AddRef; h->table[2] = (void*)&Release;
    if (kind == Kind::Input) {
        h->table[3] = (void*)&CreateDevice;
        h->table[4] = (void*)&Forward<4, DWORD, LPDIENUMDEVICESCALLBACKW, LPVOID, DWORD>;
        h->table[5] = (void*)&Forward<5, REFGUID>;
        h->table[6] = (void*)&Forward<6, HWND, DWORD>;
        h->table[7] = (void*)&Forward<7, HINSTANCE, DWORD>;
        h->table[8] = (void*)&Forward<8, REFGUID, LPCWSTR, LPGUID>;
        h->table[9] = (void*)&Forward<9, LPCWSTR, LPDIACTIONFORMATW, LPDIENUMDEVICESBYSEMANTICSCBW, LPVOID, DWORD>;
        h->table[10] = (void*)&Forward<10, LPDICONFIGUREDEVICESCALLBACK, LPDICONFIGUREDEVICESPARAMSW, DWORD, LPVOID>;
    }
    if (kind == Kind::Device) { h->table[5] = (void*)(PropGetFn)&GetProp; h->table[6] = (void*)(PropSetFn)&SetProp; h->table[18] = (void*)&CreateEffect; h->table[22] = (void*)&Command; h->table[24] = (void*)&EffectEscape<24>; }
    if (kind == Kind::Device) {
        h->table[3] = (void*)&Forward<3, LPDIDEVCAPS>;
        h->table[4] = (void*)&Forward<4, LPDIENUMDEVICEOBJECTSCALLBACKW, LPVOID, DWORD>;
        h->table[7] = (void*)&Forward<7>; h->table[8] = (void*)&Forward<8>;
        h->table[9] = (void*)&Forward<9, DWORD, LPVOID>;
        h->table[10] = (void*)&Forward<10, DWORD, LPDIDEVICEOBJECTDATA, LPDWORD, DWORD>;
        h->table[11] = (void*)&Forward<11, LPCDIDATAFORMAT>;
        h->table[12] = (void*)&Forward<12, HANDLE>;
        h->table[13] = (void*)&Forward<13, HWND, DWORD>;
        h->table[14] = (void*)&Forward<14, LPDIDEVICEOBJECTINSTANCEW, DWORD, DWORD>;
        h->table[15] = (void*)&Forward<15, LPDIDEVICEINSTANCEW>;
        h->table[16] = (void*)&Forward<16, HWND, DWORD>;
        h->table[17] = (void*)&Forward<17, HINSTANCE, DWORD, REFGUID>;
        h->table[19] = (void*)&Forward<19, LPDIENUMEFFECTSCALLBACKW, LPVOID, DWORD>;
        h->table[20] = (void*)&Forward<20, LPDIEFFECTINFOW, REFGUID>;
        h->table[21] = (void*)&Forward<21, LPDWORD>;
        h->table[23] = (void*)&Forward<23, LPDIENUMCREATEDEFFECTOBJECTSCALLBACK, LPVOID, DWORD>;
        h->table[25] = (void*)&Forward<25>;
        h->table[26] = (void*)&Forward<26, DWORD, LPCDIDEVICEOBJECTDATA, LPDWORD, DWORD>;
        h->table[27] = (void*)&Forward<27, LPCWSTR, LPDIENUMEFFECTSINFILECALLBACK, LPVOID, DWORD>;
        h->table[28] = (void*)&Forward<28, LPCWSTR, DWORD, LPDIFILEEFFECT, DWORD>;
        h->table[29] = (void*)&Forward<29, LPDIACTIONFORMATW, LPCWSTR, DWORD>;
        h->table[30] = (void*)&Forward<30, LPDIACTIONFORMATW, LPCWSTR, DWORD>;
        h->table[31] = (void*)&Forward<31, LPDIDEVICEIMAGEINFOHEADERW>;
    }
    if (kind == Kind::Effect) {
        if (!device) { delete proxy; return object; }
        if (type) h->model.type = *type;
        h->table[5] = (void*)&GetParameters; h->table[6] = (void*)&SetParameters; h->table[7] = (void*)&Start;
        h->table[8] = (void*)&StopEffect<8>; h->table[11] = (void*)&StopEffect<11>; h->table[12] = (void*)&EffectEscape<12>;
        h->table[3] = (void*)&Forward<3, HINSTANCE, DWORD, REFGUID>;
        h->table[4] = (void*)&Forward<4, LPGUID>; h->table[9] = (void*)&Forward<9, LPDWORD>; h->table[10] = (void*)&Forward<10>;
        device->effects.push_back(h);
    }
    hooks[proxy] = h; return proxy;
}
static void Sample() {
    double original = 0, output = 0; bool active = false, known = !opaque && !fault;
    ULONGLONG now = GetTickCount64();
    auto elapsed = lastSample ? std::min<ULONGLONG>(now - lastSample, 100) : 0; lastSample = now;
    for (auto& pair : hooks) {
        auto h = pair.second; if (h->kind != Kind::Effect) continue;
        auto& m = h->model; auto d = h->device;
        if (m.playing && m.duration != INFINITE && m.loops != INFINITE && now - m.playAt > ((double)m.duration * m.loops + m.delay) / 1000) m.playing = false;
        if (!m.playing || d->paused || d->actuatorsOff) continue;
        active = true;
        bool k; double v = Bound(m, k); known = known && k && d->gainKnown && d->autoCenterKnown && d->autoCenterOff;
        original += v * d->gain / 10000.0;
        if (Factor(d) <= 1) output += v * d->sentGain / 10000.0;
        else {
            DIEFFECT e{}; e.dwSize = sizeof e; e.dwGain = m.gain; e.cbTypeSpecificParams = (DWORD)m.data.size(); e.lpvTypeSpecificParams = m.data.data(); e.lpEnvelope = m.hasEnvelope ? &m.envelope : nullptr;
            Scaled scaled(&e, m, DIEP_GAIN | DIEP_TYPESPECIFICPARAMS | DIEP_ENVELOPE, Residual(d));
            Model sent = m; Merge(sent, &scaled.e, DIEP_GAIN | DIEP_TYPESPECIFICPARAMS | DIEP_ENVELOPE);
            output += Bound(sent, k) * d->sentGain / 10000.0;
        }
    }
    ++samples;
    if (!active) return;
    ++activeSamples; activeMillis += elapsed; if (!known) ++unknownSamples;
    original /= 10000; output /= 10000;
    peak = std::max(peak, original); outputPeak = std::max(outputPeak, output);
    if (original >= .95) ++highSamples; if (output >= .95) ++outputHighSamples;
}
static std::string Ascii(const std::wstring& s) { std::string result; for (auto c : s) result.push_back(static_cast<char>(c)); return result; }
static void Report() {
    std::ostringstream s; s.imbue(std::locale::classic()); s << std::setprecision(8);
    s << "{\"Schema\":1,\"Source\":\"PreflightGain-DLForge-1\",\"Session\":\"" << Ascii(sessionId) << "\",\"Exe\":\"" << Ascii(exeName) << "\",\"ExeHash\":\"" << Ascii(exeHash)
      << "\",\"Wheel\":\"" << Ascii(selectedId) << "\",\"AppliedPercent\":" << configuredPercent << ",\"Seconds\":" << (GetTickCount64() - started) / 1000.0
      << ",\"Samples\":" << samples << ",\"ActiveSamples\":" << activeSamples << ",\"ActiveSeconds\":" << activeMillis / 1000.0 << ",\"UnknownSamples\":" << unknownSamples
      << ",\"HighSamples\":" << highSamples << ",\"OutputHighSamples\":" << outputHighSamples << ",\"Peak\":" << peak << ",\"OutputPeak\":" << outputPeak << ",\"Updates\":" << updates
      << ",\"Devices\":" << deviceCount << ",\"Types\":" << typeMask << ",\"Opaque\":" << (opaque ? "true" : "false") << ",\"Fault\":" << (fault ? "true" : "false") << "}";
    auto text = s.str(); auto temp = reportPath + L".tmp";
    HANDLE f = CreateFileW(temp.c_str(), GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (f != INVALID_HANDLE_VALUE) { DWORD written; WriteFile(f, text.data(), (DWORD)text.size(), &written, nullptr); CloseHandle(f); MoveFileExW(temp.c_str(), reportPath.c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH); }
}
static void CheckOwner() {
    if (percent > 100 && ((!ownerProcess || WaitForSingleObject(ownerProcess, 0) != WAIT_TIMEOUT) || GetFileAttributesW(iniPath.c_str()) == INVALID_FILE_ATTRIBUTES)) {
        percent = 100;
        for (auto& weak : devices) if (auto d = weak.lock()) Reapply(d);
    }
}
static DWORD WINAPI Monitor(LPVOID) {
    ULONGLONG reported = 0;
    for (;;) {
        Sleep(50); std::lock_guard<std::recursive_mutex> lock(gate);
        // Closing/crashing Preflight or removing its session ini restores game values.
        CheckOwner();
        Sample(); if (GetTickCount64() - reported >= 1000) { Report(); reported = GetTickCount64(); }
    }
}
static std::wstring ReadIni(const wchar_t* key) { wchar_t value[4096]{}; GetPrivateProfileStringW(L"PreflightGain", key, L"", value, 4096, iniPath.c_str()); return value; }
static BOOL CALLBACK Init(PINIT_ONCE, PVOID, PVOID*) {
    wchar_t system[MAX_PATH]{}; GetSystemDirectoryW(system, MAX_PATH);
    systemModule = LoadLibraryW((std::wstring(system) + L"\\dinput8.dll").c_str());
    wchar_t location[32768]{}; GetModuleFileNameW(selfModule, location, 32768);
    std::wstring folder(location); auto cut = folder.find_last_of(L"\\/"); folder = folder.substr(0, cut + 1); iniPath = folder + L"preflight-gain.ini";
    wchar_t process[32768]{}; GetModuleFileNameW(nullptr, process, 32768); std::wstring file(process); file = file.substr(file.find_last_of(L"\\/") + 1);
    exeName = ReadIni(L"exe"); reportPath = ReadIni(L"report"); sessionId = ReadIni(L"session"); exeHash = ReadIni(L"exe-hash"); selectedId = ReadIni(L"wheel");
    bool allowed = false; for (auto name : { L"SnowRunner.exe", L"RoadCraft.exe", L"eurotrucks2.exe", L"amtrucks.exe", L"acs.exe" }) if (_wcsicmp(file.c_str(), name) == 0) allowed = true;
    bool hex = sessionId.size() == 32 && exeHash.size() == 64 && selectedId.size() == 9;
    for (wchar_t c : sessionId + exeHash) if (!iswxdigit(c)) hex = false;
    if (selectedId.size() == 9) for (size_t i = 0; i < 9; ++i) if (i == 4 ? selectedId[i] != L':' : !iswxdigit(selectedId[i])) hex = false;
    if (allowed && hex && _wcsicmp(file.c_str(), exeName.c_str()) == 0 && !reportPath.empty() && GetFileAttributesW(iniPath.c_str()) != INVALID_FILE_ATTRIBUTES) {
        percent = GetPrivateProfileIntW(L"PreflightGain", L"percent", 100, iniPath.c_str()); percent = std::max(100u, std::min(200u, percent));
        configuredPercent = percent;
        DWORD owner = GetPrivateProfileIntW(L"PreflightGain", L"owner", 0, iniPath.c_str());
        if (owner) ownerProcess = OpenProcess(SYNCHRONIZE, FALSE, owner);
        if (!ownerProcess || WaitForSingleObject(ownerProcess, 0) != WAIT_TIMEOUT) percent = 100;
        enabled = true; started = GetTickCount64();
        HMODULE pinned; GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN, (LPCWSTR)&Init, &pinned);
        HANDLE worker = CreateThread(nullptr, 0, Monitor, nullptr, 0, nullptr); if (worker) CloseHandle(worker); else { enabled = false; fault = true; }
    }
    return TRUE;
}
template<class T> static T System(const char* name) { InitOnceExecuteOnce(&initOnce, Init, nullptr, nullptr); return systemModule ? (T)GetProcAddress(systemModule, name) : nullptr; }
extern "C" HRESULT WINAPI DirectInput8Create(HINSTANCE instance, DWORD version, REFIID iid, LPVOID* out, LPUNKNOWN outer) {
    using F = HRESULT(WINAPI*)(HINSTANCE, DWORD, REFIID, LPVOID*, LPUNKNOWN);
    auto f = System<F>("DirectInput8Create"); if (!f) return E_FAIL;
    auto hr = f(instance, version, iid, out, outer);
    if (enabled && SUCCEEDED(hr) && (outer || (iid != IID_IDirectInput8A && iid != IID_IDirectInput8W))) { std::lock_guard<std::recursive_mutex> lock(gate); Opaque(nullptr); }
    if (enabled && SUCCEEDED(hr) && out && *out && !outer && (iid == IID_IDirectInput8A || iid == IID_IDirectInput8W)) { std::lock_guard<std::recursive_mutex> lock(gate); *out = Patch(*out, Kind::Input); }
    return hr;
}
extern "C" HRESULT WINAPI DllCanUnloadNow() { using F = HRESULT(WINAPI*)(); auto f = System<F>("DllCanUnloadNow"); return enabled ? S_FALSE : f ? f() : S_FALSE; }
extern "C" HRESULT WINAPI DllGetClassObject(REFCLSID cls, REFIID iid, LPVOID* out) { using F = HRESULT(WINAPI*)(REFCLSID, REFIID, LPVOID*); auto f = System<F>("DllGetClassObject"); if (enabled) { std::lock_guard<std::recursive_mutex> lock(gate); Opaque(nullptr); } return f ? f(cls, iid, out) : E_FAIL; }
extern "C" HRESULT WINAPI DllRegisterServer() { using F = HRESULT(WINAPI*)(); auto f = System<F>("DllRegisterServer"); return f ? f() : E_FAIL; }
extern "C" HRESULT WINAPI DllUnregisterServer() { using F = HRESULT(WINAPI*)(); auto f = System<F>("DllUnregisterServer"); return f ? f() : E_FAIL; }
extern "C" LPCDIDATAFORMAT WINAPI GetdfDIJoystick() { using F = LPCDIDATAFORMAT(WINAPI*)(); auto f = System<F>("GetdfDIJoystick"); return f ? f() : nullptr; }
#ifndef PREFLIGHT_GAIN_TEST
BOOL WINAPI DllMain(HINSTANCE module, DWORD reason, LPVOID) { if (reason == DLL_PROCESS_ATTACH) { selfModule = module; DisableThreadLibraryCalls(module); } return TRUE; }
#endif
