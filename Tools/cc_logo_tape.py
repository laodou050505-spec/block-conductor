# 封面署名改版（11-26 用户：公司标志位置不合适、不自然——原来是压在录音机上的干净圆角白卡片，像数字界面贴上去的）：
# 改成拼贴里的一件实物：封面同款撕边牛皮纸胶带（hud_p_tape），把 TRIPO 标志 + 署名“印”在胶带上（正片叠底，透出纸纹），
# 像独立演出海报底下的“出品方”条。标志按品牌规则原样使用（黑字版、不改色不变形、四周留白）；署名中文“Tripo XR 出品”、英文“Tripo XR Developers”。
# python3 Tools/cc_logo_tape.py <zh|en> <输出 png>
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

import os as _os
# 工程的上一级目录（ChatGPT）：本工程在 <ROOT>/CrossingChief，品牌字体借用同级的 MonsterCity/ArtSource/Fonts
ROOT = _os.path.abspath(_os.path.join(_os.path.dirname(__file__), '..', '..'))
TAPE = f'{ROOT}/CrossingChief/Assets/_CrossingChief/Art/Menu/hud_p_tape.png'
LOGO = f'{ROOT}/CrossingChief/ArtSource/Brand/tripo_logo_h_800_black.png'
F_EN = f'{ROOT}/MonsterCity/ArtSource/Fonts/Outfit[wght].ttf'
F_ZH = f'{ROOT}/MonsterCity/ArtSource/Fonts/NotoSansSC-Bold.otf'
LANG, OUT = sys.argv[1], sys.argv[2]

tape = Image.open(TAPE).convert('RGBA')
tape = tape.resize((tape.width * 2, tape.height * 2), Image.LANCZOS)          # 放大两倍再印字，标志边缘清楚
W, H = tape.size
# 版心：避开两头撕边和上下毛边
x0, x1, y0, y1 = int(W * 0.13), int(W * 0.87), int(H * 0.2), int(H * 0.8)
CW, CH = x1 - x0, y1 - y0
card = Image.new('RGB', (CW, CH), 'white')
logo = Image.open(LOGO).convert('RGBA')
text = 'Tripo XR 出品' if LANG == 'zh' else 'Tripo XR Developers'
# 标志和署名排成一行（胶带是长条）：标志 | 竖线 | 署名
lh = int(CH * 0.62); lw = int(logo.width * lh / logo.height)
def make_font(px):
    f = ImageFont.truetype(F_ZH if LANG == 'zh' else F_EN, px)
    if LANG == 'en':
        try: f.set_variation_by_axes([600])
        except Exception: pass
    return f
font = make_font(int(lh * 0.5))
dr = ImageDraw.Draw(card)
tb = dr.textbbox((0, 0), text, font=font); tw, th = tb[2] - tb[0], tb[3] - tb[1]
gap = int(lh * 0.45)
total = lw + gap * 2 + tw
if total > CW * 0.94:
    k = CW * 0.94 / total
    lh, lw = int(lh * k), int(lw * k); font = make_font(int(lh * 0.5))
    tb = dr.textbbox((0, 0), text, font=font); tw, th = tb[2] - tb[0], tb[3] - tb[1]
    gap = int(lh * 0.45); total = lw + gap * 2 + tw
x = (CW - total) // 2; ly = (CH - lh) // 2
lg = logo.resize((lw, lh), Image.LANCZOS)
logo_at = (x0 + x, y0 + ly)                                   # 标志不参与叠底：品牌规则不改色，最后按原色贴上
sx = x + lw + gap
dr.line([(sx, ly + int(lh * 0.12)), (sx, ly + int(lh * 0.88))], fill=(40, 40, 40), width=max(2, lh // 22))
dr.text((sx + gap - tb[0], (CH - th) // 2 - tb[1]), text, font=font, fill=(20, 20, 20))

# 正片叠底印到胶带上（白 = 不变，黑 = 印上去），稍微模糊一点像印刷
full = Image.new('RGB', (W, H), 'white'); full.paste(card, (x0, y0))
a = np.asarray(tape).astype(np.float32)
m = np.asarray(full).astype(np.float32) / 255
a[..., :3] *= m
res = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
res.alpha_composite(lg, logo_at)
res.save(OUT)
print('ok', OUT, (W, H))
