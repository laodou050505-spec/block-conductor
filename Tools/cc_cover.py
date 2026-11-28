# MR 封面合成：真实房间照片（底） + 引擎渲的城市（同机位、透明 PNG） + 城市投到桌上的阴影 + 设计版标题字。
# 城市图由 CCCover.ShootMatched 按照片反推出的相机渲染（照片桌面四角重投影误差 < 2 px），
# 所以这里不缩放、不摆位，逐像素直接叠；要做的只是让它“像拍进同一张照片里”：
#   阴影压在照片桌面上（只在桌面范围内）→ 城市调到房间的暖光和灰度 → 远处轻微失焦 → 加同样的颗粒 → 标题。
# python3 Tools/cc_cover.py <房间照片> <城市透明图（同目录要有 *_shadow.png）> <标题图> <输出目录> [只出哪些比例，逗号分隔，如 cover_3x4.png]
import sys, os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOM, CITY, TITLE = sys.argv[1], sys.argv[2], sys.argv[3]
OUT = sys.argv[4] if len(sys.argv) > 4 else '/tmp/cc_cover'
os.makedirs(OUT, exist_ok=True)

city_im = Image.open(CITY).convert('RGBA')
room_im = Image.open(ROOM).convert('RGB')
SC = city_im.width / room_im.width                   # 城市按更高分辨率渲时，照片放大到同尺寸（照片本身是柔焦，放大看不出）
room = np.asarray(room_im.resize(city_im.size, Image.LANCZOS) if SC != 1 else room_im).astype(np.float64) / 255
shadow_im = Image.open(os.path.splitext(CITY)[0] + '_shadow.png').convert('L')
title = Image.open(TITLE).convert('RGBA')
H, W = room.shape[:2]
assert city_im.size == (W, H) and shadow_im.size == (W, H), '城市图 / 阴影图必须和照片同尺寸（同机位渲染）'

# 照片里桌面四角（前左 前右 后右 后左），和 CCCover 里反推相机用的是同一组点
TABLE = [(x * SC, y * SC) for x, y in [(217, 1259), (2185, 1259), (1718, 466), (708, 467)]]

def srgb_to_lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def lin_to_srgb(c): return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.clip(c, 0, None) ** (1 / 2.4) - 0.055)

# ---- 1) 阴影：只在桌面范围内；稍微模糊（窗光是柔光）；颜色偏暖褐（木桌上的影子不是灰的）
tmask = Image.new('L', (W, H), 0)
ImageDraw.Draw(tmask).polygon(TABLE, fill=255)
tmask = np.asarray(tmask.filter(ImageFilter.GaussianBlur(2 * SC))).astype(np.float64) / 255
S = np.asarray(shadow_im.filter(ImageFilter.GaussianBlur(2.5 * SC))).astype(np.float64) / 255
S = 1 - (1 - S) * 0.82 * tmask                      # 影子强度 82%（房间里有大量环境光）
# 接触阴影：底板贴着桌面的那一圈，环境光被挡住 → 城市轮廓外一圈柔和压暗（只往下、往两侧，不往上）
ca0 = np.asarray(city_im)[..., 3].astype(np.float64) / 255
rows = np.where(ca0.max(1) > 0.5)[0]
foot = np.zeros_like(ca0); fy0 = int(rows[-1] - (rows[-1] - rows[0]) * 0.22); foot[fy0:] = ca0[fy0:]   # 只取底板那一段
cont = np.zeros_like(foot)
for r, w in ((6 * SC, 0.5), (22 * SC, 0.35), (60 * SC, 0.25)):
    cont += w * np.asarray(Image.fromarray((foot * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r))).astype(np.float64) / 255
cont = np.clip(cont, 0, 1) * (1 - ca0) * tmask
S = S * (1 - 0.55 * cont)
S3 = np.stack([S, S ** 1.08, S ** 1.18], -1)        # 暗部偏暖
lin = srgb_to_lin(room) * S3

# ---- 2) 城市：调到房间光（暖、黑位抬一点、饱和略降），远处轻微失焦
c = np.asarray(city_im).astype(np.float64) / 255
rgb, a = c[..., :3], c[..., 3:4]
cl = srgb_to_lin(rgb)
cl *= np.array([1.05, 1.0, 0.92])                   # 窗外下午光偏暖
lum = (cl * np.array([0.2126, 0.7152, 0.0722])).sum(-1, keepdims=True)
cl = lum + (cl - lum) * 0.92
cl = cl * 0.96 + 0.012                              # 照片有空气感，最暗处不是死黑
city_rgb = lin_to_srgb(cl)
# 失焦：照片焦点在桌面中前部，画面越靠上越虚（桌子后半段已经开始虚）
blur_src = Image.fromarray((np.clip(np.concatenate([city_rgb * a, a], -1), 0, 1) * 255).astype(np.uint8))
blurred = np.asarray(blur_src.filter(ImageFilter.GaussianBlur(2.2 * SC))).astype(np.float64) / 255
ys = np.arange(H)[:, None, None] / H
k = np.clip((0.62 - ys) / 0.30, 0, 1) * 0.8         # y < 0.62H 开始虚，越往上越虚
pre = np.concatenate([city_rgb * a, a], -1)
mix = pre * (1 - k) + blurred * k
ca = np.clip(mix[..., 3:4], 0, 1)
city_pm = mix[..., :3]                               # 预乘透明度

out = lin_to_srgb(lin)
out = city_pm + out * (1 - ca)

# ---- 3) 颗粒：照片本身有细噪声，城市干净得发假 → 只在城市像素上加同等强度的颗粒
rng = np.random.default_rng(7)
grain = rng.normal(0, 0.012, (H, W, 1))
grain = np.asarray(Image.fromarray(((grain[..., 0] + 0.5) * 255).clip(0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.6))).astype(np.float64)[..., None] / 255 - 0.5
out = out + grain * ca * 1.4

base = Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).convert('RGBA')

# ---- 4) 构图 + 标题：同一张合成图按不同比例裁，每种比例各自摆标题
# 照片坐标（2400×1792 底图上）里的取景框；城市占画面七成宽，下面留一截桌沿和桌裙，交代“这是一张真桌子”
FRAMES = {
    'cover_4x3.png':  ((250, 20, 2150, 1445), 0.80, 0.035),
    'cover_16x9.png': ((130, 150, 2270, 1354), 0.56, 0.030),
    'cover_1x1.png':  ((300, 0, 2092, 1792), 0.86, 0.030),     # 整高取景，左右刚好包住城市
    'cover_3x4.png':  ((528, 0, 1872, 1792), 0.94, 0.040),     # 竖版装不下宽城：用 tableW 更大的那版城市图（城市小一圈）
}

def place_title(im, w_frac, y_frac):
    Wf, Hf = im.size
    t_w = int(Wf * w_frac)
    t_h = int(title.height * t_w / title.width)
    t = title.resize((t_w, t_h), Image.LANCZOS)
    tx, ty = int(Wf * 0.5 - t_w * 0.5), int(Hf * y_frac)
    ta = np.asarray(t)[..., 3]
    sh = Image.fromarray(ta).filter(ImageFilter.GaussianBlur(t_w * 0.009)).point(lambda v: int(v * 0.45))
    sh_rgba = Image.new('RGBA', t.size, (30, 14, 36, 0)); sh_rgba.putalpha(sh)
    im.alpha_composite(sh_rgba, (tx + int(t_w * 0.005), ty + int(t_w * 0.009)))
    im.alpha_composite(t, (tx, ty))
    return ty + t_h

ONLY = sys.argv[5].split(',') if len(sys.argv) > 5 else None
for name, (box, wf, yf) in FRAMES.items():
    if ONLY and name not in ONLY: continue
    b = tuple(int(v * SC) for v in box)
    im = base.crop(b)
    bottom = place_title(im, wf, yf)
    im.convert('RGB').save(os.path.join(OUT, name))
    print(name, im.size, '标题底边 %.0f%%' % (bottom / im.height * 100))
