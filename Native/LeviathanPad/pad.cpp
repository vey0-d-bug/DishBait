// LeviathanPad.dll: what Unity's Input System can't do with a DualSense on Windows. Fine haptics and triggers over USB, rumble over Bluetooth (Unity's own
// doesn't work there), and, only when asked, haptics and triggers over Bluetooth. Reading buttons and sticks stays with Unity.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define INITGUID
#include <windows.h>
#include <initguid.h>
#include <setupapi.h>
extern "C" {
#include <hidsdi.h>
#include <hidpi.h>
}
#include <devpkey.h>
#include <cfgmgr32.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <mmreg.h>
#include <ksmedia.h>
#include <avrt.h>
#include <vector>
#include "reports.h"

namespace {
// Missing from the MinGW headers: which box a sound output sits in.
const PROPERTYKEY kContainer = {{0x8c7ed206, 0x3f8a, 0x4827, {0xb3, 0xab, 0xae, 0x9e, 0x1f, 0xae, 0xfc, 0x6c}}, 2};
const GUID kFloat = {0x00000003, 0x0000, 0x0010, {0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71}};

struct Status { int32_t size, connected /*0 none 1 usb 2 bluetooth*/, haptics /*0 off 1 fine by usb 2 sound output has fewer than 4 channels 3 no sound output found 4 fine by bluetooth 5 sound output refused*/, edge; uint32_t sent, failed, starved; int32_t waiting; };

SRWLOCK lock = SRWLOCK_INIT; pad::State want; bool dirty = true, experimental = false, haptics = true; GUID container{}; Status now{};
pad::Ring ring; HANDLE quit = nullptr, threads[2]{}; bool running = false;
struct Guard { Guard() { AcquireSRWLockExclusive(&lock); } ~Guard() { ReleaseSRWLockExclusive(&lock); } };

struct Hid { HANDLE h = INVALID_HANDLE_VALUE; bool bt = false, edge = false; size_t size = 0; GUID box{}; };

bool find(Hid& out) {
    GUID id; HidD_GetHidGuid(&id); HDEVINFO set = SetupDiGetClassDevsW(&id, nullptr, nullptr, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE); if (set == INVALID_HANDLE_VALUE) return false;
    SP_DEVICE_INTERFACE_DATA i{}; i.cbSize = sizeof i; bool found = false;
    for (DWORD k = 0; !found && SetupDiEnumDeviceInterfaces(set, nullptr, &id, k, &i); k++) {
        DWORD need = 0; SetupDiGetDeviceInterfaceDetailW(set, &i, nullptr, 0, &need, nullptr); if (!need) continue; std::vector<BYTE> buf(need); auto* d = reinterpret_cast<SP_DEVICE_INTERFACE_DETAIL_DATA_W*>(buf.data()); d->cbSize = sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W);
        SP_DEVINFO_DATA info{}; info.cbSize = sizeof info; if (!SetupDiGetDeviceInterfaceDetailW(set, &i, d, need, nullptr, &info)) continue;
        HANDLE h = CreateFileW(d->DevicePath, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, nullptr); if (h == INVALID_HANDLE_VALUE) continue;
        HIDD_ATTRIBUTES a{}; a.Size = sizeof a; PHIDP_PREPARSED_DATA pre = nullptr; HIDP_CAPS caps{};
        if (HidD_GetAttributes(h, &a) && a.VendorID == 0x054C && (a.ProductID == 0x0CE6 || a.ProductID == 0x0DF2) && HidD_GetPreparsedData(h, &pre)) {
            bool ok = HidP_GetCaps(pre, &caps) == HIDP_STATUS_SUCCESS; HidD_FreePreparsedData(pre);
            if (ok && caps.OutputReportByteLength >= pad::kUsbReport) {
                DEVPROPTYPE type; DWORD got = 0; SetupDiGetDevicePropertyW(set, &info, &DEVPKEY_Device_ContainerId, &type, reinterpret_cast<BYTE*>(&out.box), sizeof(GUID), &got, 0);
                out.h = h; out.bt = caps.OutputReportByteLength > 64; out.edge = a.ProductID == 0x0DF2; out.size = caps.OutputReportByteLength; found = true; continue;
            }
        }
        CloseHandle(h);
    }
    SetupDiDestroyDeviceInfoList(set); return found;
}

bool send(const Hid& d, HANDLE ev, uint8_t* r, size_t n) {
    // Windows wants a full-length message whatever its number.
    std::vector<uint8_t> full(n < d.size ? d.size : n); memcpy(full.data(), r, n); OVERLAPPED o{}; o.hEvent = ev; ResetEvent(ev); DWORD done = 0;
    if (!WriteFile(d.h, full.data(), (DWORD)full.size(), nullptr, &o)) { if (GetLastError() != ERROR_IO_PENDING) return false; if (WaitForSingleObject(ev, 100) != WAIT_OBJECT_0) { CancelIoEx(d.h, &o); GetOverlappedResult(d.h, &o, &done, TRUE); return false; } }
    return GetOverlappedResult(d.h, &o, &done, FALSE) != 0;
}

bool send_state(const Hid& d, HANDLE ev, const pad::State& s, uint8_t& seq) {
    if (d.bt) { uint8_t r[pad::kBtReport]; pad::bluetooth(r, s, seq); seq = (seq + 1) & 15; return send(d, ev, r, sizeof r); }
    uint8_t r[pad::kUsbReport]; pad::usb(r, sizeof r, s); return send(d, ev, r, sizeof r);
}

DWORD WINAPI hid_thread(void*) {
    Hid d; HANDLE ev = CreateEventW(nullptr, TRUE, FALSE, nullptr); LARGE_INTEGER f, t; QueryPerformanceFrequency(&f); auto clock = [&] { QueryPerformanceCounter(&t); return (double)t.QuadPart / f.QuadPart; };
    HANDLE timer = CreateWaitableTimerExW(nullptr, nullptr, 0x2 /* high resolution, Windows 10 1803 */, TIMER_ALL_ACCESS); if (!timer) timer = CreateWaitableTimerW(nullptr, FALSE, nullptr);
    double look = 0, next = 0, sent = 0; uint8_t seq = 0, seqH = 0, counter = 0; int quiet = 0, bad = 0; pad::Decimator down; pad::State last;
    auto drop = [&] { if (d.h != INVALID_HANDLE_VALUE) CloseHandle(d.h); d = Hid{}; bad = 0; Guard g; now.connected = 0; now.edge = 0; container = GUID{}; };
    while (WaitForSingleObject(quit, 0) != WAIT_OBJECT_0) {
        double at = clock();
        if (d.h == INVALID_HANDLE_VALUE) {
            if (at >= look) { look = at + 1.5; if (find(d)) { Guard g; now.connected = d.bt ? 2 : 1; now.edge = d.edge; container = d.box; dirty = true; next = at; quiet = 99; } }
            if (d.h == INVALID_HANDLE_VALUE) { WaitForSingleObject(quit, 100); continue; }
        }
        pad::State s; bool go, fine; { Guard g; s = want; go = dirty; dirty = false; fine = d.bt && experimental && haptics; if (d.bt) { s.triggers = experimental; now.haptics = fine ? 4 : 0; } }
        if (d.bt) s.motors = !fine; bool ok = true, tried = false;
        // Repeated while rumble runs, and now and then with fine haptics: any other program that asks for plain rumble switches those off.
        if (go || ((s.low || s.high) && at - sent > 1) || (!d.bt && !s.motors && at - sent > 2) || s.motors != last.motors) { ok = send_state(d, ev, s, seq); tried = true; sent = at; last = s; }
        if (ok && fine) {
            if (at >= next) {
                float in[pad::Decimator::Step * 2]; int8_t out[pad::kBtFrames * 2]; bool loud = false; for (int i = 0; i < pad::kBtFrames; i++) { loud |= ring.read(in, pad::Decimator::Step); down.run(in, out + i * 2); }
                quiet = loud ? 0 : quiet + 1; if (quiet < 8) { uint8_t r[pad::kBtHaptics]; pad::bluetooth_haptics(r, out, seqH, counter++); seqH = (seqH + 1) & 15; ok = send(d, ev, r, sizeof r); tried = true; }
                next += 512.0 / 48000; if (next < at - .02) next = at; // late ones are skipped, never sent in a bunch
            }
        }
        if (tried) { Guard g; now.sent++; if (!ok) now.failed++; } if (!ok && ++bad > 3) { drop(); continue; } if (tried && ok) bad = 0;
        double wait = fine ? next - clock() : .004; if (wait > .004) wait = .004; if (wait > 0) { LARGE_INTEGER due; due.QuadPart = -(LONGLONG)(wait * 1e7); HANDLE w[2] = {quit, timer}; if (SetWaitableTimer(timer, &due, 0, nullptr, nullptr, FALSE)) WaitForMultipleObjects(2, w, FALSE, 50); }
    }
    // Leave the controller as it was found: triggers free, motors still.
    if (d.h != INVALID_HANDLE_VALUE) { pad::State off; off.motors = true; off.triggers = !d.bt || experimental; send_state(d, ev, off, seq); } drop(); CloseHandle(timer); CloseHandle(ev); return 0;
}

template <class T> struct Com { T* p = nullptr; ~Com() { if (p) p->Release(); } T** operator&() { return &p; } T* operator->() { return p; } explicit operator bool() const { return p; } };

// The sound output that sits in the same box as the controller.
bool endpoint(IMMDeviceEnumerator* all, const GUID& box, Com<IMMDevice>& out) {
    Com<IMMDeviceCollection> c; if (FAILED(all->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, &c))) return false; UINT n = 0; c->GetCount(&n);
    for (UINT i = 0; i < n; i++) { Com<IMMDevice> d; Com<IPropertyStore> s; if (FAILED(c->Item(i, &d)) || FAILED(d->OpenPropertyStore(STGM_READ, &s))) continue; PROPVARIANT v; PropVariantInit(&v); bool same = SUCCEEDED(s->GetValue(kContainer, &v)) && v.vt == VT_CLSID && IsEqualGUID(*v.puuid, box); PropVariantClear(&v); if (same) { out.p = d.p; d.p = nullptr; return true; } }
    return false;
}

void say(int h) { Guard g; if (now.connected != 2) now.haptics = h; }

// Plays the haptic signal on channels 3 and 4 until something changes. Channels 1 and 2 are the controller's speaker and stay silent.
int play(IMMDeviceEnumerator* all, const GUID& box) {
    Com<IMMDevice> dev; if (!endpoint(all, box, dev)) return 3; Com<IAudioClient> ac; if (FAILED(dev->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, reinterpret_cast<void**>(&ac)))) return 5;
    WAVEFORMATEX* mix = nullptr; if (FAILED(ac->GetMixFormat(&mix)) || !mix) return 5; WORD ch = mix->nChannels; CoTaskMemFree(mix); if (ch < 4) return 2; // mixed down, haptics would come out of the speaker
    WAVEFORMATEXTENSIBLE w{}; w.Format.wFormatTag = WAVE_FORMAT_EXTENSIBLE; w.Format.nChannels = 4; w.Format.nSamplesPerSec = 48000; w.Format.wBitsPerSample = 32; w.Format.nBlockAlign = 16; w.Format.nAvgBytesPerSec = 768000; w.Format.cbSize = 22; w.Samples.wValidBitsPerSample = 32; w.dwChannelMask = KSAUDIO_SPEAKER_QUAD; w.SubFormat = kFloat;
    HANDLE ev = CreateEventW(nullptr, FALSE, FALSE, nullptr); int why = 5; Com<IAudioRenderClient> out; UINT32 size = 0; DWORD task = 0; HANDLE mm = nullptr;
    if (SUCCEEDED(ac->Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_EVENTCALLBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY, 200000, 0, &w.Format, nullptr)) && SUCCEEDED(ac->SetEventHandle(ev)) && SUCCEEDED(ac->GetBufferSize(&size)) && SUCCEEDED(ac->GetService(__uuidof(IAudioRenderClient), reinterpret_cast<void**>(&out))) && SUCCEEDED(ac->Start())) {
        mm = AvSetMmThreadCharacteristicsW(L"Pro Audio", &task); say(1); std::vector<float> two; HANDLE wait[2] = {quit, ev}; why = 0;
        for (;;) {
            DWORD k = WaitForMultipleObjects(2, wait, FALSE, 500); if (k == WAIT_OBJECT_0) break; { Guard g; if (!haptics || now.connected != 1 || !IsEqualGUID(container, box)) break; } if (k == WAIT_TIMEOUT) { why = 5; break; }
            UINT32 pad = 0; if (FAILED(ac->GetCurrentPadding(&pad))) break; UINT32 n = size - pad; if (!n) continue; BYTE* b = nullptr; if (FAILED(out->GetBuffer(n, &b))) break; two.resize(n * 2); ring.read(two.data(), n); auto* o = reinterpret_cast<float*>(b); for (UINT32 i = 0; i < n; i++) { o[i * 4] = o[i * 4 + 1] = 0; o[i * 4 + 2] = two[i * 2]; o[i * 4 + 3] = two[i * 2 + 1]; } if (FAILED(out->ReleaseBuffer(n, 0))) break;
        }
        ac->Stop();
    }
    if (mm) AvRevertMmThreadCharacteristics(mm); CloseHandle(ev); return why;
}

DWORD WINAPI sound_thread(void*) {
    HRESULT init = CoInitializeEx(nullptr, COINIT_MULTITHREADED); { Com<IMMDeviceEnumerator> all; HRESULT made = CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, __uuidof(IMMDeviceEnumerator), reinterpret_cast<void**>(&all));
    while (WaitForSingleObject(quit, 0) != WAIT_OBJECT_0) { GUID box; bool on; { Guard g; box = container; on = haptics && now.connected == 1; } if (!on) { say(0); WaitForSingleObject(quit, 200); continue; } say(SUCCEEDED(made) ? play(all.p, box) : 5); WaitForSingleObject(quit, 1000); } }
    if (SUCCEEDED(init)) CoUninitialize(); return 0;
}
}

#define API extern "C" __declspec(dllexport)
API int32_t LevPad_Start() { if (running) return 1; { Guard g; want = pad::State{}; dirty = true; now = Status{}; now.size = sizeof(Status); container = GUID{}; } quit = CreateEventW(nullptr, TRUE, FALSE, nullptr); threads[0] = CreateThread(nullptr, 0, hid_thread, nullptr, 0, nullptr); threads[1] = CreateThread(nullptr, 0, sound_thread, nullptr, 0, nullptr); running = threads[0] && threads[1]; return running; }
API void LevPad_Stop() { if (!quit) return; SetEvent(quit); for (auto& t : threads) if (t) { WaitForSingleObject(t, 3000); CloseHandle(t); t = nullptr; } CloseHandle(quit); quit = nullptr; running = false; }
API void LevPad_Setup(int32_t fine, int32_t bluetoothExperiment) { Guard g; bool f = fine != 0, b = bluetoothExperiment != 0; if (f == haptics && b == experimental) return; haptics = f; experimental = b; dirty = true; }
// right and left: 11 bytes each. low and high: rumble 0..255, used only while motors is not 0. Fine haptics and motors can't run together.
API void LevPad_State(const uint8_t* right, const uint8_t* left, int32_t motors, uint8_t low, uint8_t high) { Guard g; pad::State s; memcpy(s.right, right, pad::kEffect); memcpy(s.left, left, pad::kEffect); s.motors = motors != 0; s.low = low; s.high = high; if (memcmp(s.right, want.right, pad::kEffect) || memcmp(s.left, want.left, pad::kEffect) || s.motors != want.motors || s.low != want.low || s.high != want.high) { want = s; dirty = true; } }
API void LevPad_Haptics(const float* stereo48k, int32_t frames) { if (frames > 0 && stereo48k) ring.write(stereo48k, (uint32_t)frames); }
API void LevPad_Status(Status* s) { if (!s) return; Guard g; now.starved = ring.starved; now.waiting = (int32_t)ring.waiting(); *s = now; s->size = sizeof(Status); }
BOOL WINAPI DllMain(HINSTANCE, DWORD, LPVOID) { return TRUE; }
