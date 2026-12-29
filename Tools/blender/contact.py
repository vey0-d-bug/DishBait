"""Contact sheet: blender -b --python contact.py -- out.jpg cell cols file ..."""
import sys, numpy as np, OpenImageIO as oi
a = sys.argv[sys.argv.index('--') + 1:]; c, n = int(a[1]), int(a[2]); fs = a[3:]; rows = -(-len(fs) // n); S = np.zeros((rows * c, n * c, 3), np.float32)
for i, f in enumerate(fs):
    b = oi.ImageBuf(f); s = b.spec(); k = c / max(s.width, s.height); w, h = max(1, int(s.width * k)), max(1, int(s.height * k)); q = oi.ImageBufAlgo.resize(b, roi=oi.ROI(0, w, 0, h, 0, 1, 0, s.nchannels)); p = q.get_pixels(oi.FLOAT); p = p.reshape(h, w, -1); p = p[..., :3] if p.shape[2] >= 3 else np.repeat(p[..., :1], 3, 2); y, x = i // n * c, i % n * c; S[y:y + h, x:x + w] = p
o = oi.ImageBuf(oi.ImageSpec(S.shape[1], S.shape[0], 3, oi.UINT8)); o.set_pixels(o.roi, S); o.write(a[0])
