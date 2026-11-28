# 公司标志贴纸（高清直接画，不再透视贴进小图）：白色模切贴纸 + 原样 TRIPO 黑字标志 + 另起一行署名。
# 品牌规则：标志原样（不改色、不变形、四周留白）；中文“Tripo XR 出品”、英文“Tripo XR Developers”；署名字体 Outfit / 思源黑体。
# python3 Tools/cc_logo_sticker.py  → Assets/_CrossingChief/Art/Menu/menu_logo_zh.png / _en.png（+ _sh 阴影）
import os, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
import os as _os
# 工程的上一级目录（ChatGPT）：本工程在 <ROOT>/CrossingChief，品牌字体借用同级的 MonsterCity/ArtSource/Fonts
ROOT = _os.path.abspath(_os.path.join(_os.path.dirname(__file__), '..', '..'))
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Assets', '_CrossingChief', 'Art', 'Menu')
LOGO = Image.open(f'{ROOT}/CrossingChief/ArtSource/Brand/tripo_logo_h_800_black.png').convert('RGBA')
F_EN = f'{ROOT}/MonsterCity/ArtSource/Fonts/Outfit[wght].ttf'
F_ZH = f'{ROOT}/MonsterCity/ArtSource/Fonts/NotoSansSC-Bold.otf'
rng = np.random.default_rng(3)

def font(path, size, wght=None):
    f = ImageFont.truetype(path, size)
    if wght:
        try: f.set_variation_by_axes([wght])
        except Exception: pass
    return f

def make(lang):
    W, H = 1400, 640                                     # 贴纸本体（像素）；四周再留出模切白边和投影余量
    pad = 60
    canvas = Image.new('RGBA', (W + pad * 2, H + pad * 2), (0, 0, 0, 0))
    # 模切外形：圆角矩形，右下角揭起一点（折角）
    shape = Image.new('L', canvas.size, 0); d = ImageDraw.Draw(shape)
    d.rounded_rectangle([pad, pad, pad + W, pad + H], radius=46, fill=255)
    fold = 110
    d.polygon([(pad + W - fold, pad + H + 2), (pad + W + 2, pad + H - fold), (pad + W + 2, pad + H + 2)], fill=0)
    # 纸面：暖白 + 极轻纸纹
    paper = np.ones((canvas.size[1], canvas.size[0], 3)) * np.array([250, 248, 242])
    paper += rng.normal(0, 2.2, paper.shape[:2])[..., None]
    body = Image.fromarray(np.clip(paper, 0, 255).astype(np.uint8)).convert('RGBA'); body.putalpha(shape)
    # 折角背面：稍灰的三角，带一道折痕
    fb = Image.new('RGBA', canvas.size, (0, 0, 0, 0)); fd = ImageDraw.Draw(fb)
    fd.polygon([(pad + W - fold, pad + H), (pad + W, pad + H - fold), (pad + W - fold + 14, pad + H - fold + 14)], fill=(214, 210, 202, 255))
    fd.line([(pad + W - fold, pad + H), (pad + W, pad + H - fold)], fill=(180, 175, 168, 255), width=4)
    body.alpha_composite(fb)
    # 标志：宽占 72%，原样缩放（等比）
    lw = int(W * 0.72); lh = int(LOGO.height * lw / LOGO.width)
    logo = LOGO.resize((lw, lh), Image.LANCZOS)
    text = 'Tripo XR 出品' if lang == 'zh' else 'Tripo XR Developers'
    f = font(F_ZH, 92) if lang == 'zh' else font(F_EN, 96, 500)
    dr = ImageDraw.Draw(body)
    tb = dr.textbbox((0, 0), text, font=f); tw, th = tb[2] - tb[0], tb[3] - tb[1]
    gap = int(lh * 0.22); total = lh + gap + th
    y0 = pad + (H - total) // 2
    body.alpha_composite(logo, (pad + (W - lw) // 2, y0))
    dr.text((pad + (W - tw) // 2 - tb[0], y0 + lh + gap - tb[1]), text, font=f, fill=(28, 28, 30, 255))
    # 细细一圈灰边，让白贴纸压在白纸上也分得开
    edge = shape.filter(ImageFilter.MaxFilter(5)); ring = Image.new('RGBA', canvas.size, (120, 116, 112, 0))
    ring.putalpha(Image.fromarray(np.clip(np.asarray(edge, np.int16) - np.asarray(shape, np.int16), 0, 255).astype(np.uint8)))
    body.alpha_composite(ring)
    body = body.resize((body.width // 2 * 2 // 2, body.height // 2 * 2 // 2), Image.LANCZOS) if False else body
    name = f'menu_logo_{lang}'
    body.save(os.path.join(OUT, name + '.png'))
    sh = Image.new('RGBA', body.size, (255, 255, 255, 0)); sh.putalpha(body.split()[3].filter(ImageFilter.GaussianBlur(22)))
    sh.save(os.path.join(OUT, name + '_sh.png'))
    print(name, body.size)

for l in ('zh', 'en'): make(l)
