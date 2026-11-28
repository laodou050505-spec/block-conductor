# 把公司标志贴进封面效果图里的空白贴纸：自动找贴纸四角 → 排“标志 + 署名”卡片 → 透视贴合 → 正片叠底（像印在贴纸上）。
# 标志按品牌规则原样使用（黑字版用于浅色底，不改色、不变形、四周留白）；署名中文“Tripo XR 出品”、英文“Tripo XR Developers”。
# python3 Tools/cc_menu_logo.py <效果图> <zh|en> <输出> [搜索框 x0,y0,x1,y1（原图像素）]
import sys
import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

SRC, LANG, OUT = sys.argv[1], sys.argv[2], sys.argv[3]
import os as _os
# 工程的上一级目录（ChatGPT）：本工程在 <ROOT>/CrossingChief，品牌字体借用同级的 MonsterCity/ArtSource/Fonts
ROOT = _os.path.abspath(_os.path.join(_os.path.dirname(__file__), '..', '..'))
LOGO = f'{ROOT}/CrossingChief/ArtSource/Brand/tripo_logo_h_800_black.png'
F_EN = f'{ROOT}/MonsterCity/ArtSource/Fonts/Outfit[wght].ttf'
F_ZH = f'{ROOT}/MonsterCity/ArtSource/Fonts/NotoSansSC-Bold.otf'

img = cv2.imread(SRC, cv2.IMREAD_UNCHANGED)
alpha_ch = img[..., 3].copy() if img.ndim == 3 and img.shape[2] == 4 else None   # 透明底素材：保留透明通道
if alpha_ch is not None: img = img[..., :3].copy()
H, W = img.shape[:2]
x0, y0, x1, y1 = [int(v) for v in sys.argv[4].split(',')] if len(sys.argv) > 4 else (int(W * 0.6), int(H * 0.5), int(W * 0.85), int(H * 0.72))

# ---- 1) 找贴纸：搜索框里最大的一块近白色、四边形
roi = img[y0:y1, x0:x1]
hsv = cv2.cvtColor(roi, cv2.COLOR_BGR2HSV)
white = ((hsv[..., 1] < 40) & (hsv[..., 2] > 215)).astype(np.uint8) * 255
if alpha_ch is not None: white[alpha_ch[y0:y1, x0:x1] < 200] = 0          # 透明处的白色 RGB 不算
white = cv2.morphologyEx(white, cv2.MORPH_OPEN, np.ones((5, 5), np.uint8))
cnts, _ = cv2.findContours(white, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
c = max(cnts, key=cv2.contourArea)
quad = cv2.approxPolyDP(c, 0.04 * cv2.arcLength(c, True), True).reshape(-1, 2)
if len(quad) != 4:
    quad = cv2.boxPoints(cv2.minAreaRect(c))
quad = quad.astype(np.float32) + np.array([x0, y0], np.float32)
# 排成 左上 右上 右下 左下
s = quad.sum(1); d = np.diff(quad, axis=1).ravel()
quad = np.array([quad[np.argmin(s)], quad[np.argmin(d)], quad[np.argmax(s)], quad[np.argmax(d)]], np.float32)
# 往里收一点，留出贴纸白边
cen = quad.mean(0); quad = cen + (quad - cen) * 0.84
print('贴纸四角', quad.round(1).tolist())

# ---- 2) 卡片：标志在上、署名另起一行（品牌规则的排法），按贴纸宽高比排
qw = (np.linalg.norm(quad[1] - quad[0]) + np.linalg.norm(quad[2] - quad[3])) / 2
qh = (np.linalg.norm(quad[3] - quad[0]) + np.linalg.norm(quad[2] - quad[1])) / 2
CW = 1000; CH = int(CW * qh / qw)
card = Image.new('RGB', (CW, CH), 'white')
logo = Image.open(LOGO).convert('RGBA')
lw = int(CW * 0.78); lh = int(logo.height * lw / logo.width)
text = 'Tripo XR 出品' if LANG == 'zh' else 'Tripo XR Developers'
font = ImageFont.truetype(F_ZH if LANG == 'zh' else F_EN, int(lh * 0.42))
if LANG == 'en':
    try: font.set_variation_by_axes([600])
    except Exception: pass
dr = ImageDraw.Draw(card)
tb = dr.textbbox((0, 0), text, font=font)
tw, th = tb[2] - tb[0], tb[3] - tb[1]
gap = int(lh * 0.18)
total = lh + gap + th
if total > CH * 0.86:                                # 贴纸偏扁时整体缩小
    k = CH * 0.86 / total
    lw, lh = int(lw * k), int(lh * k)
    font = ImageFont.truetype(F_ZH if LANG == 'zh' else F_EN, int(lh * 0.42))
    if LANG == 'en':
        try: font.set_variation_by_axes([600])
        except Exception: pass
    tb = dr.textbbox((0, 0), text, font=font); tw, th = tb[2] - tb[0], tb[3] - tb[1]
    gap = int(lh * 0.18); total = lh + gap + th
ly = (CH - total) // 2
card.paste(logo.resize((lw, lh), Image.LANCZOS), ((CW - lw) // 2, ly), logo.resize((lw, lh), Image.LANCZOS))
dr.text(((CW - tw) // 2 - tb[0], ly + lh + gap - tb[1]), text, font=font, fill=(20, 20, 20))

# ---- 3) 透视贴合 + 正片叠底（白 = 不变，黑 = 印上去），轻微模糊和照片一致
src = np.array([[0, 0], [CW, 0], [CW, CH], [0, CH]], np.float32)
M = cv2.getPerspectiveTransform(src, quad)
cv = cv2.cvtColor(np.asarray(card), cv2.COLOR_RGB2BGR)
warped = cv2.warpPerspective(cv, M, (W, H), flags=cv2.INTER_AREA, borderValue=(255, 255, 255))
warped = cv2.GaussianBlur(warped, (0, 0), 0.6)
out = (img.astype(np.float32) * warped.astype(np.float32) / 255).astype(np.uint8)
if alpha_ch is not None: out = np.dstack([out, alpha_ch])
cv2.imwrite(OUT, out)
print('ok', OUT)
