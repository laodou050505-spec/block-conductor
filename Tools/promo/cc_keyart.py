#!/usr/bin/env python3
"""《街口指挥家》海报：AI 主视觉（banana_pro，以定稿图标 + 游戏里大城实拍为参考，模型不画字）
+ 游戏里同一张撕纸拼贴标题“街口指挥家” + 英文名 + 游戏里的 Tripo XR 出品胶带（品牌规则：只用 TRIPO 一个标志）。
用法：cc_keyart.py <主视觉图> <输出.jpg> [标题中心x比例=0.2] [标题中心y比例=0.36]"""
import os, sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
MENU = os.path.join(ROOT, 'Assets/_CrossingChief/Art/Menu')
src, out = sys.argv[1:3]
cx = float(sys.argv[3]) if len(sys.argv) > 3 else 0.2
cy = float(sys.argv[4]) if len(sys.argv) > 4 else 0.36
W, H = 2560, 1440

bg = Image.open(src).convert('RGB')
s = max(W / bg.width, H / bg.height)
bg = bg.resize((round(bg.width * s), round(bg.height * s)), Image.LANCZOS)
l, t = (bg.width - W) // 2, (bg.height - H) // 2
img = bg.crop((l, t, l + W, t + H)).convert('RGBA')

def shadow(layer, blur, alpha, col=(30, 14, 40)):
    a = layer.split()[3].point(lambda v: v * alpha)
    sh = Image.new('RGBA', layer.size, col + (0,)); sh.putalpha(a)
    return sh.filter(ImageFilter.GaussianBlur(blur))

def put(layer, x, y, blur=18, alpha=0.5, off=(10, 16)):
    pad = blur * 3
    big = Image.new('RGBA', (layer.width + pad * 2, layer.height + pad * 2), (0, 0, 0, 0)); big.alpha_composite(layer, (pad, pad))
    img.alpha_composite(shadow(big, blur, alpha), (int(x - pad + off[0]), int(y - pad + off[1])))
    img.alpha_composite(layer, (int(x), int(y)))

# 标题：游戏开始界面同一张撕纸拼贴字（略歪一点，像拍上去的贴纸）
title = Image.open(os.path.join(MENU, 'menu_title_zh.png')).convert('RGBA')
tw = 900; title = title.resize((tw, round(title.height * tw / title.width)), Image.LANCZOS).rotate(4, Image.BICUBIC, expand=True)
tx, ty = cx * W - title.width / 2, cy * H - title.height / 2
put(title, tx, ty, 22, 0.55)

# 英文名：涂鸦海报字体（Bangers，OFL），白字黑描边，略反向歪，压在标题下沿
fonts = os.path.join(ROOT, '..', 'MonsterCity', 'ArtSource', 'Fonts')
fe = ImageFont.truetype(os.path.join(fonts, 'Bangers-Regular.ttf'), 104)
name = 'BLOCK CONDUCTOR'
bb = fe.getbbox(name); nw, nh = bb[2] - bb[0] + 40, bb[3] - bb[1] + 40
nl = Image.new('RGBA', (nw, nh), (0, 0, 0, 0)); nd = ImageDraw.Draw(nl)
nd.text((20 - bb[0], 20 - bb[1]), name, font=fe, fill=(255, 255, 255, 255), stroke_width=9, stroke_fill=(28, 14, 40, 255))
nl = nl.rotate(-2.5, Image.BICUBIC, expand=True)
put(nl, cx * W - nl.width / 2 + 30, ty + title.height - 40, 12, 0.45, (6, 10))

# 署名：游戏里同一条 Tripo XR 出品胶带，左下角
tape = Image.open(os.path.join(MENU, 'menu_logo_zh.png')).convert('RGBA')
pw = 560; tape = tape.resize((pw, round(tape.height * pw / tape.width)), Image.LANCZOS).rotate(-2, Image.BICUBIC, expand=True)
put(tape, 70, H - tape.height - 60, 14, 0.4, (6, 10))

img.convert('RGB').save(out, quality=93)
print(out, img.size)
