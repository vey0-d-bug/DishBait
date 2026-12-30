"""The few functions of Pillow that landing_net.py uses, for a Blender without Pillow: a grey picture, lines, dots, numbers, and saving PNG files. import minipil makes it answer to the name PIL."""
import sys, types, zlib, struct, numpy as np

class Picture:
    def __init__(self, a): self.a = a
    width = property(lambda s: s.a.shape[1]); height = property(lambda s: s.a.shape[0]); size = property(lambda s: (s.width, s.height))
    def __array__(self, dtype=None, copy=None): return self.a.astype(dtype) if dtype is not None else self.a
    def rotate(self, degrees, expand=False): assert degrees % 90 == 0; return Picture(np.rot90(self.a, degrees // 90).copy())
    def paste(self, other, at):
        x, y = at; H, W = self.a.shape; h, w = other.a.shape; x0, y0, x1, y1 = max(0, x), max(0, y), min(W, x + w), min(H, y + h)
        if x1 > x0 and y1 > y0: self.a[y0:y1, x0:x1] = other.a[y0 - y:y1 - y, x0 - x:x1 - x]
    def save(self, path, compress_level=4):
        a = self.a if self.a.ndim == 3 else self.a[..., None]; h, w, n = a.shape; assert a.dtype == np.uint8 and n in (1, 3, 4); a = a.reshape(h, w * n); rows = np.empty((h, w * n + 1), np.uint8); rows[:, 0] = 2; rows[0, 1:] = a[0]; rows[1:, 1:] = a[1:] - a[:-1]   # each row as the change from the one above packs well
        part = lambda name, d: struct.pack('>I', len(d)) + name + d + struct.pack('>I', zlib.crc32(name + d))
        with open(path, 'wb') as f: f.write(b'\x89PNG\r\n\x1a\n' + part(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, {1: 0, 3: 2, 4: 6}[n], 0, 0, 0)) + part(b'IDAT', zlib.compress(rows.tobytes(), compress_level)) + part(b'IEND', b''))

# Strokes of the ten digits in a box one wide and two high, y down.
O = [(.15, 0), (.85, 0), (1, .3), (1, 1.7), (.85, 2), (.15, 2), (0, 1.7), (0, .3), (.15, 0)]
DIGITS = {'0': [O], '1': [[(.15, .4), (.6, 0), (.6, 2)]], '2': [[(0, .4), (.2, 0), (.8, 0), (1, .35), (1, .75), (0, 2), (1, 2)]], '3': [[(0, .25), (.2, 0), (.8, 0), (1, .3), (1, .7), (.8, .95), (.4, .95)], [(.8, .95), (1, 1.25), (1, 1.7), (.8, 2), (.2, 2), (0, 1.75)]],
          '4': [[(.75, 2), (.75, 0), (0, 1.4), (1, 1.4)]], '5': [[(.95, 0), (.1, 0), (.05, .9), (.75, .8), (1, 1.1), (1, 1.65), (.8, 2), (.2, 2), (0, 1.75)]], '6': [[(.9, .1), (.6, 0), (.25, .1), (0, .6), (0, 1.7), (.2, 2), (.8, 2), (1, 1.7), (1, 1.2), (.8, .9), (.2, .9), (0, 1.2)]],
          '7': [[(0, 0), (1, 0), (.4, 2)]], '8': [[(.2, .95), (0, .7), (0, .25), (.2, 0), (.8, 0), (1, .25), (1, .7), (.8, .95), (.2, .95), (0, 1.25), (0, 1.7), (.2, 2), (.8, 2), (1, 1.7), (1, 1.25), (.8, .95)]], '9': [[(1, .8), (.8, 1.1), (.2, 1.1), (0, .8), (0, .3), (.2, 0), (.8, 0), (1, .3), (1, 1.4), (.75, 1.9), (.4, 2), (.1, 1.9)]]}

class Pen:
    def __init__(self, picture): self.a = picture.a
    def _near(self, x0, y0, x1, y1, r, fill):
        H, W = self.a.shape; l, t, e, b = max(0, int(min(x0, x1) - r)), max(0, int(min(y0, y1) - r)), min(W, int(max(x0, x1) + r) + 2), min(H, int(max(y0, y1) + r) + 2)
        if e <= l or b <= t: return
        X, Y = np.arange(l, e)[None], np.arange(t, b)[:, None]; dx, dy = x1 - x0, y1 - y0; k = np.clip(((X - x0) * dx + (Y - y0) * dy) / max(1e-9, dx * dx + dy * dy), 0, 1); self.a[t:b, l:e][(X - x0 - k * dx) ** 2 + (Y - y0 - k * dy) ** 2 <= r * r] = fill
    def line(self, points, fill=255, width=1):
        for (x0, y0), (x1, y1) in zip(points, points[1:]): self._near(x0, y0, x1, y1, max(.5, width / 2), fill)
    def ellipse(self, box, fill=255): x0, y0, x1, y1 = box; self._near((x0 + x1) / 2, (y0 + y1) / 2, (x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0) / 2, fill)
    def text(self, at, words, fill=255, font=56, anchor='mm'):
        h = font * .72; w = h * .5; step = w * 1.45; x = at[0] - (step * (len(words) - 1) + w) / 2; y = at[1] - h / 2
        for c in words:
            for stroke in DIGITS[c]: self.line([(x + px * w, y + py * h / 2) for px, py in stroke], fill, h * .13)
            x += step

PIL = types.ModuleType('PIL'); PIL.Image = types.ModuleType('PIL.Image'); PIL.ImageDraw = types.ModuleType('PIL.ImageDraw'); PIL.ImageFont = types.ModuleType('PIL.ImageFont')
PIL.Image.new = lambda mode, size, colour=0: Picture(np.full((size[1], size[0]), colour, np.uint8)); PIL.Image.fromarray = lambda a: Picture(np.ascontiguousarray(a)); PIL.ImageDraw.Draw = Pen; PIL.ImageFont.load_default = lambda size=56: size
sys.modules.update({'PIL': PIL, 'PIL.Image': PIL.Image, 'PIL.ImageDraw': PIL.ImageDraw, 'PIL.ImageFont': PIL.ImageFont})
