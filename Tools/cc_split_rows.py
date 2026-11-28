# 词图集切图：已知行数，按空白谷底分行（滴流会把行连起来，不能只看整行透明）；每行按已知列数，在列边界附近找最宽的空隙切开。
# 切好的每块交给 cc_menu_assets.py one 处理（裁边、限尺寸、阴影图、登记 menu_meta.json）。
# python3 Tools/cc_split_rows.py <图> <行数> <每行列数> <名字,名字,...> [最长边]
import sys, os, subprocess, tempfile
import numpy as np
from scipy import ndimage
from PIL import Image
img, nrows, ncols, names = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4].split(',')
longest = sys.argv[5] if len(sys.argv) > 5 else '900'
assert len(names) == nrows * ncols, f'名字 {len(names)} 个，应为 {nrows * ncols}'
src = Image.open(img).convert('RGBA')
a = np.asarray(src)[..., 3] > 40; H, W = a.shape
prof = np.convolve(a.sum(1).astype(float), np.ones(15) / 15, 'same')
ys = np.where(a.any(1))[0]; top, bot = ys[0], ys[-1]
bounds = [top]
for k in range(1, nrows):
    c = int(top + (bot - top) * k / nrows); w = int((bot - top) / (nrows * 2))
    bounds.append(c - w + int(prof[c - w:c + w].argmin()))
bounds.append(bot + 1)
tmp = tempfile.mkdtemp(); n = 0
here = os.path.dirname(os.path.abspath(__file__))
for i in range(nrows):
    band = a[bounds[i]:bounds[i + 1]].any(0)
    xs = np.where(band)[0]; x0, x1 = xs[0], xs[-1]
    cuts = [0]
    for k in range(1, ncols):
        c = int(x0 + (x1 - x0) * k / ncols); w = int((x1 - x0) / (ncols * 2.5))
        best, run, bx = 0, 0, c
        for x in range(c - w, c + w):
            run = run + 1 if not band[x] else 0
            if run > best: best, bx = run, x - run // 2
        cuts.append(bx)
    cuts.append(W)
    for k in range(ncols):
        p = os.path.join(tmp, f'{n:02d}.png')
        crop = src.crop((cuts[k], bounds[i], cuts[k + 1], bounds[i + 1]))
        # 去掉贴着上 / 下边缘的小碎块（上一行 / 下一行的滴流尖、标点碎屑）
        arr = np.asarray(crop).copy(); m = arr[..., 3] > 30
        lab, nl = ndimage.label(m)
        if nl > 1:
            sizes = ndimage.sum(m, lab, range(1, nl + 1)); hh = m.shape[0]
            for j, sz in enumerate(sizes, 1):
                ys_j = np.where((lab == j).any(1))[0]
                touches = ys_j[0] <= hh * 0.08 or ys_j[-1] >= hh * 0.92
                if touches and sz < sizes.max() * 0.06: arr[lab == j, 3] = 0
        Image.fromarray(arr).save(p)
        r = subprocess.run(['python3', os.path.join(here, 'cc_menu_assets.py'), 'one', p, names[n], longest], capture_output=True, text=True)
        print(r.stdout.strip() or r.stderr.strip()[-200:]); n += 1
