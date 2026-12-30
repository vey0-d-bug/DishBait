#!/usr/bin/env python3
"""Cuts the game's recorded sounds from CC0 recordings into Assets/_Project/Audio.

Every source is a Creative Commons 0 recording from Freesound, or a Kenney sound, taken from public repositories that collected them. CREDITS.md in the
output folder names every one. Needs git, ffmpeg, numpy and scipy. Usage: build_sounds.py [folder for the downloads]
The same input gives the same files, so running it again changes nothing.
"""
import hashlib, os, subprocess, sys, wave
import numpy as np
from scipy.signal import butter, find_peaks, sosfilt

SR = 48000
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
OUT = os.path.join(ROOT, 'Assets', '_Project', 'Audio')
WORK = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else '/tmp/leviathan-sounds')
# repository, commit, folder with the recordings
SOURCES = {
    'T': ('dgreenheck/tidewater', '4811ba48d795197de5621985f404e765c0b7c0ef', 'public/audio'),
    'A': ('CyberOoHim/ambient-sound', '468b396ec6069645d780a039684173ea993b80f2', 'public/sounds/core'),
    'D': ('zotoio/D20-games', '9ca8348d0fb6a56de940d4fee99a49aeb166e919', 'games/aegis-island/public/audio/vehicles'),
    'K': ('Robj1925/free-sfx-library', '813cc8a0956de622a273504a2d173e1462894e3b', 'sounds/lavender-cc0-sounds/kenney_interfacesounds/Audio'),
}


def fetch():
    env = dict(os.environ, GIT_LFS_SKIP_SMUDGE='1')
    for key, (repo, commit, folder) in SOURCES.items():
        to = os.path.join(WORK, key)
        if not os.path.isdir(os.path.join(to, '.git')):
            os.makedirs(to, exist_ok=True)
            subprocess.run(['git', 'init', '-q', to], check=True)
            subprocess.run(['git', '-C', to, 'remote', 'add', 'origin', 'https://github.com/' + repo], check=True)
            subprocess.run(['git', '-C', to, 'config', 'extensions.partialClone', 'origin'], check=True)
        if not os.path.isdir(os.path.join(to, folder)):
            subprocess.run(['git', '-C', to, 'fetch', '-q', '--depth', '1', '--filter=blob:none', 'origin', commit], check=True, env=env)
            subprocess.run(['git', '-C', to, 'checkout', '-q', commit, '--', folder], check=True, env=env)


def load(key, name, channels):
    path = os.path.join(WORK, key, SOURCES[key][2], name + '.ogg')
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', path, '-ac', str(channels), '-ar', str(SR), '-f', 'f32le', '-'], capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.float32).reshape(-1, channels).astype(np.float64)


def filt(x, kind, hz, order=2):
    return sosfilt(butter(order, hz, kind, fs=SR, output='sos'), x, axis=0)


def db(x):
    return 10 ** (x / 20)


def seamless(x, seconds=2.0):
    """Blends the end into the start, so that the loop has no seam."""
    n = int(seconds * SR); k = np.linspace(0, 1, n)[:, None]
    y = x[:-n].copy(); y[:n] = y[:n] * np.sqrt(k) + x[-n:] * np.sqrt(1 - k)
    return y


def wide(x):
    """A stereo bed from one microphone: both sides play the same recording at far-apart moments, so nothing repeats at the same time."""
    m = x.mean(1); n = len(m); a, b, c = m, np.roll(m, n // 3), np.roll(m, 2 * n // 3)
    return np.stack([a * .8 + c * .45, b * .8 + c * .45], 1)


def calm(x, over=1.0, k=.95):
    """Takes the knocks out of a bed and leaves the water: whatever rises above the usual loudness, in the low or in the high half, is turned down to it."""
    out = np.zeros_like(x)
    for part in (filt(x, 'lowpass', 500), x - filt(x, 'lowpass', 500)):
        n = int(.03 * SR); e = np.sqrt(np.convolve((part ** 2).mean(1), np.hanning(n) / np.hanning(n).sum(), 'same')) + 1e-9
        ahead = np.maximum.reduce([np.roll(e, r) for r in (-n, -n // 2, 0, n // 2, n)]); usual = np.median(e) * db(over)
        g = np.minimum(1, (usual / ahead) ** k); w = np.hanning(n // 2); out += part * np.convolve(g, w / w.sum(), 'same')[:, None]
    return out


def level(x, rms_db):
    y = x * db(rms_db) / x.std()
    top = np.abs(y).max()
    if top > .8:  # rare peaks are rounded off, not cut
        over = np.abs(y) > .55; y[over] = np.sign(y[over]) * (.55 + .25 * np.tanh((np.abs(y[over]) - .55) / .25))
    return y


def cut(x, a, b, fade_in=.002, fade_out=.04):
    y = x[int(a * SR):int(b * SR)].copy(); i, o = int(fade_in * SR), min(int(fade_out * SR), len(y) // 2)
    y[:i] *= np.linspace(0, 1, i)[:, None]; y[-o:] *= np.linspace(1, 0, o)[:, None] ** 1.5
    return y


def tight(y, before=.004):
    """Starts a moment before the sound does, so that it is heard when the thing happens."""
    e = np.abs(y).max(1); at = int(np.argmax(e > e.max() * .06)); s = max(0, at - int(before * SR)); y = y[s:].copy()
    k = min(int(.002 * SR), len(y)); y[:k] *= np.linspace(0, 1, k)[:, None]
    return y


def write_wav(name, x, peak=.84):
    x = x.mean(1) if x.ndim == 2 else x
    x = x * peak / np.abs(x).max(); data = np.round(x * 32767).astype('<i2').tobytes()
    with wave.open(os.path.join(OUT, name + '.wav'), 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(data)


def write_loop(name, x):
    raw = x.astype('<f4').tobytes()
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'f32le', '-ar', str(SR), '-ac', str(x.shape[1]), '-i', '-', '-c:a', 'libvorbis', '-q:a', '7', '-map_metadata', '-1',
                    '-fflags', '+bitexact', '-flags:a', '+bitexact', '-serial_offset', '1', os.path.join(OUT, name + '.ogg')], input=raw, check=True)


META = """fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: {load}
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: {format}
    quality: 1
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {{}}
  forceToMono: 0
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 1
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""


def main():
    fetch(); os.makedirs(OUT, exist_ok=True)
    for f in os.listdir(OUT):
        if f.endswith(('.wav', '.ogg', '.wav.meta', '.ogg.meta')): os.remove(os.path.join(OUT, f))

    # ---- beds: name, source, recording, high-pass, low-pass, seam, one microphone made wide
    beds = [
        ('PineWind', 'A', 'wind_trees', 60, None, True, False), ('StormWind', 'T', 'wind', 45, None, False, False), ('SeaWind', 'T', 'wind', 130, 5000, False, False),
        ('ShoreLap', 'A', 'lake_shore', 50, None, True, False), ('RiverRun', 'A', 'creek_rocks', 50, None, True, False), ('FarSurf', 'T', 'surf_far', 40, 1400, False, True),
        ('SeaSwell', 'A', 'sea_stormy', 70, 1800, True, False), ('HullLap', 'T', 'boat_lap', 170, None, False, True), ('BowRush', 'T', 'boat_rush', 70, None, False, True),
        ('RainFiberglass', 'A', 'rain_roof', 60, None, True, False), ('RainWater', 'A', 'rain_light', 80, None, True, False), ('LodgeRoom', 'A', 'fireplace_indoor', 50, None, True, False),
        ('NightInsects', 'T', 'crickets', 400, None, False, False),
    ]
    for name, key, src, low, high, seam, one in beds:
        x = filt(load(key, src, 2), 'highpass', low)
        if high: x = filt(x, 'lowpass', high)
        x = x[SR // 4:] if seam else x
        if seam: x = seamless(x)
        if name in ('HullLap', 'SeaSwell'): x = calm(x)  # single knocks belong to the simulation, a looped one is heard as bumping
        if one: x = wide(x)
        write_loop(name, level(x, -23))
    # New Jersey has few snapping shrimp, so their crackle stays far behind the low sound of the sea.
    deep = seamless(filt(load('A', 'underwater', 2), 'highpass', 38)[SR // 4:]); crackle = load('T', 'under_reef', 2); crackle = np.tile(crackle, (2, 1))[:len(deep)]
    write_loop('Hydrophone', level(level(deep, -23) + level(filt(crackle, 'lowpass', 5000), -23) * db(-11), -23))
    # Engine, mono: it stands in the world. Three recordings for three speeds.
    for name, src in [('EngineIdle', 'skiff_rpm_0_on'), ('EngineMid', 'skiff_rpm_3_on'), ('EngineHigh', 'skiff_rpm_5_on')]:
        write_loop(name, level(filt(load('D', src, 1), 'highpass', 40), -21))
    write_loop('ReelTurn', level(filt(load('T', 'reel_wind', 1), 'highpass', 250), -23)); write_loop('DragRun', level(filt(load('T', 'reel_drag', 1), 'highpass', 500), -21)); write_loop('LineStrain', level(load('T', 'line_strain', 1), -26))

    # ---- single sounds: name, source, recording, high-pass, moments in seconds
    ones = [
        ('Gull', 'T', 'gull', 300, [(.08, 1.12), (1.13, 2.6), (2.61, 3.58), (3.6, 4.78), (4.8, 5.9), (5.92, 6.56)]),
        ('Tern', 'T', 'tern', 1500, [(.08, 2.2), (2.25, 4.15), (4.17, 6.63), (6.65, 8.08), (8.1, 9.2), (9.21, 11.27)]),
        ('HullSlap', 'T', 'hull_slap', 45, [(.08, .63), (.69, 1.49), (1.52, 1.97), (2.01, 2.55), (2.6, 3.06)]),
        ('Plop', 'T', 'plop', 80, [(.08, .72), (.83, 1.1)]),
        ('Splash', 'T', 'splash', 60, [(.08, 1.7), (1.76, 4.0), (4.05, 6.3), (6.34, 8.3)]),
        ('BigSplash', 'T', 'big_splash', 45, [(.08, 2.25), (2.29, 4.12)]),
        ('FishSplash', 'T', 'fish_splash', 70, [(.08, .58), (.6, .98), (1.0, 1.58), (1.61, 2.84), (2.88, 4.24)]),
        ('FishFlop', 'T', 'fish_flop', 60, [(.08, 1.4), (1.49, 1.85), (1.87, 2.24), (2.26, 2.68)]),
        ('Drain', 'T', 'emerge', 120, [(.05, 1.05)]),
        ('Submerge', 'T', 'submerge', 60, [(.14, .85), (.94, 1.7)]),
        ('SwimUnder', 'T', 'uw_swim', 60, [(.08, .74), (.86, 1.65), (1.68, 2.5), (2.55, 3.72)]),
        ('RodWhoosh', 'T', 'rod_swish', 150, [(.12, .46), (.59, 1.0), (1.12, 1.66), (1.78, 2.2), (2.24, 2.92)]),
        ('Bail', 'T', 'bail_click', 200, [(.13, .25), (.39, .52), (.63, .75), (.88, 1.01)]),
        ('LineOut', 'T', 'line_out', 120, [(.2, .7)]),
        ('LineSnap', 'T', 'line_snap', 200, [(.1, .64), (.76, 1.0), (1.31, 1.8), (1.93, 2.34)]),
        ('Step', 'T', 'step_wood', 45, [(.1, .46), (.6, .98), (1.1, 1.54), (1.6, 1.97), (2.1, 2.5)]),
        ('StepSand', 'T', 'step_sand', 60, [(.08, .3), (.34, .68), (.73, 1.0), (1.04, 1.58), (1.63, 2.12)]),
        ('HullKnock', 'D', 'skiff_crash_hull', 40, [(.02, 1.1)]),
    ]
    for name, key, src, low, moments in ones:
        x = filt(load(key, src, 1), 'highpass', low)
        for i, (a, b) in enumerate(moments): write_wav(f'{name}{i}', tight(cut(x, a, b)))
    x = load('A', 'thunder_storm', 2).mean(1, keepdims=True); near = np.abs(filt(x, 'lowpass', 900)).ravel(); size = SR // 10; e = near[:len(near) // size * size].reshape(-1, size).mean(1); at = int(np.argmax(e[10:-90])) + 10
    write_wav('Thunder0', cut(x, at / 10 - .3, at / 10 + 8.5, .1, 3)); far = filt(load('A', 'thunder_distant', 1), 'highpass', 32); far = np.tanh(far / np.abs(far).max() * 3)  # overtones, or small speakers play nothing of it
    write_wav('Thunder1', cut(far, .1, 9, .05, 3)); write_wav('Thunder2', cut(filt(far, 'lowpass', 260), 5, 15.1, .4, 4))
    for name, src in [('UiClick', 'click_002'), ('BaitTick', 'tick_002')]: write_wav(name, load('K', src, 1), .5)

    # ---- grains that the simulation plays one by one: single clicks of a real drag, single ticks of a real crank
    def grains(name, src, low, seconds, want):
        x = filt(load('T', src, 1), 'highpass', low); e = np.convolve(np.abs(x[:, 0]), np.hanning(96) / 48, 'same'); peaks, info = find_peaks(e, distance=int(seconds * SR), prominence=e.max() * .15)
        gap = int(seconds * SR); clean = []
        for p, strong in zip(peaks, info['prominences']):
            if p < gap or p + gap > len(x): continue
            y = x[p - int(.0012 * SR):p + gap]; tail = np.abs(y[len(y) // 2:]).mean() / np.abs(y[:len(y) // 2]).mean(); clean.append((tail / strong, p))
        chosen = []
        for _, p in sorted(clean):
            if all(abs(p - q) > gap * 3 for q in chosen): chosen.append(p)
            if len(chosen) == want: break
        for i, p in enumerate(sorted(chosen)): write_wav(f'{name}{i}', cut(x, (p - .0012 * SR) / SR, (p + gap) / SR, .0004, seconds * .5))
    grains('DragClick', 'reel_drag', 500, .0052, 8); grains('CrankTick', 'reel_wind', 400, .030, 8)

    for f in sorted(os.listdir(OUT)):
        if f.endswith(('.wav', '.ogg')):  # beds stay compressed in memory; short sounds, and the reel that the simulation reads, don't
            with open(os.path.join(OUT, f + '.meta'), 'w', newline='\n') as m: m.write(META.format(guid=hashlib.md5(('leviathan-sound/' + f).encode()).hexdigest(), load=1 if f.endswith('.ogg') and f != 'ReelTurn.ogg' else 0, format=1 if f.endswith('.ogg') else 0))
    print(len([f for f in os.listdir(OUT) if not f.endswith('.meta')]), 'sounds in', OUT)


if __name__ == '__main__': main()
