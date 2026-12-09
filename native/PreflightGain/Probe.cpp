// Test host only. Its allowlisted file name exercises DLL/session/report plumbing without a game or wheel.
#define DIRECTINPUT_VERSION 0x0800
#include <windows.h>
#include <dinput.h>
#include <iostream>
#include <dbghelp.h>
static LONG WINAPI Crash(EXCEPTION_POINTERS* e) {
    auto address = (DWORD64)e->ExceptionRecord->ExceptionAddress;
    HMODULE module = nullptr; GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)address, &module);
    wchar_t file[32768]{}; GetModuleFileNameW(module, file, 32768);
    std::wcerr << L"Probe crash in " << file << L" offset 0x" << std::hex << (address - (DWORD64)module) << L" code " << e->ExceptionRecord->ExceptionCode << L"\n";
    std::cerr << "access " << e->ExceptionRecord->ExceptionInformation[0] << " at " << std::hex << e->ExceptionRecord->ExceptionInformation[1] << " rcx=" << e->ContextRecord->Rcx << " rax=" << e->ContextRecord->Rax << " rdx=" << e->ContextRecord->Rdx << "\n";
    SymInitialize(GetCurrentProcess(), nullptr, TRUE);
    unsigned char storage[sizeof(SYMBOL_INFO) + 1024]{}; auto symbol = (SYMBOL_INFO*)storage; symbol->SizeOfStruct = sizeof(SYMBOL_INFO); symbol->MaxNameLen = 1024;
    DWORD64 displacement = 0; if (SymFromAddr(GetCurrentProcess(), address, &displacement, symbol)) std::cerr << symbol->Name << " + " << displacement << "\n";
    IMAGEHLP_LINE64 line{}; line.SizeOfStruct = sizeof line; DWORD delta = 0;
    if (SymGetLineFromAddr64(GetCurrentProcess(), address, &delta, &line)) std::cerr << line.FileName << ":" << std::dec << line.LineNumber << "\n";
    return EXCEPTION_EXECUTE_HANDLER;
}
int main() {
    SetUnhandledExceptionFilter(Crash);
    std::cerr << "Probe loading DLL\n"; auto proxy = LoadLibraryW(L"PreflightGain.dll"); if (!proxy) return 1;
    using F = HRESULT(WINAPI*)(HINSTANCE, DWORD, REFIID, void**, LPUNKNOWN);
    auto create = (F)GetProcAddress(proxy, "DirectInput8Create"); if (!create) return 2;
    LPDIRECTINPUT8W input = nullptr;
    std::cerr << "Probe creating input\n"; if (FAILED(create(GetModuleHandleW(nullptr), DIRECTINPUT_VERSION, IID_IDirectInput8W, (void**)&input, nullptr)) || !input) return 3;
    void* identity = nullptr;
    if (FAILED(input->QueryInterface(IID_IUnknown, &identity)) || identity != input) return 4;
    ((IUnknown*)identity)->Release(); input->AddRef(); input->Release();
    if (input->GetDeviceStatus(GUID_SysKeyboard) == E_UNEXPECTED) return 5;
    LPDIRECTINPUTDEVICE8W keyboard = nullptr;
    if (FAILED(input->CreateDevice(GUID_SysKeyboard, &keyboard, nullptr))) return 6;
    DIDEVCAPS caps{}; caps.dwSize = sizeof caps; if (FAILED(keyboard->GetCapabilities(&caps))) return 7;
    keyboard->Release();
    LPDIRECTINPUT8A ansi = nullptr;
    if (FAILED(create(GetModuleHandleW(nullptr), DIRECTINPUT_VERSION, IID_IDirectInput8A, (void**)&ansi, nullptr)) || !ansi) return 8;
    if (ansi->GetDeviceStatus(GUID_SysKeyboard) == E_UNEXPECTED) return 9;
    ansi->Release();
    Sleep(1300); input->Release(); std::cout << "PASS opted-in A/W factory, identity, AddRef/Release, status and non-FFB device forwarding; no forces created\n"; return 0;
}
