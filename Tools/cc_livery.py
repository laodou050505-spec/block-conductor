# 车身涂装贴图（透明底 PNG）。python3 Tools/cc_livery.py <输出目录>
# 每种车左右各一张：贴图 u 方向 = 从观看者的左到右，所以右侧（+y）车头在图的左边，左侧（-y）车头在图的右边。
import sys, os, math
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = sys.argv[1] if len(sys.argv) > 1 else '/tmp/cc_livery'
os.makedirs(OUT, exist_ok=True)
FD = os.path.join(os.path.dirname(__file__), '..', 'ArtSource', 'Fonts')
BUNGEE = os.path.join(FD, 'Bungee-Regular.ttf')
GRAF = os.path.join(FD, 'SedgwickAveDisplay-Regular.ttf')
INK = (43, 33, 64, 255)

def outlined_text(d, xy, text, font, fill, stroke=INK, sw=8, anchor='mm'):
    d.text(xy, text, font=font, fill=fill, stroke_width=sw, stroke_fill=stroke, anchor=anchor)

def blur_premul(img, r):
    """带透明度的高斯模糊：先预乘透明度再模糊、再还原。直接模糊 RGBA 会把透明像素的黑色混进边缘，出现灰黑脏边"""
    import numpy as np
    a = np.asarray(img).astype(np.float32) / 255.0
    pm = a.copy(); pm[..., :3] *= pm[..., 3:4]
    out = []
    for ch in range(4):
        out.append(np.asarray(Image.fromarray((pm[..., ch] * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r))).astype(np.float32) / 255.0)
    b = np.stack(out, -1)
    b[..., :3] = np.where(b[..., 3:4] > 1e-3, b[..., :3] / np.maximum(b[..., 3:4], 1e-3), 0)
    return Image.fromarray((np.clip(b, 0, 1) * 255).astype(np.uint8))

def clear_border(img, b=4):
    """四周留一圈透明边：贴图用 Clamp 采样时边缘像素不会被拉长重复到贴花外"""
    d = ImageDraw.Draw(img); W, H = img.size
    for box in ((0, 0, W, b), (0, H - b, W, H), (0, 0, b, H), (W - b, 0, W, H)):
        d.rectangle(box, fill=(0, 0, 0, 0))
    return img

def flip_layout(fn, W, H, front_left):
    """front_left=True：车头在图左侧（右侧车身）。fn(img, front_left) 自己按方向排版。"""
    img = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    fn(img, front_left)
    return clear_border(img)

# ---------------- 出租车：车门方格带 + TAXI + 车号 ----------------
def taxi(img, front_left):
    W, H = img.size; d = ImageDraw.Draw(img)
    y0, s = int(H * 0.56), H // 10
    for row in range(2):
        for i in range(0, W // s + 1):
            if (i + row) % 2 == 0:
                d.rectangle([i * s, y0 + row * s, i * s + s - 1, y0 + row * s + s - 1], fill=INK)
            else:
                d.rectangle([i * s, y0 + row * s, i * s + s - 1, y0 + row * s + s - 1], fill=(255, 255, 255, 255))
    f = ImageFont.truetype(BUNGEE, int(H * 0.26))
    fx = int(W * 0.36) if front_left else int(W * 0.64)   # 前门
    rx = int(W * 0.66) if front_left else int(W * 0.34)   # 后门
    outlined_text(d, (fx, int(H * 0.36)), 'TAXI', f, INK, stroke=(255, 236, 140, 255), sw=0)
    f2 = ImageFont.truetype(BUNGEE, int(H * 0.2))
    outlined_text(d, (rx, int(H * 0.38)), '07', f2, (255, 255, 255, 255), sw=6)

# ---------------- 冰淇淋车：大甜筒 + ICE CREAM + 奶油滴 ----------------
def icecream(img, front_left):
    W, H = img.size; d = ImageDraw.Draw(img)
    # 顶上一圈“融化的奶油”往下滴
    cream = (255, 250, 240, 255)
    # 右侧（车头在图左）售卖窗占 u ∈ [0, 0.36]：滴流不画在窗户上
    skip = (0, int(W * 0.36)) if front_left else (W + 1, W + 1)
    d.rectangle([skip[1] if front_left else 0, 0, W if front_left else W, int(H * 0.09)], fill=cream)
    for i in range(14):
        x = int((i + 0.5) * W / 14)
        if skip[0] <= x <= skip[1] + 20: continue
        r = int(H * (0.035 + 0.03 * ((i * 37) % 5) / 5))
        ln = int(H * (0.05 + 0.1 * ((i * 53) % 7) / 7))
        d.rounded_rectangle([x - r, 0, x + r, int(H * 0.09) + ln], radius=r, fill=cream)
    # 大甜筒插画（在货厢后半段）：冰淇淋球压在甜筒口上，格纹只画在甜筒里面
    cx = int(W * 0.8) if front_left else int(W * 0.2)
    top = int(H * 0.55)                      # 甜筒口的高度
    cw, ch = int(H * 0.3), int(H * 0.4)
    cone = [(cx - cw // 2, top), (cx + cw // 2, top), (cx, top + ch)]
    layer = Image.new('RGBA', img.size, (0, 0, 0, 0)); ld = ImageDraw.Draw(layer)
    ld.polygon(cone, fill=(232, 175, 105, 255))
    for k in range(-6, 7):
        ld.line([(cx + k * cw // 6 - cw, top - 10), (cx + k * cw // 6 + cw, top + ch + 10)], fill=(196, 132, 70, 255), width=5)
        ld.line([(cx + k * cw // 6 + cw, top - 10), (cx + k * cw // 6 - cw, top + ch + 10)], fill=(196, 132, 70, 255), width=5)
    mask = Image.new('L', img.size, 0); ImageDraw.Draw(mask).polygon(cone, fill=255)
    img.paste(layer, (0, 0), mask)
    d = ImageDraw.Draw(img)
    d.polygon(cone, outline=INK, width=7)
    r1 = int(H * 0.15)
    scoops = [(cx, top - int(r1 * 0.55), r1, (255, 143, 193, 255)),
              (cx - int(r1 * 0.62), top - int(r1 * 1.55), int(r1 * 0.78), (143, 227, 192, 255)),
              (cx + int(r1 * 0.62), top - int(r1 * 1.55), int(r1 * 0.78), (255, 214, 102, 255))]
    for x, y, rr, col in reversed(scoops):
        d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=col, outline=INK, width=7)
        d.ellipse([x - rr // 2, y - int(rr / 1.5), x - rr // 6, y - rr // 3], fill=(255, 255, 255, 190))
    # 冰淇淋压住甜筒口的一圈“波浪边”
    x, y, rr = scoops[0][0], top, r1
    for i in range(1, 6):
        bx = x - int(rr * 0.82) + int((i - 1) * rr * 1.64 / 4)
        d.ellipse([bx - rr // 5, y - rr // 4, bx + rr // 5, y + rr // 6], fill=scoops[0][3])
    d.ellipse([cx - 15, top - int(r1 * 2.45) - 15, cx + 15, top - int(r1 * 2.45) + 15], fill=(255, 59, 92, 255), outline=INK, width=5)
    # ICE CREAM 涂鸦字（在前半段 / 售卖窗下方）
    f = ImageFont.truetype(GRAF, int(H * 0.155))
    tx = int(W * 0.53) if front_left else int(W * 0.56)
    outlined_text(d, (tx, int(H * 0.8)), 'ICE CREAM', f, (255, 95, 162, 255), sw=9)
    # 星星点缀
    for (sx, sy) in ((0.12, 0.3), (0.5, 0.25), (0.9, 0.4)):
        x, y = int((sx if front_left else 1 - sx) * W), int(sy * H)
        pts = [(x + math.cos(a * math.pi / 5 - math.pi / 2) * (20 if a % 2 == 0 else 8), y + math.sin(a * math.pi / 5 - math.pi / 2) * (20 if a % 2 == 0 else 8)) for a in range(10)]
        d.polygon(pts, fill=(255, 255, 255, 255), outline=INK, width=4)

def icecream_rear(img, _):
    W, H = img.size; d = ImageDraw.Draw(img)
    f = ImageFont.truetype(GRAF, int(H * 0.28))
    outlined_text(d, (W // 2, int(H * 0.45)), 'SOFT SERVE', f, (143, 227, 192, 255), sw=8)

# ---------------- 出租车车顶灯牌：灯箱正面的 TAXI ----------------
def taxi_sign(img, _):
    W, H = img.size; d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, W - 1, H - 1], radius=int(H * 0.16), fill=(255, 238, 150, 255))
    f = ImageFont.truetype(BUNGEE, int(H * 0.62))
    outlined_text(d, (W // 2, int(H * 0.53)), 'TAXI', f, INK, sw=0)

# ---------------- 冰淇淋车立式招牌：剪影和图案共用同一组形状参数 ----------------
import json
SIGN = {'W': 512, 'H': 640,
        'cone': [[256 - 92, 300], [256 + 92, 300], [256, 560]],
        'scoops': [[256, 268, 104, [255, 143, 193]], [168, 160, 80, [143, 227, 192]], [344, 160, 80, [255, 214, 102]]],
        'cherry': [256, 150, 24],
        'banner': [36, 430, 476, 520]}

def icecream_sign(img, _):
    d = ImageDraw.Draw(img); S = SIGN
    layer = Image.new('RGBA', img.size, (0, 0, 0, 0)); ld = ImageDraw.Draw(layer)
    cone = [tuple(p) for p in S['cone']]
    ld.polygon(cone, fill=(232, 175, 105, 255))
    cx, top = S['cone'][2][0], S['cone'][0][1]; cw = S['cone'][1][0] - S['cone'][0][0]
    for k in range(-6, 7):
        ld.line([(cx + k * 36 - cw, top - 10), (cx + k * 36 + cw, 600)], fill=(196, 132, 70, 255), width=6)
        ld.line([(cx + k * 36 + cw, top - 10), (cx + k * 36 - cw, 600)], fill=(196, 132, 70, 255), width=6)
    mask = Image.new('L', img.size, 0); ImageDraw.Draw(mask).polygon(cone, fill=255)
    img.paste(layer, (0, 0), mask); d = ImageDraw.Draw(img)
    d.polygon(cone, outline=INK, width=9)
    for x, y, r, col in reversed(S['scoops']):
        d.ellipse([x - r, y - r, x + r, y + r], fill=tuple(col) + (255,), outline=INK, width=9)
        d.ellipse([x - r // 2, y - int(r / 1.5), x - r // 6, y - r // 3], fill=(255, 255, 255, 190))
    x, y, r = S['cherry']; d.ellipse([x - r, y - r, x + r, y + r], fill=(255, 59, 92, 255), outline=INK, width=7)
    b = S['banner']; d.rounded_rectangle(b, radius=22, fill=(255, 255, 255, 255), outline=INK, width=9)
    f = ImageFont.truetype(GRAF, 72)
    outlined_text(d, ((b[0] + b[2]) // 2, (b[1] + b[3]) // 2), 'ICE CREAM', f, (255, 95, 162, 255), sw=6)

# ---------------- 低底盘改装车 / 小钢炮：火焰纹 ----------------
def flame_shape(d, ox, oy, length, height, front_left, n=5, cols=((255, 214, 63), (255, 140, 66), (255, 59, 92)), outline=INK):
    """经典改装车火焰纹：一簇从圆头起烧、带弧度、越烧越细、尾端上翘的火舌；三层颜色往里缩。
    front_left=True 时车头在左，火焰往右烧。"""
    sgn = 1 if front_left else -1
    specs = [(0.92, -0.36, 0.9), (1.0, -0.12, 1.0), (0.78, 0.12, 0.95), (0.62, 0.34, 0.8), (0.5, -0.5, 0.6)][:n]
    img = d._image
    SS = 2                                     # 两倍分辨率画，再缩小（抗锯齿）
    ox, oy, length, height = ox * SS, oy * SS, length * SS, height * SS
    big = (img.size[0] * SS, img.size[1] * SS)
    layer_img = Image.new('RGBA', big, (0, 0, 0, 0)); d = ImageDraw.Draw(layer_img)
    for layer, col in enumerate(cols):
        sc = 1 - layer * 0.26
        for (lf, off, wf) in specs:
            L = length * lf * sc; w = height * 0.36 * wf * sc
            cy = oy + off * height * 0.9
            up, dn = [], []
            N = 26
            for k in range(N + 1):
                t = k / N
                x = ox + sgn * (t * L)
                c = cy - math.sin(t * math.pi * 1.15) * height * 0.16 - (t ** 3) * height * 0.22   # 弧度 + 尾端上翘
                half = w / 2 * (1 - t) ** 0.85 + 1
                up.append((x, c - half)); dn.append((x, c + half))
            d.polygon(up + list(reversed(dn)), fill=col + (255,))
        r = height * 0.46 * sc                     # 圆头起烧点
        d.ellipse([ox - r * 0.7, oy - r, ox + r * 0.7, oy + r], fill=col + (255,))
    # 只在整体外轮廓描一道墨线：蒙版膨胀 − 蒙版
    mask = layer_img.split()[3].point(lambda a: 255 if a > 10 else 0)
    edge = mask.filter(ImageFilter.MaxFilter(11))
    full = Image.new('RGBA', big, (0, 0, 0, 0))
    full.paste(Image.new('RGBA', big, outline if len(outline) == 4 else outline + (255,)), (0, 0), edge)
    full.alpha_composite(layer_img)
    img.alpha_composite(full.resize(img.size, Image.LANCZOS))

def lowrider(img, front_left):
    W, H = img.size; d = ImageDraw.Draw(img)
    gold = (255, 210, 63, 255)
    d.line([(int(W * 0.02), int(H * 0.72)), (int(W * 0.98), int(H * 0.72))], fill=gold, width=6)
    d.line([(int(W * 0.02), int(H * 0.79)), (int(W * 0.98), int(H * 0.79))], fill=gold, width=3)
    ox = int(W * 0.2) if front_left else int(W * 0.8)
    flame_shape(d, ox, int(H * 0.5), W * 0.62, H * 0.5, front_left, outline=(255, 236, 140))

def hotrod_side(img, front_left):
    W, H = img.size; d = ImageDraw.Draw(img)
    ox = int(W * 0.08) if front_left else int(W * 0.92)
    flame_shape(d, ox, int(H * 0.5), W * 0.82, H * 0.6, front_left, outline=(255, 255, 255))

def hotrod_hood(img, _):
    """引擎盖俯视：u 向车头增大，所以火焰从右边（车头）往左烧"""
    W, H = img.size; d = ImageDraw.Draw(img)
    flame_shape(d, int(W * 0.96), int(H * 0.5), W * 0.82, H * 0.62, False, n=5)

# ---------------- 救护车：红腰线 + AMBULANCE + 心电图图标 ----------------
def ambulance(img, front_left):
    W, H = img.size; d = ImageDraw.Draw(img)
    red = (232, 33, 63, 255)
    d.rectangle([0, int(H * 0.62), W, int(H * 0.8)], fill=red)
    f = ImageFont.truetype(BUNGEE, int(H * 0.26))
    tx = int(W * 0.42) if front_left else int(W * 0.58)
    outlined_text(d, (tx, int(H * 0.36)), 'AMBULANCE', f, red, stroke=(255, 255, 255, 255), sw=0)
    cx = int(W * 0.88) if front_left else int(W * 0.12); cy = int(H * 0.34); r = int(H * 0.2)
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(255, 255, 255, 255), outline=red, width=8)
    pts = [(cx - r * 0.75, cy), (cx - r * 0.3, cy), (cx - r * 0.15, cy - r * 0.45), (cx + r * 0.05, cy + r * 0.5), (cx + r * 0.22, cy - r * 0.2), (cx + r * 0.32, cy), (cx + r * 0.75, cy)]
    d.line(pts, fill=red, width=9, joint='curve')

def ambulance_back(img, _):
    W, H = img.size; d = ImageDraw.Draw(img)
    red = (232, 33, 63, 255)
    d.rectangle([0, int(H * 0.66), W, int(H * 0.86)], fill=red)
    f = ImageFont.truetype(BUNGEE, int(H * 0.24))
    outlined_text(d, (W // 2, int(H * 0.38)), 'AMBULANCE', f, red, sw=0)

# ---------------- 大货车集装箱：涂鸦 ----------------
def truck_graffiti(img, _):
    W, H = img.size; d = ImageDraw.Draw(img)
    import random
    rnd = random.Random(5)
    spray = [(255, 95, 162), (33, 199, 192), (255, 210, 63), (142, 92, 247), (155, 225, 93)]
    clouds = Image.new('RGBA', img.size, (0, 0, 0, 0)); cd = ImageDraw.Draw(clouds)
    for k in range(9):
        x, y, r = rnd.uniform(0.1, 0.9) * W, rnd.uniform(0.3, 0.7) * H, rnd.uniform(0.14, 0.26) * H
        cd.ellipse([x - r, y - r, x + r, y + r], fill=spray[k % 5] + (150,))
    clouds = blur_premul(clouds, 18); img.alpha_composite(clouds); d = ImageDraw.Draw(img)
    f = ImageFont.truetype(GRAF, int(H * 0.42))
    for dx, dy in ((10, 10),):
        d.text((W // 2 + dx, int(H * 0.42) + dy), 'BLOCK', font=f, fill=INK, anchor='mm', stroke_width=16, stroke_fill=INK)
    outlined_text(d, (W // 2, int(H * 0.42)), 'BLOCK', f, (255, 95, 162, 255), stroke=(255, 255, 255, 255), sw=10)
    f2 = ImageFont.truetype(GRAF, int(H * 0.22))
    outlined_text(d, (int(W * 0.62), int(H * 0.78)), 'PARTY', f2, (33, 199, 192, 255), sw=8)
    for k in range(10):   # 颜料滴流
        x = rnd.uniform(0.2, 0.8) * W; y = H * 0.58; ln = rnd.uniform(0.05, 0.16) * H
        d.rounded_rectangle([x - 4, y, x + 4, y + ln], radius=4, fill=(255, 95, 162, 255))
    f3 = ImageFont.truetype(GRAF, int(H * 0.11))
    outlined_text(d, (int(W * 0.15), int(H * 0.2)), 'crew 07', f3, (255, 210, 63, 255), sw=5)

# ---------------- 车顶（俯视贴花：u 朝车头，v 朝车的左侧；玩家从上往下看，车顶是最常看到的面） ----------------
def ambulance_roof(img, _):
    """急救车车顶识别标：红色圆角框 + 心电图标 + 编号 07（真实急救车顶都有供空中识别的编号）"""
    W, H = img.size; d = ImageDraw.Draw(img)
    red = (232, 33, 63, 255)
    d.rounded_rectangle([10, 10, W - 10, H - 10], radius=46, outline=red, width=16)
    cx, cy, r = int(W * 0.27), H // 2, int(H * 0.29)
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(255, 255, 255, 255), outline=red, width=12)
    pts = [(cx - r * 0.75, cy), (cx - r * 0.3, cy), (cx - r * 0.15, cy - r * 0.45), (cx + r * 0.05, cy + r * 0.5), (cx + r * 0.22, cy - r * 0.2), (cx + r * 0.32, cy), (cx + r * 0.75, cy)]
    d.line(pts, fill=red, width=13, joint='curve')
    f = ImageFont.truetype(BUNGEE, int(H * 0.56))
    outlined_text(d, (int(W * 0.67), int(H * 0.54)), '07', f, red, sw=0)

def truck_roof(img, _):
    """厢顶涂鸦签名：喷漆光晕 + crew 07 + 滴流"""
    W, H = img.size; d = ImageDraw.Draw(img)
    import random
    rnd = random.Random(11)
    halo = Image.new('RGBA', img.size, (0, 0, 0, 0)); hd = ImageDraw.Draw(halo)
    for k, col in enumerate(((255, 95, 162), (142, 92, 247), (33, 199, 192))):
        x, y, r = W * (0.3 + 0.2 * k), H * rnd.uniform(0.42, 0.58), H * 0.3
        hd.ellipse([x - r, y - r, x + r, y + r], fill=col + (140,))
    halo = blur_premul(halo, 16); img.alpha_composite(halo); d = ImageDraw.Draw(img)
    f = ImageFont.truetype(GRAF, int(H * 0.46))
    d.text((W // 2 + 8, int(H * 0.5) + 8), 'crew 07', font=f, fill=INK, anchor='mm', stroke_width=12, stroke_fill=INK)
    outlined_text(d, (W // 2, int(H * 0.5)), 'crew 07', f, (255, 210, 63, 255), stroke=(255, 255, 255, 255), sw=8)
    for k in range(6):
        x = rnd.uniform(0.25, 0.75) * W; y = H * 0.7; ln = rnd.uniform(0.06, 0.14) * H
        d.rounded_rectangle([x - 4, y, x + 4, y + ln], radius=4, fill=(255, 210, 63, 255))

def lowrider_roof(img, _):
    """车顶 / 引擎盖 / 后备箱的金色手绘装饰线（经典 pinstripe：两层眼形 + 两端卷须 + 中心菱形），2 倍超采样后缩小"""
    W, H = img.size; SS = 2
    big = Image.new('RGBA', (W * SS, H * SS), (0, 0, 0, 0)); d = ImageDraw.Draw(big)
    gold = (244, 206, 96, 255); wd = 11 * SS
    cx, cy = W * SS / 2, H * SS / 2
    def lens(a, b, n=40):
        up = [(cx + a * (2 * t / n - 1), cy - b * math.sin(math.pi * t / n)) for t in range(n + 1)]
        dn = [(x, 2 * cy - y) for x, y in reversed(up)]
        d.line(up + dn[1:] + [up[0]], fill=gold, width=wd, joint='curve')
    lens(W * SS * 0.33, H * SS * 0.3); lens(W * SS * 0.2, H * SS * 0.13)
    for sgn in (-1, 1):
        tip = cx + sgn * W * SS * 0.33
        pts = []
        for k in range(60):
            t = k / 59; a = math.pi + t * 2.4 * math.pi; r = H * SS * 0.13 * (1 - 0.75 * t)
            pts.append((tip + sgn * (H * SS * 0.13 + r * math.cos(a)), cy + r * math.sin(a)))
        d.line(pts, fill=gold, width=wd, joint='curve')
    dm = H * SS * 0.07
    d.polygon([(cx - dm * 1.6, cy), (cx, cy - dm), (cx + dm * 1.6, cy), (cx, cy + dm)], fill=gold)
    img.alpha_composite(big.resize((W, H), Image.LANCZOS))

JOBS = [('taxi', taxi, (1024, 256)), ('icecream', icecream, (1024, 512)), ('lowrider', lowrider, (1024, 256)), ('ambulance', ambulance, (1024, 256)), ('hotrod', hotrod_side, (512, 192))]
for name, fn, (W, H) in JOBS:
    flip_layout(fn, W, H, True).save(os.path.join(OUT, f'{name}_R.png'))
    flip_layout(fn, W, H, False).save(os.path.join(OUT, f'{name}_L.png'))
flip_layout(icecream_rear, 512, 256, True).save(os.path.join(OUT, 'icecream_back.png'))
img = Image.new('RGBA', (512, 160), (0, 0, 0, 0)); taxi_sign(img, None); img.save(os.path.join(OUT, 'taxi_sign.png'))
img = Image.new('RGBA', (SIGN['W'], SIGN['H']), (0, 0, 0, 0)); icecream_sign(img, None); img.save(os.path.join(OUT, 'icecream_sign.png'))
for nm, fn, size in (('hotrod_hood', hotrod_hood, (512, 256)), ('ambulance_back', ambulance_back, (512, 256)), ('truck_side', truck_graffiti, (1024, 432)), ('ambulance_roof', ambulance_roof, (512, 256)), ('truck_roof', truck_roof, (512, 256)), ('lowrider_roof', lowrider_roof, (512, 256))):
    img = Image.new('RGBA', size, (0, 0, 0, 0)); fn(img, None); clear_border(img).save(os.path.join(OUT, nm + '.png'))
json.dump(SIGN, open(os.path.join(OUT, 'icecream_sign.json'), 'w'))
print('livery ok', os.listdir(OUT))
