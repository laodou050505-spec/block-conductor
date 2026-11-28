# 涂鸦字（参考 11-24 用户图 1 的大字涂鸦：字身渐变 + 深色立体厚边 + 白色高光 + 喷漆底云 + 滴流 + 喷溅点），
# 中英文都用真实字体渲染再加涂鸦处理，所以中文字一定正确、可读；字逐个错落（大小 / 倾斜 / 上下）不是规整排版。
# 用法：python3 Tools/cc_graffiti_text.py <输出目录>        （按 JOBS 生成全部界面字）
import sys, os, math, random, json
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops
from scipy import ndimage

OUT = sys.argv[1] if len(sys.argv) > 1 else '/tmp/cc_gtext'
os.makedirs(OUT, exist_ok=True)
FD = os.path.join(os.path.dirname(__file__), '..', 'ArtSource', 'Fonts')
FONT_EN = os.path.join(FD, 'SedgwickAveDisplay-Regular.ttf')
FONT_EN2 = os.path.join(FD, 'Bungee-Regular.ttf')
FONT_ZH = os.path.join(FD, 'ZCOOLKuaiLe-Regular.ttf')

# 配色方案（每套 = 字身渐变上 / 中 / 下、立体边、外描边、底云两色、高光）——只用几种撞色（参考图 5 的朋克海报）
SCHEMES = {
    'candy':  dict(top=(255, 150, 200), mid=(255, 255, 255), bot=(150, 200, 255), side=(92, 24, 110), line=(40, 12, 52), cloud=((120, 230, 190), (255, 230, 90)), hi=(255, 255, 255)),
    'lime':   dict(top=(225, 255, 80), mid=(255, 255, 210), bot=(120, 230, 120), side=(30, 70, 110), line=(16, 24, 48), cloud=((255, 95, 162), (142, 92, 247)), hi=(255, 255, 255)),
    'fire':   dict(top=(255, 235, 90), mid=(255, 160, 60), bot=(255, 70, 90), side=(90, 20, 60), line=(40, 10, 30), cloud=((33, 199, 192), (142, 92, 247)), hi=(255, 250, 220)),
    'ice':    dict(top=(210, 255, 255), mid=(120, 230, 255), bot=(90, 120, 255), side=(40, 24, 110), line=(18, 12, 50), cloud=((255, 95, 162), (255, 210, 63)), hi=(255, 255, 255)),
    'hot':    dict(top=(255, 120, 200), mid=(255, 60, 140), bot=(170, 40, 200), side=(50, 10, 70), line=(25, 5, 35), cloud=((255, 210, 63), (33, 199, 192)), hi=(255, 230, 245)),
    'red':    dict(top=(255, 120, 110), mid=(240, 50, 70), bot=(190, 20, 60), side=(70, 10, 30), line=(30, 5, 15), cloud=((255, 210, 63), (255, 255, 255)), hi=(255, 230, 230)),
}

def mask_of_text(text, font_path, size, rnd, jitter=True):
    """逐字渲染：每个字随机大小 ±10%、倾斜 ±8°、上下错 ±8%，字间轻微重叠（涂鸦字是挤在一起的）"""
    glyphs = []
    for ch in text:
        if ch == ' ':
            glyphs.append(None); continue
        f = ImageFont.truetype(font_path, int(size * (1 + (rnd.uniform(-0.1, 0.12) if jitter else 0))))
        bb = f.getbbox(ch)
        w, h = bb[2] - bb[0] + 40, bb[3] - bb[1] + 40
        im = Image.new('L', (w, h), 0)
        ImageDraw.Draw(im).text((20 - bb[0], 20 - bb[1]), ch, font=f, fill=255)
        if jitter: im = im.rotate(rnd.uniform(-8, 8), resample=Image.BICUBIC, expand=True)
        glyphs.append((im, rnd.uniform(-0.08, 0.08) * size if jitter else 0))
    total = sum((g[0].width - 40 - size * 0.06) if g else size * 0.35 for g in glyphs) + 80
    H = int(size * 1.6)
    canvas = Image.new('L', (int(total + size), H), 0)
    x = 40
    for g in glyphs:
        if g is None: x += size * 0.35; continue
        im, dy = g
        canvas.paste(Image.new('L', im.size, 255), (int(x), int(H / 2 - im.height / 2 + dy)), im)
        x += im.width - 40 - size * 0.06
    bb = canvas.getbbox()
    return canvas.crop((max(0, bb[0] - 10), max(0, bb[1] - 10), bb[2] + 10, bb[3] + 10)) if bb else canvas

def grad(h, w, a, b, c):
    t = np.linspace(0, 1, h)[:, None]
    def lerp(p, q, k): return np.array(p)[None, None, :] * (1 - k[..., None]) + np.array(q)[None, None, :] * k[..., None]
    top = lerp(a, b, np.clip(t * 2, 0, 1) * np.ones((1, w)))
    bot = lerp(b, c, np.clip(t * 2 - 1, 0, 1) * np.ones((1, w)))
    return np.where(t[..., None] < 0.5, top, bot)

def graffiti_word(text, scheme='candy', size=220, seed=1, zh=None, cloud=True, drips=True, splats=True, tilt=-4, font=None):
    """返回 RGBA 图：一个涂鸦字块"""
    rnd = random.Random(seed)
    S = SCHEMES[scheme]
    fp = font or (FONT_ZH if zh or any('一' <= ch <= '鿿' for ch in text) else FONT_EN)
    m = mask_of_text(text, fp, size, rnd)
    pad = int(size * 0.55)
    W, H = m.width + pad * 2, m.height + pad * 2
    base = Image.new('L', (W, H), 0); base.paste(m, (pad, pad))
    if tilt: base = base.rotate(tilt, resample=Image.BICUBIC)
    A = np.asarray(base).astype(np.float64) / 255
    fill = A > 0.5
    # 粗化一点（涂鸦字身胖）
    body = ndimage.binary_dilation(fill, iterations=max(2, size // 40))
    ext = max(4, size // 14)
    # 立体厚边：往右下推 ext 像素的累积
    side = np.zeros_like(body)
    for k in range(1, ext + 1): side |= np.roll(np.roll(body, k, 0), k, 1)
    side &= ~body
    outline_src = body | side
    outline = ndimage.binary_dilation(outline_src, iterations=max(3, size // 26)) & ~outline_src
    out = np.zeros((H, W, 4))
    # 底云：两色喷漆团（软边），在字的后面
    if cloud:
        cl = np.zeros((H, W, 4))
        for k in range(9):
            cx = rnd.uniform(0.15, 0.85) * W; cy = rnd.uniform(0.3, 0.7) * H; r = rnd.uniform(0.18, 0.32) * H
            yy, xx = np.mgrid[0:H, 0:W]
            d = np.sqrt(((xx - cx) / (r * rnd.uniform(1.2, 2.2))) ** 2 + ((yy - cy) / r) ** 2)
            a = np.clip(1 - d, 0, 1) ** 0.6
            col = S['cloud'][k % 2]
            cl[..., :3] = cl[..., :3] * (1 - a[..., None]) + np.array(col)[None, None, :] * a[..., None]
            cl[..., 3] = np.maximum(cl[..., 3], a * 0.92)
        noise = ndimage.gaussian_filter(np.random.default_rng(seed).random((H, W)), 2)
        cl[..., 3] *= np.clip(0.75 + (noise - 0.5) * 1.4, 0, 1)            # 喷漆颗粒感
        out = cl
    def paint(mask, rgb):
        a = mask.astype(np.float64)
        rgb = np.broadcast_to(np.array(rgb, dtype=np.float64), (H, W, 3)) if not isinstance(rgb, np.ndarray) else rgb
        out[..., :3] = out[..., :3] * (1 - a[..., None]) + rgb * a[..., None]
        out[..., 3] = np.maximum(out[..., 3], a)
    paint(outline, S['line'])
    # 立体边：上浅下深
    sg = grad(H, W, tuple(min(255, c * 1.6) for c in S['side']), S['side'], tuple(c * 0.6 for c in S['side']))
    paint(side, sg)
    # 字身渐变
    ys = np.where(body.any(1))[0]; y0, y1 = (ys.min(), ys.max()) if len(ys) else (0, H)
    g = np.zeros((H, W, 3)); gg = grad(max(1, y1 - y0 + 1), W, S['top'], S['mid'], S['bot']); g[y0:y1 + 1] = gg
    paint(body, g)
    # 内描线（字身内侧一圈深色细线，像马克笔勾边）
    inner = body & ~ndimage.binary_erosion(body, iterations=max(1, size // 70))
    paint(inner, S['line'])
    # 高光：字身左上内侧的白色短线（距离场的左上偏移）
    hl = body & ~np.roll(np.roll(body, size // 22, 0), size // 22, 1)
    hl &= ~ndimage.binary_erosion(hl, iterations=1) | (rnd.random() < 2)
    core = ndimage.binary_erosion(body, iterations=max(2, size // 30))
    hl2 = core & ~np.roll(np.roll(core, size // 40 + 1, 0), size // 40 + 1, 1)
    paint(hl2 & (np.random.default_rng(seed + 1).random((H, W)) < 1.0) & (np.mgrid[0:H, 0:W][1] % 97 < 60), S['hi'])
    # 滴流：从字身底边往下挂
    if drips:
        cols = np.where(body.any(0))[0]
        for _ in range(int(len(text) * 1.2) + 2):
            if len(cols) == 0: break
            x = int(rnd.choice(cols)); col = np.where(body[:, x])[0]
            if len(col) == 0: continue
            yb = col.max(); ln = int(rnd.uniform(0.12, 0.35) * size); wd = max(3, size // 45)
            yy, xx = np.mgrid[0:H, 0:W]
            drip = (np.abs(xx - x) <= wd // 2) & (yy >= yb - 2) & (yy <= min(H - 1, yb + ln))
            drip |= ((xx - x) ** 2 + (yy - min(H - 1, yb + ln)) ** 2) <= (wd * 0.9) ** 2
            paint(ndimage.binary_dilation(drip, iterations=max(2, size // 70)) & ~body, S['line'])
            paint(drip, S['bot'])
    # 喷溅点
    if splats:
        for _ in range(int(14 + len(text) * 3)):
            yy, xx = np.mgrid[0:H, 0:W]
            cx, cy = rnd.uniform(0.05, 0.95) * W, rnd.uniform(0.1, 0.9) * H; r = rnd.uniform(0.004, 0.016) * H * 2
            dot = (xx - cx) ** 2 + (yy - cy) ** 2 <= r * r
            if (dot & outline_src).any(): continue
            paint(dot, S['line'] if rnd.random() < 0.6 else S['cloud'][0])
    img = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8) if out.max() > 1.5 else (np.clip(out, 0, 1) * 255).astype(np.uint8), 'RGBA') if False else None
    rgba = np.zeros((H, W, 4), np.uint8)
    rgba[..., :3] = np.clip(out[..., :3], 0, 255).astype(np.uint8)
    rgba[..., 3] = (np.clip(out[..., 3], 0, 1) * 255).astype(np.uint8)
    im = Image.fromarray(rgba)
    bb = im.getbbox()
    return im.crop(bb) if bb else im

def stack(words, gap=0.05):
    """几块字竖着叠（中文主标题 + 英文副标题之类），每块左右错开一点"""
    W = max(w.width for w in words); H = sum(w.height for w in words) + int(gap * W * (len(words) - 1))
    out = Image.new('RGBA', (W + 60, H), (0, 0, 0, 0)); y = 0
    for i, w in enumerate(words):
        x = (W - w.width) // 2 + (30 if i % 2 else -10) + 30
        out.alpha_composite(w, (max(0, x), y)); y += w.height + int(gap * W) - int(w.height * 0.18)
    return out.crop(out.getbbox())

# 界面字：(文件名, [(文字, 方案, 字号)], 种子)。中英各一张（中文界面用 _zh，英文界面用 _en）
JOBS = [
    ('title_zh', [('街口指挥家', 'candy', 300), ('BLOCK CONDUCTOR', 'ice', 120)], 3),
    ('title_en', [('BLOCK', 'candy', 300), ('CONDUCTOR', 'candy', 230), ('街口指挥家', 'ice', 110)], 5),
    ('bonk_zh', [('砰！', 'fire', 260)], 11), ('bonk_en', [('BONK!', 'fire', 240)], 12),
    ('letgo_zh', [('该放行了！', 'hot', 180)], 13), ('letgo_en', [("LET 'EM GO!", 'hot', 170)], 14),
    ('holdup_zh', [('等一下', 'lime', 170)], 15), ('holdup_en', [('HOLD UP', 'lime', 170)], 16),
    ('greenwave_zh', [('绿波！', 'lime', 200)], 17), ('greenwave_en', [('GREEN WAVE!', 'lime', 170)], 18),
    ('fresh_zh', [('漂亮！', 'candy', 260)], 19), ('fresh_en', [('FRESH!', 'candy', 260)], 20),
    ('dope_zh', [('太顺了！', 'ice', 240)], 21), ('dope_en', [('DOPE!', 'ice', 260)], 22),
    ('jam_zh', [('要堵死了！', 'red', 180)], 23), ('jam_en', [('JAMMED!', 'red', 190)], 24),
    ('siren_zh', [('救护车来了！', 'red', 170)], 25), ('siren_en', [('SIREN!', 'red', 200)], 26),
    ('win_zh', [('通关！', 'candy', 280)], 27), ('win_en', [('CLEARED!', 'candy', 240)], 28),
    ('lose_zh', [('再来一次', 'hot', 220)], 29), ('lose_en', [('TRY AGAIN', 'hot', 200)], 30),
    ('start_zh', [('开始', 'lime', 220)], 31), ('start_en', [('START', 'lime', 220)], 32),
    ('next_zh', [('下一关', 'lime', 200)], 33), ('next_en', [('NEXT', 'lime', 220)], 34),
    ('retry_zh', [('重来', 'hot', 220)], 35), ('retry_en', [('RETRY', 'hot', 220)], 36),
    ('menu_zh', [('选关', 'ice', 220)], 37), ('menu_en', [('LEVELS', 'ice', 200)], 38),
    ('lang_zh', [('English', 'fire', 170)], 39), ('lang_en', [('中文', 'fire', 200)], 40),
    ('ch1_zh', [('第一章 单路口', 'candy', 150)], 41), ('ch1_en', [('CH.1 ONE CORNER', 'candy', 130)], 42),
    ('ch2_zh', [('第二章 一条街', 'lime', 150)], 43), ('ch2_en', [('CH.2 MAIN STREET', 'lime', 130)], 44),
    ('ch3_zh', [('第三章 街区', 'ice', 150)], 45), ('ch3_en', [('CH.3 THE BLOCKS', 'ice', 130)], 46),
]

if __name__ == '__main__':
    only = sys.argv[2].split(',') if len(sys.argv) > 2 else None
    meta = {}
    for name, words, seed in JOBS:
        if only and name not in only: continue
        ims = [graffiti_word(t, sch, sz, seed + i * 7, tilt=(-4 if i % 2 == 0 else 3)) for i, (t, sch, sz) in enumerate(words)]
        im = stack(ims) if len(ims) > 1 else ims[0]
        s = min(1, 1600 / max(im.size))
        if s < 1: im = im.resize((int(im.width * s), int(im.height * s)), Image.LANCZOS)
        im.save(os.path.join(OUT, f'gt_{name}.png'))
        meta[name] = dict(w=im.width, h=im.height)
        print(name, im.size, flush=True)
    json.dump(meta, open(os.path.join(OUT, 'gtext.json'), 'w'), indent=1)
