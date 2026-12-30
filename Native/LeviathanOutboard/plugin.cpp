// LeviathanOutboard.dll: two outboards running on a thread of their own, read by the game's sound thread.
#include "outboard.h"
#include <condition_variable>
#ifdef _WIN32
#include <windows.h>
#define API extern "C" __declspec(dllexport)
#else
#define API extern "C"
#endif

struct OutboardState { float throttle, speed, wet[2], gain[2][2], dullHz; int run; };      // run: 0 off, 1 running. gain[engine][ear]
struct OutboardStatus { float rpm[2], share; int starved, ready; };                                    // share: part of one core that the engines need

namespace {
constexpr int CHUNK = 128, RING = 1 << 14;                                                             // frames
struct Plant {
    std::thread worker; std::mutex wait; std::condition_variable wake; std::atomic<bool> quit{false}, ready{false};
    std::mutex setting; OutboardState state{};
    float ring[RING][2]{}; std::atomic<uint32_t> wrote{0}, read{0}; std::atomic<int> ahead{1536}, starved{0}; std::atomic<float> rpm[2]{}, share{0};
    double step = 1, at = 0; bool flowing = false;

    void work() {
#ifdef _WIN32
        SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_HIGHEST);
#endif
        flushDenormals(); outboard::Outboard engine[2] = {outboard::Outboard(0), outboard::Outboard(1)}; ready = true;
        float mono[2][CHUNK], gain[2][2]{}; Biquad dull[2]; double dullAt = 0, second = -1; bool was = false;
        while (!quit) {
            if (static_cast<int>(wrote.load() - read.load()) >= ahead.load()) { std::unique_lock<std::mutex> l(wait); wake.wait_for(l, std::chrono::milliseconds(4)); continue; }
            OutboardState s; { std::lock_guard<std::mutex> l(setting); s = state; }
            if (s.run && !was) { engine[0].start(true); second = 0.9; } else if (!s.run && was) { engine[0].stop(); engine[1].stop(); second = -1; }      // one key, then the other
            was = s.run != 0; if (second > 0 && (second -= CHUNK / static_cast<double>(RATE)) <= 0) engine[1].start(true);
            const auto t0 = std::chrono::steady_clock::now(); const bool still = !s.run && engine[0].rpm() < 1 && engine[1].rpm() < 1;
            for (int e = 0; e < 2; ++e) {
                engine[e].throttle = s.throttle; engine[e].speed = s.speed; engine[e].wet = s.wet[e];
                if (still) std::fill(mono[e], mono[e] + CHUNK, 0.f); else engine[e].render(mono[e], CHUNK);     // switched off, they cost nothing
                rpm[e] = still ? 0.f : static_cast<float>(engine[e].rpm());
            }
            const double hz = clampd(s.dullHz, 200, 20000); if (std::fabs(hz - dullAt) > 1) { dullAt = hz; for (auto& d : dull) d.lowpass(hz, 0.7, RATE); }
            uint32_t w = wrote.load();
            for (int i = 0; i < CHUNK; ++i, ++w) for (int ear = 0; ear < 2; ++ear) {
                double x = 0; for (int e = 0; e < 2; ++e) { gain[e][ear] += (s.gain[e][ear] - gain[e][ear]) * 0.004f; x += mono[e][i] * gain[e][ear]; }
                ring[w % RING][ear] = static_cast<float>(dull[ear].run(x));
            }
            wrote = w; const double took = std::chrono::duration<double>(std::chrono::steady_clock::now() - t0).count(); share = static_cast<float>(share + (took * RATE / CHUNK - share) * 0.01);
        }
    }
    explicit Plant(int rate) : step(static_cast<double>(RATE) / rate) { worker = std::thread([this] { work(); }); }
    ~Plant() { quit = true; wake.notify_all(); worker.join(); }

    // Adds the engines to what is playing. Never waits.
    void mix(float* out, int frames, int channels) {
        const int need = static_cast<int>(frames * step) + 2; ahead = std::min(RING - CHUNK - 1, std::max(1024, need * 2)); uint32_t r = read.load(); const int have = static_cast<int>(wrote.load() - r);
        if (have < need || (!flowing && have < need * 3 / 2)) { if (flowing && ready) ++starved; flowing = false; wake.notify_all(); return; }
        flowing = true;
        for (int i = 0; i < frames; ++i) {
            const float* a = ring[r % RING]; const float* b = ring[(r + 1) % RING]; const float f = static_cast<float>(at), l = a[0] + (b[0] - a[0]) * f, q = a[1] + (b[1] - a[1]) * f;
            if (channels == 1) out[i] += 0.7f * (l + q); else { out[i * channels] += l; out[i * channels + 1] += q; }
            at += step; const int whole = static_cast<int>(at); at -= whole; r += whole;
        }
        read = r; wake.notify_all();
    }
};
std::mutex life; std::unique_ptr<Plant> plant;                                                          // the game's sound thread may still ask while the game is closing
}

API int LevOut_Start(int rate) { std::lock_guard<std::mutex> l(life); if (rate < 8000 || rate > 384000) return 0; if (!plant) plant = std::make_unique<Plant>(rate); return 1; }
API void LevOut_Stop() { std::lock_guard<std::mutex> l(life); plant.reset(); }
API void LevOut_Set(const OutboardState* s) { std::lock_guard<std::mutex> l(life); if (!plant) return; std::lock_guard<std::mutex> k(plant->setting); plant->state = *s; }
API void LevOut_Mix(float* out, int frames, int channels) { std::unique_lock<std::mutex> l(life, std::try_to_lock); if (l && plant && channels > 0) plant->mix(out, frames, channels); }
API void LevOut_Status(OutboardStatus* s) { std::lock_guard<std::mutex> l(life); *s = {}; if (!plant) return; for (int e = 0; e < 2; ++e) s->rpm[e] = plant->rpm[e]; s->share = plant->share; s->starved = plant->starved; s->ready = plant->ready; }
