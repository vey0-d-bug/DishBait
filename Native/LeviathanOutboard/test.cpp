// Runs the outboards without the game. With a file name, it also writes a trip to a WAV: start, idle, pull away, full speed, back to idle.
#include "plugin.cpp"
static int bad = 0; static void check(bool ok, const char* what, double got) { std::printf("%s %s: %.3f\n", ok ? "ok  " : "FAIL", what, got); bad += !ok; }
struct Run { double rpm, loud, peak; bool sane; };
static Run run(outboard::Outboard& e, double seconds, double thr, double speed, double wet = 1) {
    float b[480]; double sum = 0, peak = 0, rpm = 0; long n = 0; bool sane = true; e.throttle = thr; e.speed = speed; e.wet = wet;
    for (int i = 0; i < seconds * 100; ++i) { e.render(b, 480); if (i < seconds * 50) continue; rpm += e.rpm(); for (float x : b) { sane &= std::isfinite(x) && std::fabs(x) < 1; sum += x * x; peak = std::max<double>(peak, std::fabs(x)); } ++n; }
    return {rpm / n, 10 * std::log10(sum / (n * 480) + 1e-20), peak, sane};
}
static void engineTests() {
    outboard::Outboard a(0), b(1); a.start(true); b.start(true); Run r = run(a, 8, 0, 0), q = run(b, 8, 0, 0); check(r.sane && std::fabs(r.rpm - 620) < 40, "idles by itself after the key, rpm", r.rpm); check(std::fabs(q.rpm - r.rpm) > 2 && std::fabs(q.rpm - r.rpm) < 30, "two engines a little apart, rpm", q.rpm - r.rpm);
    Run slow = run(a, 6, .2, 3); check(slow.rpm > 750 && slow.rpm < 1500, "low throttle, rpm", slow.rpm); Run hole = run(a, 1.2, 1, 3); Run full = run(a, 6, 1, 12);
    check(full.sane && full.rpm > 5600 && full.rpm < 6100, "flat out, rpm", full.rpm); check(hole.rpm < full.rpm - 300, "a slow boat holds the engine back, rpm", hole.rpm); check(full.loud - r.loud > 8 && full.loud - r.loud < 25, "louder than at idle, dB", full.loud - r.loud);
    Run half = run(a, 5, .5, 8), air = run(a, 1.5, .5, 8, 0); check(air.rpm > half.rpm + 500, "races with the propeller out of the water, rpm", air.rpm - half.rpm); Run back = run(a, 8, 0, 1); check(std::fabs(back.rpm - 620) < 40, "back to idle, rpm", back.rpm);
    Run astern = run(a, 5, -1, 1); check(astern.rpm > 2000 && astern.rpm < 4800, "full astern, rpm", astern.rpm); a.stop(); run(a, 3, 0, 0); Run off = run(a, 2, 0, 0); check(off.rpm < 1 && off.loud < -80, "silent when off, dB", off.loud);
}
static void pluginTests() {
    for (int rate : {48000, 44100}) {
        check(LevOut_Start(rate) == 1, "starts at rate", rate); OutboardState s{}; s.throttle = .5f; s.speed = 6; s.wet[0] = s.wet[1] = 1; s.gain[0][0] = s.gain[1][1] = 1; s.gain[0][1] = s.gain[1][0] = .3f; s.dullHz = 20000; s.run = 1; LevOut_Set(&s);
        OutboardStatus t{}; for (int i = 0; i < 400 && !t.ready; ++i) { std::this_thread::sleep_for(std::chrono::milliseconds(10)); LevOut_Status(&t); } check(t.ready, "ready", t.ready);
        std::vector<float> b(2 * 1024); double sum = 0; auto due = std::chrono::steady_clock::now(); const int blocks = 5 * rate / 1024; for (int i = 0; i < blocks; ++i) { std::fill(b.begin(), b.end(), 0.f); LevOut_Mix(b.data(), 1024, 2); if (i > blocks * 3 / 4) for (float x : b) sum += x * x; due += std::chrono::microseconds(1024000000LL / rate); std::this_thread::sleep_until(due); }
        LevOut_Status(&t); check(sum > 1, "heard, energy", sum); check(t.starved <= 2, "gaps in five seconds", t.starved); check(t.rpm[0] > 1500, "rpm", t.rpm[0]); std::printf("     both engines need %.1f%% of one core\n", 100 * t.share); LevOut_Stop(); LevOut_Mix(b.data(), 1024, 2);
    }
}
static void trip(const char* path) {
    outboard::Outboard a(0), b(1); WavWriter w; if (!w.open(path)) { ++bad; return; } float x[480], y[480]; std::vector<float> o(960); double v = 0; a.start(true);
    for (double t = 0; t < 34; t += .01) {
        if (t > 1.6) { b.start(true); }
        const double thr = t < 10 ? 0 : t < 13 ? .22 : t < 14.5 ? .22 + .52 * (t - 13) : t < 23 ? 1 : std::max(0.0, 24 - t); v += .01 * (thr * 7.22 - v * v * .0451 - v * .06);
        for (auto* e : {&a, &b}) { e->throttle = thr; e->speed = v; } a.render(x, 480); b.render(y, 480); for (int i = 0; i < 480; ++i) { o[2 * i] = .52f * x[i] + .33f * y[i]; o[2 * i + 1] = .33f * x[i] + .52f * y[i]; } w.write(o.data(), o.size());
    }
}
int main(int n, char** a) { flushDenormals(); if (n > 1) trip(a[1]); else { engineTests(); pluginTests(); } std::printf(bad ? "%d FAILED\n" : "all passed\n", bad); return bad != 0; }
