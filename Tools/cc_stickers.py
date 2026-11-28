# 选关贴纸：12 关各一张，模切形状（爆炸星 / 圆 / 圆角方 / 闪电框轮换）+ 白色模切边 + 章节底色 + 关卡号（大，粗描边）+ 小装饰（网点 / 喷点）。
# 关卡名用 TextMeshPro 写在贴纸下面（中英切换），这里只画图形和数字。
# python3 Tools/cc_stickers.py ArtSource/GText
import sys, os, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
OUT = sys.argv[1] if len(sys.argv) > 1 else '/tmp/cc_stk'; os.makedirs(OUT, exist_ok=True)
FD = os.path.join(os.path.dirname(__file__), '..', 'ArtSource', 'Fonts')
BUNGEE = os.path.join(FD, 'Bungee-Regular.ttf')
CH = [((255, 95, 162), (255, 210, 63)), ((155, 225, 93), (142, 92, 247)), ((33, 199, 192), (255, 140, 66))]
INK = (34, 18, 48, 255)
S = 512
def shape(kind, rnd):
    m = Image.new('L', (S, S), 0); d = ImageDraw.Draw(m); c = S / 2
    if kind == 0:     # 爆炸星
        pts = []
        for k in range(28):
            a = 2 * math.pi * k / 28; r = (0.44 if k % 2 == 0 else 0.33) * S * rnd.uniform(0.92, 1.05)
            pts.append((c + math.cos(a) * r, c + math.sin(a) * r))
        d.polygon(pts, fill=255)
    elif kind == 1: d.ellipse([S * 0.08, S * 0.08, S * 0.92, S * 0.92], fill=255)
    elif kind == 2: d.rounded_rectangle([S * 0.1, S * 0.14, S * 0.9, S * 0.86], radius=60, fill=255)
    else:             # 斜切的盾牌
        d.polygon([(S * 0.14, S * 0.12), (S * 0.86, S * 0.08), (S * 0.9, S * 0.62), (S * 0.5, S * 0.92), (S * 0.1, S * 0.66)], fill=255)
    return m
for lv in range(1, 13):
    rnd = random.Random(lv * 7)
    ch = 0 if lv <= 6 else 1 if lv <= 9 else 2
    m = shape((lv - 1) % 4, rnd)
    border = m.filter(ImageFilter.MaxFilter(25))
    img = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    img.paste((34, 18, 48, 255), (0, 0), border.filter(ImageFilter.MaxFilter(7)))     # 最外一圈深色细线（贴纸压在城市上也分得开）
    img.paste((255, 255, 255, 255), (0, 0), border)                                   # 白色模切边
    fill = Image.new('RGBA', (S, S), CH[ch][0] + (255,))
    # 斜条纹 + 网点（朋克海报的撞色）
    dd = ImageDraw.Draw(fill)
    for x in range(-S, 2 * S, 46): dd.line([(x, 0), (x + S, S)], fill=CH[ch][1] + (255,), width=14)
    for y in range(0, S, 22):
        for x in range(0, S, 22):
            if (x + y) % 44 == 0 and y > S * 0.6: dd.ellipse([x, y, x + 7, y + 7], fill=(255, 255, 255, 200))
    img.paste(fill, (0, 0), m)
    # 关卡号
    f = ImageFont.truetype(BUNGEE, 250 if lv < 10 else 200)
    d = ImageDraw.Draw(img)
    d.text((S / 2 + 10, S / 2 + 14), str(lv), font=f, fill=INK, anchor='mm', stroke_width=24, stroke_fill=INK)
    d.text((S / 2, S / 2), str(lv), font=f, fill=(255, 255, 255, 255), anchor='mm', stroke_width=16, stroke_fill=INK)
    img.save(os.path.join(OUT, f'lv_{lv:02d}.png'))
# 星星贴纸（亮 / 暗）
for name, col in (('star_on', (255, 210, 63)), ('star_off', (90, 84, 104))):
    m = Image.new('L', (256, 256), 0); d = ImageDraw.Draw(m); c = 128
    pts = [(c + (110 if k % 2 == 0 else 48) * math.cos(-math.pi / 2 + k * math.pi / 5), c + (110 if k % 2 == 0 else 48) * math.sin(-math.pi / 2 + k * math.pi / 5)) for k in range(10)]
    d.polygon(pts, fill=255)
    img = Image.new('RGBA', (256, 256), (0, 0, 0, 0))
    img.paste(INK, (0, 0), m.filter(ImageFilter.MaxFilter(17)))
    img.paste((255, 255, 255, 255), (0, 0), m.filter(ImageFilter.MaxFilter(11)))
    img.paste(col + (255,), (0, 0), m)
    img.save(os.path.join(OUT, f'{name}.png'))
print('stickers ok')
