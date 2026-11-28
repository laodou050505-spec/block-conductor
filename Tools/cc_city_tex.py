# 城市贴图：砖墙（近白色，Unity 里按楼染色）、屋顶油毡、人行道方砖、柏油。都是可平铺的。
# python3 Tools/cc_city_tex.py ArtSource/CityTex
import sys, os, random
from PIL import Image, ImageDraw, ImageFilter
OUT = sys.argv[1] if len(sys.argv) > 1 else '/tmp/cc_city_tex'
os.makedirs(OUT, exist_ok=True)
S = 512

def brick():
    """顺砖错缝：8 块 × 16 行；砖面有轻微色差和磕角，灰缝略凹（深一点）。卡通比例：砖比真实的大"""
    rnd = random.Random(3)
    img = Image.new('RGB', (S, S), (168, 160, 156)); d = ImageDraw.Draw(img)
    rows, cols = 16, 8
    bh, bw, m = S / rows, S / cols, 4
    for r in range(rows):
        off = (bw / 2) if r % 2 else 0
        for c in range(-1, cols + 1):
            x0 = c * bw + off + m / 2; x1 = x0 + bw - m
            y0 = r * bh + m / 2; y1 = y0 + bh - m
            v = rnd.randint(-14, 10)
            col = (236 + v, 230 + v, 226 + v)
            d.rounded_rectangle([x0, y0, x1, y1], radius=3, fill=col)
            d.line([x0 + 3, y0 + 2, x1 - 3, y0 + 2], fill=(248, 245, 242), width=2)        # 上沿受光
            d.line([x0 + 3, y1 - 1, x1 - 3, y1 - 1], fill=(205, 198, 194), width=2)         # 下沿背光
            if rnd.random() < 0.12:                                                           # 磕角
                cx = x0 if rnd.random() < 0.5 else x1; cy = y0 if rnd.random() < 0.5 else y1
                d.ellipse([cx - 5, cy - 4, cx + 5, cy + 4], fill=(190, 182, 178))
    # 平铺：左右越界的砖已经画在两边，裁回 S×S 本身就无缝
    return img.filter(ImageFilter.GaussianBlur(0.6))

def roof():
    """屋顶油毡：一条条搭接的卷材 + 细颗粒"""
    rnd = random.Random(5)
    img = Image.new('RGB', (S, S), (92, 88, 96)); d = ImageDraw.Draw(img)
    for k in range(8):
        y = k * S / 8
        d.rectangle([0, y, S, y + 3], fill=(70, 66, 74))
    px = img.load()
    for _ in range(26000):
        x, y = rnd.randrange(S), rnd.randrange(S); v = rnd.randint(-18, 18)
        r, g, b = px[x, y]; px[x, y] = (max(0, min(255, r + v)), max(0, min(255, g + v)), max(0, min(255, b + v)))
    return img

def sidewalk():
    """人行道方砖：4×4 块，缝线 + 轻微色差"""
    rnd = random.Random(9)
    img = Image.new('RGB', (S, S), (150, 146, 150)); d = ImageDraw.Draw(img)
    n = 4; t = S / n
    for i in range(n):
        for j in range(n):
            v = rnd.randint(-8, 8)
            d.rectangle([i * t + 3, j * t + 3, (i + 1) * t - 3, (j + 1) * t - 3], fill=(214 + v, 210 + v, 214 + v))
    return img.filter(ImageFilter.GaussianBlur(0.8))

def asphalt():
    rnd = random.Random(11)
    img = Image.new('RGB', (S, S), (64, 62, 72)); px = img.load()
    for _ in range(60000):
        x, y = rnd.randrange(S), rnd.randrange(S); v = rnd.randint(-14, 22)
        r, g, b = px[x, y]; px[x, y] = (max(0, min(255, r + v)), max(0, min(255, g + v)), max(0, min(255, b + v)))
    return img.filter(ImageFilter.GaussianBlur(0.5))

for nm, fn in (('brick', brick), ('roof', roof), ('sidewalk', sidewalk), ('asphalt', asphalt)):
    fn().save(os.path.join(OUT, nm + '.png'))
print('city tex ok')

def stickers():
    """贴纸图集 4×4：圆角方块 / 圆 / 星 / 闪电 / 笑脸 / 涂鸦签名块，白色描边（贴纸的白边），不带字母（避免看起来像品牌）"""
    from PIL import ImageFont
    rnd = random.Random(21)
    img = Image.new('RGBA', (S, S), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    cols = [(255, 95, 162), (33, 199, 192), (255, 210, 63), (142, 92, 247), (155, 225, 93), (255, 140, 66), (62, 142, 247), (43, 33, 64)]
    c = S // 4
    for k in range(16):
        x0, y0 = (k % 4) * c, (k // 4) * c
        m = 10
        bx = [x0 + m, y0 + m, x0 + c - m, y0 + c - m]
        col = cols[k % len(cols)]; col2 = cols[(k * 3 + 2) % len(cols)]
        shape = k % 6
        W = (255, 255, 255, 255)
        if shape == 0:
            d.rounded_rectangle(bx, radius=18, fill=W); d.rounded_rectangle([bx[0] + 7, bx[1] + 7, bx[2] - 7, bx[3] - 7], radius=12, fill=col + (255,))
            d.rectangle([bx[0] + 22, bx[1] + 52, bx[2] - 22, bx[1] + 66], fill=col2 + (255,))
        elif shape == 1:
            d.ellipse(bx, fill=W); d.ellipse([bx[0] + 7, bx[1] + 7, bx[2] - 7, bx[3] - 7], fill=col + (255,))
            d.ellipse([bx[0] + 34, bx[1] + 34, bx[2] - 34, bx[3] - 34], fill=col2 + (255,))
        elif shape == 2:
            cx, cy, R = (bx[0] + bx[2]) / 2, (bx[1] + bx[3]) / 2, (bx[2] - bx[0]) / 2
            for rr, cc in ((R, W), (R - 8, col + (255,))):
                pts = [(cx + rr * (1 if i % 2 == 0 else 0.45) * math.cos(-math.pi / 2 + i * math.pi / 5), cy + rr * (1 if i % 2 == 0 else 0.45) * math.sin(-math.pi / 2 + i * math.pi / 5)) for i in range(10)]
                d.polygon(pts, fill=cc)
        elif shape == 3:
            pts = [(0.55, 0.0), (0.15, 0.55), (0.45, 0.55), (0.3, 1.0), (0.85, 0.38), (0.55, 0.38), (0.75, 0.0)]
            w_, h_ = bx[2] - bx[0], bx[3] - bx[1]
            P = [(bx[0] + x * w_, bx[1] + y * h_) for x, y in pts]
            lay = Image.new('L', img.size, 0); ImageDraw.Draw(lay).polygon(P, fill=255)
            img.paste(W, (0, 0), lay.filter(ImageFilter.MaxFilter(15)))     # 白边 = 形状外扩一圈
            d.polygon(P, fill=col + (255,))
        elif shape == 4:
            d.ellipse(bx, fill=W); d.ellipse([bx[0] + 7, bx[1] + 7, bx[2] - 7, bx[3] - 7], fill=(255, 210, 63, 255))
            d.ellipse([bx[0] + 34, bx[1] + 36, bx[0] + 46, bx[1] + 52], fill=(43, 33, 64, 255)); d.ellipse([bx[2] - 46, bx[1] + 36, bx[2] - 34, bx[1] + 52], fill=(43, 33, 64, 255))
            d.arc([bx[0] + 28, bx[1] + 40, bx[2] - 28, bx[3] - 24], 20, 160, fill=(43, 33, 64, 255), width=7)
        else:
            d.rounded_rectangle([bx[0], bx[1] + 18, bx[2], bx[3] - 18], radius=10, fill=W)
            d.rounded_rectangle([bx[0] + 6, bx[1] + 24, bx[2] - 6, bx[3] - 24], radius=7, fill=col + (255,))
            pts = [(bx[0] + 16 + i * 9, (bx[1] + bx[3]) / 2 + (10 if i % 2 else -10) * rnd.uniform(0.5, 1)) for i in range(11)]
            d.line(pts, fill=(255, 255, 255, 255), width=6, joint='curve')
    return img

def chainlink():
    """铁丝网（菱形网格，透明底，alpha 裁切用）"""
    img = Image.new('RGBA', (256, 256), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    n = 8; t = 256 / n
    for i in range(-n, 2 * n):
        d.line([(i * t, 0), (i * t + 256, 256)], fill=(200, 204, 212, 255), width=4)
        d.line([(i * t, 256), (i * t + 256, 0)], fill=(200, 204, 212, 255), width=4)
    return img

import math
stickers().save(os.path.join(OUT, 'stickers.png'))
chainlink().save(os.path.join(OUT, 'chainlink.png'))
print('stickers ok')


def arrow():
    """地面喷漆箭头（白色 + 透明底，Unity 里按灯色染色）：喷漆边缘是毛的"""
    W_, H_ = 128, 256
    img = Image.new('L', (W_, H_), 0); d = ImageDraw.Draw(img)
    d.rectangle([44, 90, 84, 240], fill=255)
    d.polygon([(64, 12), (118, 104), (10, 104)], fill=255)
    rnd = random.Random(2); px = img.load()
    for _ in range(5000):           # 喷漆飞溅的毛边
        x, y = rnd.randrange(W_), rnd.randrange(H_)
        if px[x, y] == 0 and any(px[min(W_ - 1, max(0, x + dx)), min(H_ - 1, max(0, y + dy))] for dx, dy in ((3, 0), (-3, 0), (0, 3), (0, -3))):
            px[x, y] = 200
    a = img.filter(ImageFilter.GaussianBlur(1.6))
    out = Image.new('RGBA', (W_, H_), (255, 255, 255, 0)); out.putalpha(a)
    return out

def court():
    """街头篮球场地面：橙色场地 + 白线 + 青色禁区 + 中圈"""
    img = Image.new('RGB', (256, 256), (255, 140, 66)); d = ImageDraw.Draw(img)
    d.rectangle([14, 14, 242, 242], outline=(255, 243, 220), width=6)
    d.ellipse([92, 92, 164, 164], outline=(255, 243, 220), width=6)
    d.line([(14, 128), (242, 128)], fill=(255, 243, 220), width=6)
    d.rectangle([90, 14, 166, 74], fill=(33, 199, 192)); d.rectangle([90, 182, 166, 242], fill=(33, 199, 192))
    d.rectangle([90, 14, 166, 74], outline=(255, 243, 220), width=5); d.rectangle([90, 182, 166, 242], outline=(255, 243, 220), width=5)
    return img

arrow().save(os.path.join(OUT, 'arrow.png'))
court().save(os.path.join(OUT, 'court.png'))
print('arrow/court ok')

def tape():
    """警戒胶带：黄底黑字“HOLD UP · 等一下”重复，上下两道黑斜纹边；可横向平铺（宽 1024 正好两组）"""
    from PIL import ImageFont
    FD = os.path.join(os.path.dirname(__file__), '..', 'ArtSource', 'Fonts')
    W_, H_ = 1024, 128
    img = Image.new('RGBA', (W_, H_), (255, 210, 0, 255)); d = ImageDraw.Draw(img)
    for x in range(-H_, W_ + H_, 32):                       # 上下边的黑色斜纹
        for y0, y1 in ((0, 18), (H_ - 18, H_)):
            d.polygon([(x, y1), (x + 16, y0), (x + 32, y0), (x + 16, y1)], fill=(30, 26, 34, 255))
    fe = ImageFont.truetype(os.path.join(FD, 'SedgwickAveDisplay-Regular.ttf'), 70)
    fz = ImageFont.truetype(os.path.join(FD, 'ZCOOLKuaiLe-Regular.ttf'), 60)
    for k in range(2):
        x0 = k * 512
        d.text((x0 + 150, H_ // 2 + 2), 'HOLD UP', font=fe, fill=(30, 26, 34, 255), anchor='mm')
        d.text((x0 + 385, H_ // 2 + 2), '等一下', font=fz, fill=(30, 26, 34, 255), anchor='mm')
        d.ellipse([x0 + 262, H_ // 2 - 6, x0 + 274, H_ // 2 + 6], fill=(30, 26, 34, 255))
        d.ellipse([x0 + 500, H_ // 2 - 6, x0 + 512, H_ // 2 + 6], fill=(30, 26, 34, 255))
    return img

tape().save(os.path.join(OUT, 'tape.png'))
print('tape ok')

def splat():
    """撞车后地上的喷漆印：一大团 + 周围飞溅的小点 + 几道拖尾（白色 + 透明底，Unity 里按颜色染）"""
    rnd = random.Random(31)
    S2 = 256
    img = Image.new('L', (S2, S2), 0); d = ImageDraw.Draw(img)
    c = S2 / 2
    pts = []
    for k in range(24):
        a = 2 * math.pi * k / 24; r = S2 * (0.2 + 0.08 * rnd.random())
        pts.append((c + math.cos(a) * r, c + math.sin(a) * r))
    d.polygon(pts, fill=255)
    for _ in range(7):
        a = rnd.uniform(0, 2 * math.pi); r0 = S2 * 0.18; r1 = S2 * rnd.uniform(0.3, 0.44)
        w = rnd.uniform(5, 11)
        d.line([(c + math.cos(a) * r0, c + math.sin(a) * r0), (c + math.cos(a) * r1, c + math.sin(a) * r1)], fill=255, width=int(w))
        d.ellipse([c + math.cos(a) * r1 - w, c + math.sin(a) * r1 - w, c + math.cos(a) * r1 + w, c + math.sin(a) * r1 + w], fill=255)
    for _ in range(30):
        a = rnd.uniform(0, 2 * math.pi); r = S2 * rnd.uniform(0.26, 0.47); s = rnd.uniform(2, 6)
        d.ellipse([c + math.cos(a) * r - s, c + math.sin(a) * r - s, c + math.cos(a) * r + s, c + math.sin(a) * r + s], fill=255)
    a = img.filter(ImageFilter.GaussianBlur(1.2))
    out = Image.new('RGBA', (S2, S2), (255, 255, 255, 0)); out.putalpha(a)
    return out

splat().save(os.path.join(OUT, 'splat.png'))
print('splat ok')
