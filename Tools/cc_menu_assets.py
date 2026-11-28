# 开始界面（分层纸片菜单）素材处理：生成图（透明底）→ 裁边 / 限尺寸 / 按透明区域切成单件 → 每件配一张阴影图。
# 阴影图 = 透明度模糊后的灰度（白色 RGB + 模糊 alpha），Unity 里染黑、半透明，垫在这一件后面一点，投到后一层上。
#
# python3 Tools/cc_menu_assets.py one   <输入> <输出名>  [最长边]        # 整张用（背景撕纸 / 标题）
# python3 Tools/cc_menu_assets.py split <输入> <输出名前缀> <名字,名字,...> [最长边]
#   split：按从左到右、从上到下的顺序给切出来的件命名（名字数要和大块数一致，否则报出实际块数）
import sys, os, json
import numpy as np
from PIL import Image, ImageFilter
from scipy import ndimage

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Assets', '_CrossingChief', 'Art', 'Menu')
os.makedirs(OUT, exist_ok=True)

def clean_alpha(im):
    """去掉生成图边缘的半透明脏点（透明度很低的散点）"""
    a = np.asarray(im)[..., 3].astype(np.float32)
    a[a < 12] = 0
    arr = np.asarray(im).copy(); arr[..., 3] = a.astype(np.uint8)
    return Image.fromarray(arr)

def trim(im, pad=6):
    bb = im.getbbox()
    if not bb: return im
    x0, y0, x1, y1 = bb
    x0, y0 = max(0, x0 - pad), max(0, y0 - pad); x1, y1 = min(im.width, x1 + pad), min(im.height, y1 + pad)
    return im.crop((x0, y0, x1, y1))

def limit(im, longest):
    s = longest / max(im.size)
    return im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS) if s < 1 else im

def save_with_shadow(im, name):
    # 阴影要比本体大一圈（模糊会向外扩），所以先四周补透明边，本体和阴影用同一画布尺寸
    blur = max(4, round(max(im.size) * 0.018))
    padn = blur * 3
    canvas = Image.new('RGBA', (im.width + padn * 2, im.height + padn * 2), (0, 0, 0, 0))
    canvas.paste(im, (padn, padn))
    canvas.save(os.path.join(OUT, name + '.png'))
    a = canvas.split()[3].filter(ImageFilter.GaussianBlur(blur))
    sh = Image.new('RGBA', canvas.size, (255, 255, 255, 0)); sh.putalpha(a)
    sh.save(os.path.join(OUT, name + '_sh.png'))
    return canvas.size

meta_path = os.path.join(OUT, 'menu_meta.json')
meta = json.load(open(meta_path)) if os.path.exists(meta_path) else {}

mode = sys.argv[1]
src = Image.open(sys.argv[2]).convert('RGBA')
src = clean_alpha(src)

if mode == 'one':
    name = sys.argv[3]; longest = int(sys.argv[4]) if len(sys.argv) > 4 else 2048
    im = limit(trim(src), longest)
    size = save_with_shadow(im, name)
    meta[name] = {'w': size[0], 'h': size[1]}
    print(name, size)

elif mode == 'split':
    prefix, names = sys.argv[3], sys.argv[4].split(',')
    longest = int(sys.argv[5]) if len(sys.argv) > 5 else 1024
    a = np.asarray(src)[..., 3] > 40
    # 膨胀一点再连通：同一件里被细缝隔开的部分（比如按钮上的图标和底）算一块
    lab, n = ndimage.label(ndimage.binary_dilation(a, iterations=6))
    sizes = ndimage.sum(np.ones_like(lab), lab, range(1, n + 1))
    big = [i + 1 for i, s in enumerate(sizes) if s > a.size * 0.004]
    small = [i + 1 for i, s in enumerate(sizes) if s <= a.size * 0.004]
    # 小碎块并进最近的大块
    cent = {i: np.array(ndimage.center_of_mass(lab == i)) for i in big + small}
    for s in small:
        j = min(big, key=lambda b: np.linalg.norm(cent[b] - cent[s])); lab[lab == s] = j
    # 先按行（中心 y 分组，行高 = 平均块高的一半）再按列排
    boxes = {i: ndimage.find_objects((lab == i).astype(int))[0] for i in big}
    hs = np.mean([b[0].stop - b[0].start for b in boxes.values()])
    # 按竖向间隔分行：中心 y 排序后，和上一块差超过半个平均块高就另起一行；行内按 x 排
    rows, last = [], None
    for i in sorted(big, key=lambda i: cent[i][0]):
        if last is None or cent[i][0] - last > hs * 0.5: rows.append([])
        rows[-1].append(i); last = cent[i][0]
    order = [i for r in rows for i in sorted(r, key=lambda i: cent[i][1])]
    if len(order) != len(names):
        sys.exit(f'切出 {len(order)} 块，给了 {len(names)} 个名字；按顺序的中心 (x,y)：' + ', '.join(f'({cent[i][1]:.0f},{cent[i][0]:.0f})' for i in order))
    arr = np.asarray(src)
    for i, nm in zip(order, names):
        piece = arr.copy(); piece[..., 3] = np.where(lab == i, piece[..., 3], 0)
        im = limit(trim(Image.fromarray(piece)), longest)
        name = f'{prefix}_{nm}'
        size = save_with_shadow(im, name)
        yc, xc = cent[i]
        meta[name] = {'w': size[0], 'h': size[1], 'cx': xc / src.width, 'cy': yc / src.height}   # 在原图里的位置（排版参考）
        print(name, size, f'中心 ({xc / src.width:.2f}, {yc / src.height:.2f})')

elif mode == 'grid':
    # 按网格切（字符图集：冒号是上下两个点，不能按连通块切）：先用整行透明的间隔分出行带，行带里再用整列透明的间隔分出列
    prefix, names = sys.argv[3], sys.argv[4].split(',')
    longest = int(sys.argv[5]) if len(sys.argv) > 5 else 512
    col_gap = int(sys.argv[6]) if len(sys.argv) > 6 else 20      # 词图集：字和字之间也有空，列间隔阈值要调大
    a = np.asarray(src)[..., 3] > 40
    def bands(mask_1d, min_gap):
        idx = np.where(mask_1d)[0]; out = []; start = idx[0]; prev = idx[0]
        for i in idx[1:]:
            if i - prev > min_gap: out.append((start, prev + 1)); start = i
            prev = i
        out.append((start, prev + 1)); return out
    rows = bands(a.any(1), 20)
    cells = []
    for (y0, y1) in rows:
        for (x0, x1) in bands(a[y0:y1].any(0), col_gap): cells.append((x0, y0, x1, y1))
    if len(cells) != len(names): sys.exit(f'切出 {len(cells)} 格，给了 {len(names)} 个名字')
    for (x0, y0, x1, y1), nm in zip(cells, names):
        im = limit(trim(src.crop((x0, y0, x1, y1))), longest)
        name = f'{prefix}_{nm}'
        canvas_size = save_with_shadow(im, name)
        meta[name] = {'w': canvas_size[0], 'h': canvas_size[1]}
        print(name, canvas_size)

json.dump(meta, open(meta_path, 'w'), ensure_ascii=False, indent=1)
