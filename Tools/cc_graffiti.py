# 涂鸦贴片切分：生成的透明底贴片图（一张图上排着 9–12 块）→ 找出每一块的范围 → 图集 + UV 清单（Unity 用整张图当图集）。
# 壁画：按需要裁边、缩到 1024 长边。
# python3 Tools/cc_graffiti.py ArtSource/Graffiti
import sys, os, json
import numpy as np
from PIL import Image, ImageFilter
from scipy import ndimage

ROOT = sys.argv[1] if len(sys.argv) > 1 else 'ArtSource/Graffiti'
RAW = os.path.join(ROOT, 'raw')
SHEETS = {'pieces_letters': 'letters', 'pieces_characters': 'characters', 'tags_posters': 'tags'}
# 壁画裁剪（相对宽高的 0–1 范围，去掉画进来的真实墙边 / 窗户）
MURAL_CROP = {'mural_tall_h': (0.0, 0.0, 1.0, 0.74), 'mural_square_i': (0.0, 0.035, 1.0, 0.95)}      # h 底部四分之一是褪色旧标记（缩到墙上一片灰）、i 上下露出墙沿和地面 → 裁掉

def pieces(name):
    im = Image.open(os.path.join(RAW, name + '.png')).convert('RGBA')
    W, H = im.size
    a = np.asarray(im)[..., 3]
    # 原分辨率做连通区域（缩小会把块与块之间几十像素的窄缝抹掉），只膨胀 2 像素把贴着本体的滴流连上
    mask = ndimage.binary_dilation(a > 24, iterations=2)
    lab, n = ndimage.label(mask)
    out = []
    for sl in ndimage.find_objects(lab):
        y0, y1, x0, x1 = sl[0].start, sl[0].stop, sl[1].start, sl[1].stop
        if (x1 - x0) * (y1 - y0) < (W * H) * 0.002: continue          # 碎点
        # 回到原图收紧边界（膨胀会多出一圈）
        sub = a[max(0, y0 - 8):min(H, y1 + 8), max(0, x0 - 8):min(W, x1 + 8)] > 24
        ys, xs = np.nonzero(sub)
        if len(xs) == 0: continue
        ox, oy = max(0, x0 - 8), max(0, y0 - 8)
        bx0, bx1, by0, by1 = ox + xs.min() - 4, ox + xs.max() + 5, oy + ys.min() - 4, oy + ys.max() + 5
        bx0, by0 = max(0, bx0), max(0, by0); bx1, by1 = min(W, bx1), min(H, by1)
        # UV：Unity 的 v 从下往上
        out.append(dict(u0=bx0 / W, v0=1 - by1 / H, u1=bx1 / W, v1=1 - by0 / H, aspect=(bx1 - bx0) / (by1 - by0)))
    # 小块（面积 < 最大块的 12%）并进最近的大块：滴流、闪光这类离开主体的小东西
    if out:
        big = max((r['u1'] - r['u0']) * (r['v1'] - r['v0']) for r in out)
        mains = [r for r in out if (r['u1'] - r['u0']) * (r['v1'] - r['v0']) >= big * 0.12]
        for r in out:
            if r in mains: continue
            cx, cy = (r['u0'] + r['u1']) / 2, (r['v0'] + r['v1']) / 2
            m = min(mains, key=lambda q: max(q['u0'] - cx, 0, cx - q['u1']) ** 2 + max(q['v0'] - cy, 0, cy - q['v1']) ** 2)
            m['u0'], m['v0'], m['u1'], m['v1'] = min(m['u0'], r['u0']), min(m['v0'], r['v0']), max(m['u1'], r['u1']), max(m['v1'], r['v1'])
        for m in mains: m['aspect'] = (m['u1'] - m['u0']) * W / ((m['v1'] - m['v0']) * H)
        out = mains
    out.sort(key=lambda r: (-r['v1'], r['u0']))
    return im, out

def spray_edges(im, seed=1):
    """壁画边缘做成喷出来的样子：边界往里随机起伏 + 喷雾飞点 + 底边流漆。返回 RGBA（透明度 0/1 为主，Unity 用 alpha 裁切）"""
    rnd = np.random.default_rng(seed)
    W, H = im.size
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float64)
    m = 0.035 * min(W, H)
    # 到四边的距离（像素），加低频噪声让边界起伏
    d = np.minimum.reduce([xx, W - 1 - xx, yy, H - 1 - yy])
    noise = ndimage.gaussian_filter(rnd.standard_normal((H, W)), 18)
    noise = noise / (np.abs(noise).max() + 1e-9)
    edge = d - m - noise * m * 0.9
    a = (edge > 0).astype(np.float64)
    # 喷雾飞点：边界外 1.2m 范围内的稀疏小点
    halo = (edge > -m * 1.2) & (edge <= 0)
    speck = (rnd.random((H, W)) < 0.10 * (1 + edge / (m * 1.2))) & halo
    speck = ndimage.binary_dilation(speck, iterations=1)
    a = np.maximum(a, speck.astype(np.float64))
    # 流漆：底边往下挂几道（颜色取上方边缘的颜色）
    rgb = np.asarray(im).astype(np.uint8).copy()
    bottom = H - 1 - m
    for _ in range(int(W / 55)):
        x = int(rnd.uniform(0.08, 0.92) * W); wd = int(rnd.uniform(3, 7)); ln = rnd.uniform(0.4, 1.0) * m * 1.3
        y0 = int(bottom - m * 0.6); y1 = min(H - 2, int(bottom + ln))
        col = rgb[max(0, y0 - 6), x]
        for y in range(y0, y1):
            rgb[y, max(0, x - wd // 2):x + wd // 2 + 1] = col
            a[y, max(0, x - wd // 2):x + wd // 2 + 1] = 1
        r = wd // 2 + 2                                    # 滴头圆一点
        a[max(0, y1 - r):y1 + r, max(0, x - r):x + r] = np.maximum(a[max(0, y1 - r):y1 + r, max(0, x - r):x + r],
            ((yy[max(0, y1 - r):y1 + r, max(0, x - r):x + r] - y1) ** 2 + (xx[max(0, y1 - r):y1 + r, max(0, x - r):x + r] - x) ** 2 < r * r).astype(np.float64))
        rgb[max(0, y1 - r):y1 + r, max(0, x - r):x + r][a[max(0, y1 - r):y1 + r, max(0, x - r):x + r] > 0] = col
    out = np.dstack([rgb, (a * 255).astype(np.uint8)])
    return Image.fromarray(out)

def main():
    os.makedirs(ROOT, exist_ok=True)
    manifest = dict(sheets=[], murals=[])
    for name, cat in SHEETS.items():
        p = os.path.join(RAW, name + '.png')
        if not os.path.exists(p): continue
        im, rects = pieces(name)
        im.save(os.path.join(ROOT, f'g_{cat}.png'))
        manifest['sheets'].append(dict(name=f'g_{cat}', category=cat, pieces=rects))
        print(cat, len(rects), '块')
    for f in sorted(os.listdir(RAW)):
        if not f.startswith('mural_') or not f.endswith('.png'): continue
        nm = f[:-4]
        im = Image.open(os.path.join(RAW, f)).convert('RGB')
        if nm in MURAL_CROP:
            x0, y0, x1, y1 = MURAL_CROP[nm]; W, H = im.size
            im = im.crop((int(x0 * W), int(y0 * H), int(x1 * W), int(y1 * H)))
        s = 1024 / max(im.size)
        im = im.resize((int(im.width * s), int(im.height * s)), Image.LANCZOS)
        spray_edges(im, seed=sum(map(ord, nm))).save(os.path.join(ROOT, f'g_{nm}.png'))
        manifest['murals'].append(dict(name=f'g_{nm}', aspect=im.width / im.height))
        print(nm, im.size)
    json.dump(manifest, open(os.path.join(ROOT, 'graffiti.json'), 'w'), indent=1)
    # 检查图：每块画框
    from PIL import ImageDraw
    for sh in manifest['sheets']:
        im = Image.open(os.path.join(ROOT, sh['name'] + '.png')).convert('RGBA'); W, H = im.size
        bg = Image.new('RGBA', im.size, (110, 110, 120, 255)); bg.alpha_composite(im); d = ImageDraw.Draw(bg)
        for i, r in enumerate(sh['pieces']):
            d.rectangle([r['u0'] * W, (1 - r['v1']) * H, r['u1'] * W, (1 - r['v0']) * H], outline=(0, 255, 0, 255), width=4)
            d.text((r['u0'] * W + 6, (1 - r['v1']) * H + 4), str(i), fill=(255, 255, 255, 255))
        bg.convert('RGB').resize((W // 2, H // 2)).save(f'/tmp/cc_dbg/{sh["name"]}_check.png')

main()
