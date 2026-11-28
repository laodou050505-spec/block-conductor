# 真实结构版玩具车：细分车壳放样 + 真实零件。用法：Blender -b -P cc_car2.py -- <输出目录> [preview]
import bpy, sys, math, os
sys.path.insert(0, os.path.dirname(__file__))
from cc_lib import *

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else '/tmp/cc_car2'
PREVIEW = 'preview' in args
os.makedirs(OUT, exist_ok=True)
reset()

RUBBER = lambda: mat('Rubber', hexc('#2b2733'), rough=0.82)
CHROME = lambda: mat('Chrome', hexc('#e6e9ef'), rough=0.14, metal=1.0)
TRIM = lambda: mat('Trim', hexc('#34303d'), rough=0.6)
DARK = lambda: mat('Liner', hexc('#1c1a22'), rough=0.9)
GLASS = lambda: mat('Glass', hexc('#1f2c44'), rough=0.05, coat=1.0)
HEAD = lambda: mat('LightFront', hexc('#fff6d8'), rough=0.1, emit=hexc('#fff0b0'), emit_strength=0.8)
TAIL = lambda: mat('LightRear', hexc('#e8213f'), rough=0.15, emit=hexc('#ff3b5c'), emit_strength=0.5)
AMBER = lambda: mat('LightAmber', hexc('#ffb02e'), rough=0.15, emit=hexc('#ffb02e'), emit_strength=0.3)
PLATE = lambda: mat('Plate', hexc('#f4f0e2'), rough=0.5)
DISC = lambda: mat('Disc', hexc('#8a8f99'), rough=0.35, metal=0.8)
CALIPER = lambda: mat('Caliper', hexc('#ff3b5c'), rough=0.4)
def paint(kind, hx): return mat(f'Paint_{kind}', hexc(hx), rough=0.28, coat=0.8)

# ---------------- 车壳截面 ----------------
def ring(x, zt, wr, wbelt, wt, zbelt, cabin=False, zb=0.047, zr=0.062, crown=0.005, wb=None):
    wb = wb if wb is not None else wr * 0.86
    if cabin:
        g1, g2 = (wbelt - 0.008, zbelt + 0.012), (wt, zt - 0.011)
    else:
        g1, g2 = (wbelt * 0.95, zbelt + (zt - zbelt) * 0.55), (wt, zt)
    half = [(0, zb), (wb * 0.7, zb), (wb, zb + 0.008), (wr, zr), (wbelt, zbelt), g1, g2, (wt * 0.5, zt + crown * 0.7), (0, zt + crown)]
    return [(x, y, z) for y, z in half] + [(x, -y, z) for y, z in reversed(half[1:-1])]

SIDE_J = (5, 10)          # 车窗那一圈（左右两侧）
TOP_J = (6, 7, 8, 9)      # 顶上（挡风玻璃 / 后窗）

def shell(kind, P, stations, side_glass, wind, rear):
    rings = [ring(**s) for s in stations]
    def fm(i, j):
        if i in side_glass and j in SIDE_J: return 1
        if (i in wind or i in rear) and j in TOP_J: return 1
        return 0
    ob = loft_shell(f'{kind}_shell', rings, [P, GLASS()], fm, subsurf=2)
    apply_all(ob)
    inset_material(ob, 1, thickness=0.0035, depth=-0.0025)
    return ob

def cut(ob, cutters):
    for c in cutters:
        md = ob.modifiers.new('cut', 'BOOLEAN'); md.operation = 'DIFFERENCE'; md.object = c; md.solver = 'EXACT'
        c.hide_render = True; c.hide_viewport = True
    apply_all(ob)

def liner(name, x, r, W, z):
    """轮拱内衬：只有内壁的深色圆筒（法线朝里），从外面透过轮拱看到的是它"""
    c = cyl(name, r, W * 0.96, (x, 0, z), (math.pi / 2, 0, 0), material=DARK(), verts=40)
    bm = bmesh.new(); bm.from_mesh(c.data)
    caps = [f for f in bm.faces if abs(f.normal.z) > 0.9]
    bmesh.ops.delete(bm, geom=caps, context='FACES')
    for f in bm.faces: f.normal_flip()
    bm.to_mesh(c.data); bm.free()
    for m in list(c.modifiers): c.modifiers.remove(m)
    return c

# ---------------- 轮子：胎侧鼓包 + 胎纹槽 + 五辐轮毂 + 刹车盘卡钳 ----------------
def wheel(name, x, y, r, w, rim_col=None, spokes=5):
    side = 1 if y > 0 else -1
    k = r / 0.064; hw = w / 2
    prof = [(0.041, -hw * 0.9), (0.054, -hw), (0.0615, -hw * 0.86), (0.0642, -hw * 0.58), (0.0634, -hw * 0.34), (0.0642, -hw * 0.12),
            (0.0634, hw * 0.12), (0.0642, hw * 0.34), (0.0642, hw * 0.58), (0.0615, hw * 0.86), (0.054, hw), (0.041, hw * 0.9)]
    parts = [lathe_y(name + '_tire', [(a * k, b) for a, b in prof], 28, RUBBER(), (x, y, r), side)]
    rim = CHROME() if rim_col is None else rim_col
    lip = [(0.039 * k, hw * 0.88), (0.042 * k, hw * 0.92), (0.0405 * k, hw * 0.98), (0.037 * k, hw * 0.9), (0.035 * k, hw * 0.55)]
    parts.append(lathe_y(name + '_lip', lip, 28, rim, (x, y, r), side))
    parts.append(cyl(name + '_disc', 0.031 * k, 0.006, (x, y - side * hw * 0.15, r), (math.pi / 2, 0, 0), material=DISC(), verts=24))
    parts.append(rbox(name + '_cal', (0.02 * k, 0.012, 0.016 * k), (x - 0.018 * k, y - side * hw * 0.05, r + 0.017 * k), bevel=0.003, seg=2, material=CALIPER(), rot=(0, math.radians(40), 0)))
    hub = cyl(name + '_hub', 0.012 * k, 0.012, (x, y + side * hw * 0.62, r), (math.pi / 2, 0, 0), bevel=0.003, seg=2, material=rim, verts=20)
    parts.append(hub)
    for i in range(spokes):
        a = 2 * math.pi * i / spokes + 0.3
        rr = 0.024 * k
        sp = rbox(f'{name}_sp{i}', (0.026 * k, 0.006, 0.009 * k), (x + math.cos(a) * rr, y + side * hw * 0.6, r + math.sin(a) * rr), bevel=0.002, seg=2, material=rim, taper=(1, 1), rot=(0, -a, 0))
        parts.append(sp)
    parts.append(sphere(name + '_cap', 0.008 * k, (x, y + side * hw * 0.72, r), material=rim, scale=(1, 0.5, 1), seg=16, rings=8))
    return parts

# ---------------- 轿车 ----------------
def sedan(kind='sedan', col='#3e8ef7', roof=0.234):
    L, W = 0.55, 0.30
    P = paint(kind, col)
    S = lambda x, zt, wr, wbelt, wt, zbelt, **kw: dict(x=x, zt=zt, wr=wr, wbelt=wbelt, wt=wt, zbelt=zbelt, **kw)
    st = [
        S(-0.277, 0.122, 0.10, 0.10, 0.07, 0.112, zb=0.062, zr=0.072, crown=0.002),
        S(-0.268, 0.138, 0.134, 0.136, 0.108, 0.126, zb=0.05),
        S(-0.24, 0.146, 0.146, 0.147, 0.12, 0.134),
        S(-0.2, 0.151, 0.153, 0.153, 0.124, 0.138),
        S(-0.17, 0.153, 0.157, 0.156, 0.125, 0.14),
        S(-0.14, 0.155, 0.153, 0.153, 0.124, 0.143),                       # 5 后挡玻璃起点（后备箱盖前沿）
        S(-0.112, roof - 0.022, 0.149, 0.149, 0.113, 0.146, cabin=True, crown=0.006),  # 6 C 柱
        S(-0.066, roof, 0.147, 0.148, 0.119, 0.147, cabin=True, crown=0.007),   # 7
        S(-0.052, roof, 0.147, 0.148, 0.119, 0.147, cabin=True, crown=0.007),   # 8 B 柱 7–8
        S(0.0, roof, 0.147, 0.148, 0.119, 0.147, cabin=True, crown=0.007),      # 9
        S(0.034, roof - 0.004, 0.148, 0.149, 0.117, 0.147, cabin=True, crown=0.006),  # 10 A 柱
        S(0.066, 0.19, 0.15, 0.151, 0.118, 0.146, cabin=True, crown=0.004),     # 11 挡风玻璃中段
        S(0.098, 0.152, 0.152, 0.152, 0.122, 0.142),                       # 12 前围（引擎盖后沿）
        S(0.14, 0.147, 0.154, 0.154, 0.124, 0.138),
        S(0.17, 0.143, 0.158, 0.157, 0.125, 0.134),                        # 前轮眉峰
        S(0.21, 0.137, 0.153, 0.153, 0.122, 0.128),
        S(0.245, 0.128, 0.146, 0.146, 0.115, 0.118),
        S(0.267, 0.114, 0.133, 0.134, 0.1, 0.104, zb=0.052),
        S(0.277, 0.098, 0.1, 0.1, 0.07, 0.092, zb=0.064, zr=0.072, crown=0.002),
    ]
    body = shell(kind, P, st, side_glass={6, 8, 9}, wind={10, 11}, rear={5})
    wx, wr = 0.17, 0.064
    cutters = [cyl(f'{kind}_arch{i}', wr * 1.12, W * 1.7, (x, 0, wr), (math.pi / 2, 0, 0), verts=48) for i, x in enumerate((wx, -wx))]
    # 门缝 / 引擎盖缝 / 后备箱缝（细槽）
    for i, x in enumerate((0.092, -0.056, -0.136)):
        for s in (-1, 1):
            cutters.append(rbox(f'{kind}_door{i}{s}', (0.0022, 0.03, 0.09), (x, s * 0.162, 0.105)))
    cutters.append(rbox(f'{kind}_hoodseam', (0.0022, 0.25, 0.03), (0.1, 0, 0.152)))
    cutters.append(rbox(f'{kind}_trunkseam', (0.0022, 0.25, 0.03), (-0.137, 0, 0.158)))
    # 大灯座、尾灯座、格栅口
    for s in (-1, 1):
        cutters.append(sphere(f'{kind}_hlsock{s}', 0.0215, (0.276, s * 0.094, 0.104), scale=(0.55, 1, 1), seg=32, rings=16))
        cutters.append(rbox(f'{kind}_tlsock{s}', (0.02, 0.05, 0.026), (-0.279, s * 0.1, 0.116), bevel=0.004, seg=2))
    cutters.append(rbox(f'{kind}_grillecut', (0.03, 0.11, 0.03), (0.28, 0, 0.088), bevel=0.008, seg=2))
    cut(body, cutters)
    fix_shading(body)
    parts = [body]
    parts += [liner(f'{kind}_liner{i}', x, wr * 1.11, W, wr) for i, x in enumerate((wx, -wx))]
    # 车灯
    for s in (-1, 1):
        parts.append(torus(f'{kind}_bezel{s}', 0.02, 0.0035, (0.268, s * 0.094, 0.104), (0, math.pi / 2, 0), material=CHROME(), seg=28, sides=8))
        parts.append(sphere(f'{kind}_lens{s}', 0.018, (0.266, s * 0.094, 0.104), material=HEAD(), scale=(0.45, 1, 1)))
        parts.append(rbox(f'{kind}_ind{s}', (0.008, 0.022, 0.01), (0.27, s * 0.128, 0.084), bevel=0.003, seg=2, material=AMBER()))
        parts.append(rbox(f'{kind}_tl{s}', (0.01, 0.044, 0.02), (-0.272, s * 0.1, 0.116), bevel=0.004, seg=2, material=TAIL()))
    # 格栅：深色底板 + 三条镀铬横条
    parts.append(rbox(f'{kind}_grilleback', (0.006, 0.106, 0.026), (0.268, 0, 0.088), bevel=0.003, seg=2, material=TRIM()))
    for i in range(3):
        parts.append(rbox(f'{kind}_slat{i}', (0.006, 0.1, 0.004), (0.272, 0, 0.079 + i * 0.009), bevel=0.0015, seg=2, material=CHROME()))
    # 包角保险杠（扫掠）+ 车牌
    zbm = 0.064
    front = [(0.235, -0.152, zbm), (0.265, -0.136, zbm), (0.282, -0.09, zbm), (0.286, 0, zbm), (0.282, 0.09, zbm), (0.265, 0.136, zbm), (0.235, 0.152, zbm)]
    parts.append(sweep(f'{kind}_bumperF', front, 0.016, 0.026, CHROME(), bevel=0.006, seg=3))
    rear_p = [(-x, y, z) for x, y, z in reversed(front)]
    parts.append(sweep(f'{kind}_bumperR', rear_p, 0.016, 0.026, CHROME(), bevel=0.006, seg=3))
    for x, nm in ((0.293, 'F'), (-0.293, 'R')):
        parts.append(rbox(f'{kind}_plate{nm}', (0.004, 0.062, 0.02), (x, 0, 0.066), bevel=0.002, seg=2, material=PLATE()))
    # 后视镜（镜杆 + 镜壳 + 镜面）
    for s in (-1, 1):
        parts.append(rbox(f'{kind}_mirarm{s}', (0.008, 0.012, 0.005), (0.074, s * 0.151, 0.157), bevel=0.002, seg=2, material=TRIM()))
        parts.append(rbox(f'{kind}_mir{s}', (0.02, 0.026, 0.018), (0.07, s * 0.162, 0.161), bevel=0.007, seg=3, material=P, taper=(0.85, 0.9)))
        parts.append(rbox(f'{kind}_mirglass{s}', (0.002, 0.02, 0.012), (0.0595, s * 0.162, 0.161), bevel=0.0008, seg=1, material=CHROME()))
        # 门把手
        for x in (0.04, -0.098):
            parts.append(rbox(f'{kind}_handle{x}{s}', (0.02, 0.005, 0.005), (x, s * 0.1505, 0.133), bevel=0.0022, seg=2, material=CHROME()))
    # 雨刮、天线、排气管
    for s in (-1, 1):
        parts.append(sweep(f'{kind}_wiper{s}', [(0.093, s * 0.07 - 0.04, 0.158), (0.09, s * 0.07 + 0.03, 0.162)], 0.003, 0.003, TRIM(), bevel=0.001, seg=1))
    parts.append(cyl(f'{kind}_ant', 0.0015, 0.05, (-0.2, -0.13, 0.175), material=TRIM(), verts=8))
    parts.append(cyl(f'{kind}_exhaust', 0.007, 0.04, (-0.27, -0.08, 0.05), (0, math.pi / 2, 0), material=CHROME(), verts=16))
    # 底盘
    parts.append(rbox(f'{kind}_floor', (0.44, 0.24, 0.012), (0, 0, 0.05), bevel=0.004, seg=2, material=DARK()))
    # 轮子
    for x in (wx, -wx):
        for s in (-1, 1):
            parts += wheel(f'{kind}_w{x}{s}', x, s * 0.133, wr, 0.058)
    return parts

built = {'sedan': join(sedan(), 'sedan')}
cleanup_cutters()
ob = built['sedan']
print('sedan faces', len(ob.data.polygons))
export_fbx([ob], os.path.join(OUT, 'car_sedan.fbx'))

if PREVIEW:
    import mathutils
    preview_setup(res=(1800, 1100))
    # 2×2：前 3/4、后 3/4、正侧、游戏视角（从上往下 50°）
    views = [((0, 0), -35), ((1.0, 0), 145), ((0, -0.75), -90), ((1.0, -0.75), -20)]
    copies = [ob]
    for i in range(3):
        c = ob.copy(); c.data = ob.data; bpy.context.collection.objects.link(c); copies.append(c)
    for c, ((gx, gy), rz) in zip(copies, views):
        c.location = (gx, gy, 0); c.rotation_euler = (0, 0, math.radians(rz))
    preview_camera((0.5, -0.38, 0.08), 2.35, elev=30, azim=-90, lens=50)
    render(os.path.join(OUT, 'sedan_views.png'))
    for c in copies[1:]: c.hide_render = True
    ob.location = (0, 0, 0); ob.rotation_euler = (0, 0, 0)
    preview_camera((0.0, 0, 0.11), 0.95, elev=16, azim=-42, lens=55)
    render(os.path.join(OUT, 'sedan_close.png'))
