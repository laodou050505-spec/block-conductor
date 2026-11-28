# 设计过的标题字（不是把字体直接描一圈）：
#   每个字母 / 汉字单独做 —— 字身做斜切推挤（野性字的拉伸感）、两侧削出尖角、字与字咬合重叠、
#   立体厚边沿 45° 推出并带侧面渐变、外面两层描边（深紫 + 白色贴纸边）、字身内部竖向渐变 + 斜向高光条、
#   底下压一层喷漆云、顶上点几处白色反光点、底边挂滴流。
#   汉字另加"喷头抖动"：轮廓按低频噪声轻微起伏，避免看起来像电脑字。
# python3 Tools/cc_title.py <输出目录>
import sys, os, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy import ndimage

OUT = sys.argv[1] if len(sys.argv) > 1 else '/tmp/cc_title'
os.makedirs(OUT, exist_ok=True)
FD = os.path.join(os.path.dirname(__file__), '..', 'ArtSource', 'Fonts')
F_EN = os.path.join(FD, 'SedgwickAveDisplay-Regular.ttf')
F_ZH = os.path.join(FD, 'ZCOOLKuaiLe-Regular.ttf')

# 配色：参考用户图 1（粉→白→蓝字身、深紫厚边）和图 5 的撞色
SCHEME = dict(
    body=((255, 128, 196), (255, 255, 255), (120, 196, 255)),   # 字身渐变：上 / 中 / 下
    side=(104, 26, 128), side_dark=(58, 12, 76),                 # 立体厚边
    ink=(28, 12, 44), paper=(255, 255, 255),                     # 外描边两层
    hi=(255, 255, 255),
    cloud=((126, 232, 196), (255, 226, 92)),                     # 底下的喷漆云
)

def glyph_mask(ch, font_path, size, rnd, shear=0.18, wobble=2.0):
    """单个字的实心形状：渲染 → 斜切 → 轮廓轻微起伏（手喷的抖动）"""
    f = ImageFont.truetype(font_path, size)
    bb = f.getbbox(ch)
    pad = int(size * 0.35)
    w, h = bb[2] - bb[0] + pad * 2, bb[3] - bb[1] + pad * 2
    im = Image.new('L', (w, h), 0)
    ImageDraw.Draw(im).text((pad - bb[0], pad - bb[1]), ch, font=f, fill=255)
    # 斜切：上宽下窄（野性字的那种冲劲）
    sh = shear * (1 + rnd.uniform(-0.25, 0.25))
    im = im.transform((int(w + abs(sh) * h), h), Image.AFFINE, (1, sh, -sh * h if sh > 0 else 0, 0, 1, 0), resample=Image.BICUBIC)
    a = np.asarray(im).astype(np.float64) / 255
    if wobble > 0:
        # 轮廓起伏：用低频噪声扰动距离场
        d = ndimage.distance_transform_edt(a > 0.5) - ndimage.distance_transform_edt(a <= 0.5)
        n = ndimage.gaussian_filter(np.random.default_rng(rnd.randrange(1 << 30)).standard_normal(a.shape), size * 0.06)
        n /= (np.abs(n).max() + 1e-9)
        a = ((d + n * wobble * size * 0.012) > 0).astype(np.float64)
    im = Image.fromarray((a * 255).astype(np.uint8))
    bb2 = im.getbbox()
    return im.crop(bb2) if bb2 else im

def layout(text, font_path, size, rnd, overlap=0.1, jitter_y=0.07, jitter_s=0.1):
    """排一行：每字大小 / 上下错落随机，字与字咬合重叠"""
    gs = []
    for ch in text:
        if ch == ' ':
            gs.append(None); continue
        s = int(size * (1 + rnd.uniform(-jitter_s, jitter_s)))
        gs.append((glyph_mask(ch, font_path, s, rnd), rnd.uniform(-jitter_y, jitter_y) * size))
    W = sum(int(g[0].width * (1 - overlap)) if g else int(size * 0.3) for g in gs) + size
    H = int(size * 1.9)
    canvas = Image.new('L', (W, H), 0)
    x = int(size * 0.3)
    for g in gs:
        if g is None:
            x += int(size * 0.3); continue
        im, dy = g
        y = int(H / 2 - im.height / 2 + dy)
        cur = canvas.crop((x, max(0, y), x + im.width, max(0, y) + im.height))
        canvas.paste(Image.fromarray(np.maximum(np.asarray(cur), np.asarray(im))), (x, max(0, y)))
        x += int(im.width * (1 - overlap))
    bb = canvas.getbbox()
    return canvas.crop((max(0, bb[0] - 4), max(0, bb[1] - 4), bb[2] + 4, bb[3] + 4)) if bb else canvas

def vgrad(h, w, c0, c1, c2):
    t = np.linspace(0, 1, h)[:, None, None]
    a, b, c = [np.array(x, dtype=np.float64)[None, None, :] for x in (c0, c1, c2)]
    up = a + (b - a) * np.clip(t * 2, 0, 1)
    dn = b + (c - b) * np.clip(t * 2 - 1, 0, 1)
    return np.where(t < 0.5, up, dn) * np.ones((1, w, 1))

def render_line(text, font_path, size, seed, S=SCHEME, drips=True, cloud=True, tilt=-3.5):
    rnd = random.Random(seed)
    m = layout(text, font_path, size, rnd)
    ext = max(5, size // 11)                       # 立体厚边推出的距离
    ink1 = max(4, size // 22)                      # 深色描边
    ink2 = max(4, size // 26)                      # 白色贴纸边
    pad = ext + ink1 + ink2 + int(size * 0.45)
    W, H = m.width + pad * 2, m.height + pad * 2
    base = Image.new('L', (W, H), 0); base.paste(m, (pad, pad))
    if tilt: base = base.rotate(tilt, resample=Image.BICUBIC)
    body = np.asarray(base) > 127

    out = np.zeros((H, W, 4), np.float64)
    def paint(mask, rgb):
        a = mask.astype(np.float64)
        rgb = rgb if isinstance(rgb, np.ndarray) else np.broadcast_to(np.array(rgb, dtype=np.float64), (H, W, 3))
        out[..., :3] = out[..., :3] * (1 - a[..., None]) + rgb * a[..., None]
        out[..., 3] = np.maximum(out[..., 3], a)

    # 1) 底下的喷漆云
    if cloud:
        yy, xx = np.mgrid[0:H, 0:W]
        xs = np.where(body.any(0))[0]; x0b, x1b = (xs.min(), xs.max()) if len(xs) else (0, W)
        ys0 = np.where(body.any(1))[0]; y0b, y1b = (ys0.min(), ys0.max()) if len(ys0) else (0, H)
        for k in range(10):
            cx = rnd.uniform(x0b, x1b); cy = rnd.uniform(y0b, y1b)
            r = rnd.uniform(0.3, 0.46) * (y1b - y0b)
            d = np.sqrt(((xx - cx) / (r * rnd.uniform(1.1, 1.8))) ** 2 + ((yy - cy) / r) ** 2)
            a = np.clip(1 - d, 0, 1) ** 0.5
            col = S['cloud'][k % 2]
            out[..., :3] = out[..., :3] * (1 - a[..., None]) + np.array(col, dtype=np.float64)[None, None, :] * a[..., None]
            out[..., 3] = np.maximum(out[..., 3], a)
        grain = ndimage.gaussian_filter(np.random.default_rng(seed).random((H, W)), 2.0)
        out[..., 3] *= np.clip(0.8 + (grain - 0.5) * 1.1, 0, 1)

    # 2) 立体厚边（沿 45° 推出）+ 外两层描边
    side = np.zeros_like(body)
    for k in range(1, ext + 1):
        side |= np.roll(np.roll(body, k, 0), k, 1)
    side &= ~body
    solid = body | side
    e1 = ndimage.binary_dilation(solid, iterations=ink1) & ~solid
    e2 = ndimage.binary_dilation(solid, iterations=ink1 + ink2) & ~solid & ~e1
    paint(e2, S['paper'])
    paint(e1, S['ink'])
    sg = vgrad(H, W, tuple(min(255, c * 1.5) for c in S['side']), S['side'], S['side_dark'])
    paint(side, sg)

    # 3) 字身渐变（只在字的上下范围内做，保证每个字颜色过渡一致）
    ys = np.where(body.any(1))[0]
    y0, y1 = (ys.min(), ys.max()) if len(ys) else (0, H - 1)
    g = np.zeros((H, W, 3)); g[y0:y1 + 1] = vgrad(y1 - y0 + 1, W, *S['body'])
    paint(body, g)

    # 4) 字身内侧细描线 + 斜向高光条 + 白点反光
    inner = body & ~ndimage.binary_erosion(body, iterations=max(2, size // 55))
    paint(inner, S['ink'])
    core = ndimage.binary_erosion(body, iterations=max(3, size // 26))
    yy, xx = np.mgrid[0:H, 0:W]
    xs_ = np.where(body.any(0))[0]; x0g = xs_.min() if len(xs_) else 0
    # 高光：字身上部一条斜亮带（宽度约字高的 1/6），像喷罐扫过的一道
    band = (yy + xx * 0.35) - (y0 + (y1 - y0) * 0.3 + x0g * 0.35)
    stripe = core & (np.abs(band) < (y1 - y0) * 0.085)
    paint(stripe, S['hi'])
    for _ in range(max(3, len(text))):
        cy_, cx_ = rnd.randrange(y0, max(y0 + 1, y1)), rnd.randrange(0, W)
        if not core[cy_, cx_]: continue
        r = rnd.uniform(0.012, 0.03) * size
        paint(((xx - cx_) ** 2 + (yy - cy_) ** 2 <= r * r) & core, S['hi'])

    # 5) 滴流
    if drips:
        cols = np.where(body.any(0))[0]
        for _ in range(len(text) + 3):
            if not len(cols): break
            x = int(rnd.choice(cols)); col = np.where(body[:, x])[0]
            if not len(col): continue
            yb = col.max(); ln = int(rnd.uniform(0.1, 0.3) * size); wd = max(3, size // 48)
            dr = (np.abs(xx - x) <= wd // 2) & (yy >= yb - 2) & (yy <= min(H - 1, yb + ln))
            dr |= (xx - x) ** 2 + (yy - min(H - 1, yb + ln)) ** 2 <= (wd * 0.95) ** 2
            paint(ndimage.binary_dilation(dr, iterations=max(2, size // 70)) & ~solid, S['ink'])
            paint(dr, S['body'][2])

    rgba = np.zeros((H, W, 4), np.uint8)
    rgba[..., :3] = np.clip(out[..., :3], 0, 255).astype(np.uint8)
    rgba[..., 3] = (np.clip(out[..., 3], 0, 1) * 255).astype(np.uint8)
    im = Image.fromarray(rgba)
    bb = im.getbbox()
    return im.crop(bb) if bb else im

def stack(ims, overlap=0.12, shift=0.04):
    """英文大字 + 中文副标题竖排，上下咬合、左右错开"""
    W = max(i.width for i in ims)
    H = sum(i.height for i in ims) - int(overlap * sum(i.height for i in ims[1:]))
    out = Image.new('RGBA', (int(W * 1.15), H + 40), (0, 0, 0, 0))
    y = 0
    for k, i in enumerate(ims):
        # 按不透明像素的重心对齐，避免喷漆云把字推偏
        a = np.asarray(i)[..., 3]
        cols = np.where((a > 160).any(0))[0]
        cx_i = (cols.min() + cols.max()) / 2 if len(cols) else i.width / 2
        x = int(out.width / 2 - cx_i + (shift * W if k % 2 else -shift * W * 0.3))
        out.alpha_composite(i, (max(0, x), y))
        y += i.height - int(i.height * overlap)
    bb = out.getbbox()
    return out.crop(bb) if bb else out

if __name__ == '__main__':
    # 不要底下那团喷漆云：封面上会盖住城市，游戏里也会和场景内容抢
    en = render_line('BLOCK CONDUCTOR', F_EN, 230, 7, tilt=-3.5, cloud=False)
    zh = render_line('街口指挥家', F_ZH, 150, 13, tilt=2.5, cloud=False)
    title = stack([en, zh])
    title.save(os.path.join(OUT, 'title_main.png'))
    print('title_main', title.size)
    # 单独一版：只有英文（横幅用）、只有中文（方版用）
    en.save(os.path.join(OUT, 'title_en_only.png')); print('title_en_only', en.size)
    zh2 = render_line('街口指挥家', F_ZH, 240, 21, tilt=-2)
    zh2.save(os.path.join(OUT, 'title_zh_only.png')); print('title_zh_only', zh2.size)
