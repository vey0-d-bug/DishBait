// A 4.6 litre V8 four-stroke outboard that makes its sound by running. The cylinders, valves and pipes are Firing Order by Meenic (MIT, unchanged in firing-order.cpp).
// Ours: the load of a propeller in water, the governor at idle, and the way from the engine to the ear: exhaust out through the propeller hub under water,
// a small relief hole above it, bubbles, and a cowling round everything else.
#pragma once
#define FIRING_ORDER_NO_APP
#include "firing-order.cpp"

namespace outboard {

// Estimates except where a source is named in README.md.
constexpr double IDLE = 620, WOT = 5800, GEAR = 1.85, PROP = 0.39, WATER = 1025, TOP_SPEED = 11.0;   // rpm, rpm, turns per propeller turn, m, kg/m3, m/s

inline EngineSpec v8() {
    EngineSpec s; s.name = "Outboard V8"; s.reductionStart = true; s.startLoud = 1.6; s.startFast = 250; s.startFlare = 0.9; s.caseLevel = 0.5;
    s.cyl = layout(even(8), {0, 1, 1, 0, 1, 0, 0, 1}, {0.34, 0.40, 0.31, 0.43, 0.37, 0.33, 0.45, 0.36});     // short cast manifolds
    s.litres = 4.6; s.boreStroke = 92 / 86.1; s.compression = 10; s.idle = IDLE; s.redline = 6200; s.inertia = 0.30;
    s.evo = 122; s.evc = 376; s.ivo = 344; s.ivc = 592; s.burnVar = 0.045; s.headerDia = 0.044;
    s.exhaust = {{0.35, 0.080, 5000, 0.95}, {0.60, 0.160, 1800, 0.90}, {0.55, 0.100, 3000, 0.95}};           // collector, the hollow midsection, the hub
    s.crossAfter = 1; s.crossMix = 0.9; s.steep = 0.5; s.exNoise = 0.35; s.intakeHiss = 0.6; s.runnerLen = 0.40; s.plenum = 7;
    s.inLevel = 1; s.mechLevel = 1; s.exLevel = 1; s.block = {{520, 1250, 2500}};
    s.propeller = true; s.propLevel = 0;                                                                      // the propeller here is our own
    return s;
}

class Outboard {
    Engine engine; Rng rng; double wander = 0, lever = 0, omega = 0, gas = 0.1, slow = 0; bool on = false, held = false, inGear = false, reverse = false; double since = 0, trim;
    // from engine to ear
    Biquad hubA, hubB, port, cowlIn, cowlMech, washLow; Biquad spitBand, spitSoft; OnePole washHigh, dc, puff, body, body2; double phBlade = 0, power = 0, noise = 0;
    struct Bubble { double c = 0, r = 0, y1 = 0, y2 = 0; } bubbles[24]; int nextBubble = 0; double due = 0, foam = 0;
    static constexpr int TAPS = 47; double fir[TAPS]{}, hist[TAPS]{}; int pos = 0;
    static double wottorque(double rpm) { const double x = rpm / 4600; return 470 * std::max(0.35, 1 - 0.42 * (x - 1) * (x - 1)); }

public:
#ifndef OUTBOARD_MIX
    static constexpr double HUB = 1, RELIEF = 0.8, GURGLE = 0.35, SPIT = 0.7, INTAKE = 0.16, PARTS = 0.13, WASH = 2;
#else
    static inline double HUB = 1, RELIEF = 0.8, GURGLE = 0.35, SPIT = 0.7, INTAKE = 0.16, PARTS = 0.13, WASH = 2;
#endif
    double part[6]{};
    std::atomic<float> throttle{0}, speed{0}, wet{1};      // -1..1, m/s through the water, 1 = propeller under water .. 0 = out of it
    std::atomic<float> shownRpm{0};
    // number: 0 for the port engine, 1 for the starboard one. No two engines are quite alike.
    explicit Outboard(uint32_t number = 0) : engine(v8(), true, number + 1), trim(1 + 0.011 * number) {
        rng.s ^= 7919 * (number + 1);
        hubA.lowpass(420, 0.7, SR); hubB.lowpass(700, 0.6, SR); body.set(75); body2.set(55); port.lowpass(2600, 0.7, SR); cowlIn.lowpass(2200, 0.6, SR); cowlMech.lowpass(3200, 0.6, SR);
        washLow.lowpass(1800, 0.5, SR); washHigh.set(130); dc.set(28); puff.set(90); spitBand.bandpass(1300, 0.5, SR); spitSoft.lowpass(3000, 0.6, SR);
        double sum = 0; for (int i = 0; i < TAPS; ++i) { const double x = i - (TAPS - 1) / 2.0; double h = x == 0 ? 0.46 : std::sin(PI * 0.46 * x) / (PI * x); h *= 0.42 - 0.5 * std::cos(2 * PI * i / (TAPS - 1)) + 0.08 * std::cos(4 * PI * i / (TAPS - 1)); fir[i] = h; sum += h; }
        for (double& h : fir) h /= sum;
    }
    double rpm() const { return engine.rpm(); }
    // key: turns the engine over. Otherwise it is running already, as when a boat comes near.
    void start(bool key) { if (on) return; on = true; since = 0; inGear = false; lever = 0; if (key) { held = false; engine.release(); engine.setThrottle(0); engine.setCold(0); engine.start(); } else { engine.warmStart(); held = true; omega = IDLE * 2 * PI / 60; } }
    void stop() { if (!on) return; on = false; held = false; engine.release(); engine.toggleIgnition(); }
    bool runs() const { return on; }

    void render(float* out, int frames) {
        for (int i = 0; i < frames; i += 32) { const int n = std::min(32, frames - i); drive(n / static_cast<double>(RATE)); for (int k = 0; k < n; ++k) out[i + k] = static_cast<float>(sample()); }
        shownRpm = static_cast<float>(engine.rpm());
    }

private:
    // Crank, gears and propeller, 1500 times a second.
    void drive(double dt) {
        since += dt; if (!on) { power *= 1 - std::min(1.0, 6 * dt); return; }
        if (!held) { const Telemetry t = engine.telemetry(); if (since < (std::fabs(throttle) > 0.04 ? 0.8 : 2.2) || !t.running) return; held = true; omega = engine.rpm() * 2 * PI / 60; slow = 0.06; }
        double want = clampd(throttle, -1, 1); const double v = std::fabs(speed); lever += clampd(want - lever, -2.2 * dt, 2.2 * dt);          // the lever is moved by a hand
        const bool gear = std::fabs(want) > 0.04 || (inGear && std::fabs(lever) > 0.04); if (gear != inGear) { inGear = gear; engine.click(gear ? 1.1 : 0.7); }
        const double push = clampd(std::fabs(lever), 0, 1) * (lever < 0 ? 0.45 : 1), now = omega * 60 / (2 * PI);
        wander += dt * 1.2 * (rng.bi() * 22 - wander);
        const double low = (IDLE * trim + wander - now) / 1000;                                                                               // the governor holds the idle
        slow = clampd(slow + low * dt * 1.1, 0.02, 0.30); const double idle = clampd(slow + (low > 0 ? 0.9 : 0.35) * low, 0, 0.45), g = std::min(1.0, idle * (1 - push) + std::pow(push, 1.2)); gas += (g - gas) * std::min(1.0, dt * 14);
        const double cut = now > 6150 ? 0 : 1, drag = 38 + 0.0075 * now, made = wottorque(now) * gas * cut;
        double load = 0; const double np = now / 60 / GEAR;
        if (inGear) {                                                                                                                          // the faster the boat, the less the blades bite
            const double J = np > 0.5 ? std::min(v / TOP_SPEED * (WOT / 60 / GEAR) / np, 1.6) : 0, kq = std::max(0.006, 0.045 - 0.0185 * J);
            load = kq * trim * WATER * np * np * std::pow(PROP, 5) / GEAR * clampd(wet, 0.05, 1);
        }
        omega = std::max(20.0, omega + (made - drag - load) / 0.42 * dt); engine.hold(omega * 60 / (2 * PI), gas, cut == 0, true, dt);
        power += (load * omega / 224000 - power) * std::min(1.0, dt * 8);
    }
    void bubble(double hz, double loud) { Bubble& b = bubbles[nextBubble]; nextBubble = (nextBubble + 1) % 24; b.r = std::exp(-PI * hz * 0.085 / SR); b.c = 2 * b.r * std::cos(2 * PI * hz / SR); b.y1 = loud * std::sin(2 * PI * hz / SR); b.y2 = 0; }

    double step() {
        double l, r, in, mech; engine.step(l, r, in, mech); const double ex = 0.7 * (l + r), n = engine.rpm() / WOT, deep = clampd(wet, 0, 1), way = clampd(std::fabs(speed) / TOP_SPEED, 0, 1);
        const double hub = hubB.run(hubA.run(ex)), relief = port.run(ex);
        // Exhaust leaves the hub in gulps and rises as bubbles, with a little spray: a bubble rings at a pitch set by its size. Behind a fast boat they are left astern and only foam is heard.
        const double gulp = std::max(0.0, puff.lp(ex)), spit = spitSoft.run(spitBand.run(rng.bi() * gulp)) * (0.3 + n) / (0.1 + n); foam += (gulp - foam) * DT * 6; due -= DT * (on ? 1 : 0) * (8 + 120 * std::min(1.0, 2.2 * n)) * (0.25 + 1.5 * std::min(3.0, gulp / (foam + 1e-3))) / 1.6;
        if (due <= 0 && on && engine.rpm() > 200) { due += -std::log(1 - 0.999 * rng.uni()); const double size = 0.0025 + 0.022 * std::pow(rng.uni(), 1.8); bubble(3.26 / size, (0.4 + 0.6 * rng.uni()) * std::sqrt(size / 0.028) * deep * (1 - 0.8 * way)); }
        double gurgle = 0; for (auto& b : bubbles) { const double y = b.c * b.y1 - b.r * b.r * b.y2; b.y2 = b.y1; b.y1 = y; gurgle += y; }
        phBlade += engine.rpm() / 60 / GEAR * 3 * DT; phBlade -= std::floor(phBlade); const double wash = washHigh.hp(washLow.run(rng.bi())) * power * (1 + 0.45 * std::sin(2 * PI * phBlade)) * deep;
        const double open = 1 - deep;                                       // the propeller out of the water: the exhaust is in the open
        // Six voices, kept apart so that a test can weigh them: hub, relief hole, bubbles, air intake, moving parts, wash.
        part[0] = body2.hp(body.hp(hub)) * (HUB + 0.2 * n); part[1] = relief * (RELIEF * (1 - 0.8 * n) + 0.8 * open); part[2] = GURGLE * gurgle + SPIT * spit * (1 - 0.7 * way); part[3] = cowlIn.run(in) / (0.05 + n) * INTAKE; part[4] = cowlMech.run(mech) / (0.02 + n * n) * PARTS; part[5] = WASH * wash;
        double sum = 0; for (double p : part) sum += p; return dc.hp(sum);
    }
    double sample() {
        for (int k = 0; k < 2; ++k) { hist[pos] = step(); pos = (pos + 1) % TAPS; }
        double s = 0; for (int i = 0; i < TAPS; ++i) { int j = pos + i; if (j >= TAPS) j -= TAPS; s += fir[i] * hist[j]; }
        s *= 0.30; const double a = std::fabs(s); return a <= 0.6 ? s : (s < 0 ? -1 : 1) * (0.6 + 0.38 * std::tanh((a - 0.6) / 0.38));
    }
};

}  // namespace outboard
