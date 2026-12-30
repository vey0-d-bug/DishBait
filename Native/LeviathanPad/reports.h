// The messages a DualSense understands, written from public descriptions of them (see README.md). No Windows in here, so the tests run anywhere.
#pragma once
#include <cstdint>
#include <cstring>
#include <cmath>
#include <atomic>

namespace pad {

constexpr int kEffect = 11, kUsbReport = 48, kBtReport = 78, kBtHaptics = 142, kBtFrames = 32;

// CRC-32 as in zip files, over the byte 0xA2 followed by the message.
inline uint32_t crc(const uint8_t* p, size_t n, uint32_t c) { for (size_t i = 0; i < n; i++) { c ^= p[i]; for (int k = 0; k < 8; k++) c = (c >> 1) ^ (0xEDB88320u & (0u - (c & 1))); } return c; }
inline void sign(uint8_t* r, size_t size) { uint8_t seed = 0xA2; uint32_t c = ~crc(r, size - 4, crc(&seed, 1, 0xFFFFFFFFu)); for (int i = 0; i < 4; i++) r[size - 4 + i] = (uint8_t)(c >> (8 * i)); }

struct State {
    uint8_t right[kEffect] = {0x05}, left[kEffect] = {0x05};
    uint8_t low = 0, high = 0;   // ordinary rumble, 0..255
    bool motors = false;         // false leaves the voice coils to the haptic signal
    bool triggers = true;
};

// The 47 bytes that USB and Bluetooth share. Light bar, sound and microphone are not flagged, so they stay as they are.
inline void body(uint8_t* b, const State& s) {
    std::memset(b, 0, 47);
    if (s.motors) { b[0] |= 0x03; b[2] = s.high / 2; b[3] = s.low / 2; } // halved: this mode is twice as strong as other pads
    if (s.triggers) { b[0] |= 0x04 | 0x08; std::memcpy(b + 10, s.right, kEffect); std::memcpy(b + 21, s.left, kEffect); }
}
inline void usb(uint8_t* r, size_t size, const State& s) { std::memset(r, 0, size); r[0] = 0x02; body(r + 1, s); }
inline void bluetooth(uint8_t* r, const State& s, uint8_t sequence) { std::memset(r, 0, kBtReport); r[0] = 0x31; r[1] = (uint8_t)(sequence << 4); r[2] = 0x10; body(r + 3, s); sign(r, kBtReport); }

// Undocumented: 32 stereo samples of 8 bits at 3 kHz, sent every 10.667 ms.
inline void bluetooth_haptics(uint8_t* r, const int8_t* stereo, uint8_t sequence, uint8_t counter) {
    std::memset(r, 0, kBtHaptics); r[0] = 0x32; r[1] = (uint8_t)(sequence << 4);
    r[2] = 0x91; r[3] = 7; r[4] = 0xFE; r[9] = 0xFF; r[10] = counter;
    r[11] = 0x92; r[12] = kBtFrames * 2; std::memcpy(r + 13, stereo, kBtFrames * 2);
    sign(r, kBtHaptics);
}

// 48 kHz to 3 kHz: a low-pass at 1.2 kHz, then every 16th sample.
class Decimator {
    static constexpr int N = 128; float h[N], a[2][N] = {}; int at = 0;
public:
    static constexpr int Step = 16;
    Decimator() { double sum = 0, w = 2 * 3.14159265358979 * 1200 / 48000; for (int i = 0; i < N; i++) { double x = i - (N - 1) / 2.0, win = .42 - .5 * std::cos(2 * 3.14159265358979 * i / (N - 1)) + .08 * std::cos(4 * 3.14159265358979 * i / (N - 1)); h[i] = (float)(std::sin(w * x) / x * win); sum += h[i]; } for (auto& x : h) x = (float)(x / sum); }
    // in: 16 stereo samples.
    void run(const float* in, int8_t* out) {
        for (int i = 0; i < Step; i++) { a[0][at] = in[i * 2]; a[1][at] = in[i * 2 + 1]; at = (at + 1) % N; }
        for (int c = 0; c < 2; c++) { float y = 0; for (int i = 0; i < N; i++) y += h[i] * a[c][(at + i) % N]; y = y < -1 ? -1 : y > 1 ? 1 : y; out[c] = (int8_t)std::lround(y * 127); }
    }
};

// One writer (the game), one reader (a device thread). Stereo.
class Ring {
    static constexpr uint32_t Size = 16384; float a[Size * 2] = {}; std::atomic<uint32_t> w{0}, r{0}; bool running = false; float l = 0, rr = 0;
public:
    std::atomic<uint32_t> starved{0}; static constexpr uint32_t Target = 1440, Most = 2880;
    uint32_t waiting() const { return w.load(std::memory_order_acquire) - r.load(std::memory_order_acquire); }
    void write(const float* s, uint32_t n) { uint32_t p = w.load(std::memory_order_relaxed); if (p - r.load(std::memory_order_acquire) + n > Size) return; for (uint32_t i = 0; i < n; i++) { uint32_t k = ((p + i) % Size) * 2; a[k] = s[i * 2]; a[k + 1] = s[i * 2 + 1]; } w.store(p + n, std::memory_order_release); }
    // True when any of it is more than silence.
    bool read(float* s, uint32_t n) {
        uint32_t p = r.load(std::memory_order_relaxed), end = w.load(std::memory_order_acquire); if (end - p > Most) p = end - Target; if (!running && end - p >= Target) running = true; bool loud = false;
        for (uint32_t i = 0; i < n; i++) { if (running && p != end) { uint32_t k = (p++ % Size) * 2; l = a[k]; rr = a[k + 1]; } else { if (running) { running = false; starved++; } l *= .98f; rr *= .98f; } s[i * 2] = l; s[i * 2 + 1] = rr; loud |= std::fabs(l) > .002f || std::fabs(rr) > .002f; }
        r.store(p, std::memory_order_release); return loud;
    }
};
}
