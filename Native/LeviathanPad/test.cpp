// g++ -std=c++17 test.cpp && ./a.out
#include "reports.h"
#include <cstdio>
#include <vector>
#include <thread>
static int bad = 0; static void check(const char* what, bool ok) { std::printf("%s %s\n", ok ? "PASS" : "FAIL", what); bad += !ok; }
int main() {
    using namespace pad; const uint8_t* z = reinterpret_cast<const uint8_t*>("123456789"); check("checksum matches the published CRC-32 example", (uint32_t)~crc(z, 9, 0xFFFFFFFFu) == 0xCBF43926u);
    State s; s.right[0] = 0x21; s.right[1] = 0xFE; s.left[0] = 0x26; uint8_t u[63]; usb(u, sizeof u, s); check("USB: number, trigger flags, right at 11, left at 22, rumble untouched", u[0] == 2 && u[1] == 0x0C && u[2] == 0 && u[11] == 0x21 && u[12] == 0xFE && u[22] == 0x26 && u[3] == 0 && u[4] == 0);
    s.motors = true; s.low = 200; s.high = 100; uint8_t b[kBtReport]; bluetooth(b, s, 5); check("Bluetooth: header, rumble, triggers two bytes later", b[0] == 0x31 && b[1] == 0x50 && b[2] == 0x10 && b[3] == 0x0F && b[5] == 50 && b[6] == 100 && b[13] == 0x21 && b[24] == 0x26);
    uint8_t seed = 0xA2; uint32_t c = ~crc(b, 74, crc(&seed, 1, 0xFFFFFFFFu)); check("  and signed at the end", b[74] == (uint8_t)c && b[77] == (uint8_t)(c >> 24));
    int8_t h[64]; for (int i = 0; i < 64; i++) h[i] = (int8_t)(i - 32); uint8_t r[kBtHaptics]; bluetooth_haptics(r, h, 3, 9); check("Bluetooth haptics: 142 bytes, control part, 64 samples", r[0] == 0x32 && r[1] == 0x30 && r[2] == 0x91 && r[3] == 7 && r[4] == 0xFE && r[9] == 0xFF && r[10] == 9 && r[11] == 0x92 && r[12] == 64 && (int8_t)r[13] == -32 && (int8_t)r[76] == 31 && r[77] == 0);
    std::printf("HEX "); for (auto x : r) std::printf("%02x", x); std::printf("\n");
    auto level = [](double hz) { Decimator d; double sum = 0; int n = 0; for (int k = 0; k < 600; k++) { float in[32]; for (int i = 0; i < 16; i++) in[i * 2] = in[i * 2 + 1] = .8f * (float)std::sin(2 * M_PI * hz * (k * 16 + i) / 48000); int8_t o[2]; d.run(in, o); if (k > 50) { sum += o[0] * o[0]; n++; } } return std::sqrt(sum / n) / 127 / (.8 / std::sqrt(2)); };
    std::printf("level at 40, 250, 800, 2000, 5000 Hz: %.3f %.3f %.3f %.3f %.3f\n", level(40), level(250), level(800), level(2000), level(5000)); check("3 kHz version keeps what a grip can play and drops the rest", level(40) > .97 && level(250) > .97 && level(2000) < .02 && level(5000) < .01);
    Ring q; std::vector<float> in(9600), out(9600); check("nothing plays before enough waits", !q.read(out.data(), 100)); for (int i = 0; i < 4800; i++) in[i * 2] = in[i * 2 + 1] = .5f; q.write(in.data(), 800); q.read(out.data(), 100); check("  still not", out[0] == 0); q.write(in.data(), 800); q.read(out.data(), 1600); check("  now it does", out[0] == .5f && out[3198] == .5f); q.read(out.data(), 1600); check("running dry fades out and is counted once", out[0] > .4f && std::fabs(out[3199]) < 1e-4 && q.starved == 1);
    q.write(in.data(), 4800); q.read(out.data(), 1); check("a long delay is cut back", q.waiting() == Ring::Target - 1);
    Ring* z2 = new Ring; const int N = 480000; bool order = true; std::thread w([&] { for (int i = 0; i < N;) { if (z2->waiting() < 2000) { float x[400]; for (int k = 0; k < 200; k++) x[k * 2] = x[k * 2 + 1] = (float)(i + k); z2->write(x, 200); i += 200; } else std::this_thread::yield(); } }); float prev = -1; int same = 0; for (int n = 0; n < 40000000 && prev < N - 1; n++) { float x[2]; if (z2->waiting() == 0) { std::this_thread::yield(); if (z2->waiting() == 0 && prev > N - 1600) break; continue; } z2->read(x, 1); if (x[0] == 0 && prev < 0) continue; if (x[0] != x[1]) order = false; if (x[0] <= prev) same++; else prev = x[0]; } w.join(); check("two threads: samples arrive whole and in order", order && same <= 2 + (int)z2->starved * 2000);
    std::printf("%s\n", bad ? "FAILED" : "all passed"); return bad != 0;
}
