# 7 种搪胶玩具车（侧面轮廓挤出 + 大圆角）。用法：Blender -b -P cc_cars.py -- <输出目录> [preview]
import bpy, sys, math, os
sys.path.insert(0, os.path.dirname(__file__))
from cc_lib import *

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else '/tmp/cc_cars'
PREVIEW = 'preview' in args
os.makedirs(OUT, exist_ok=True)
reset()

RUBBER = lambda: mat('Rubber', hexc('#2a2533'), rough=0.75)
CHROME = lambda: mat('Chrome', hexc('#e2e5ec'), rough=0.16, metal=1.0)
TRIM = lambda: mat('Trim', hexc('#3a3346'), rough=0.55)
GLASS = lambda: mat('Glass', hexc('#22304a'), rough=0.06, coat=1.0)
HEAD = lambda: mat('LightFront', hexc('#fff4cc'), rough=0.2, emit=hexc('#fff0b0'), emit_strength=1.2)
TAIL = lambda: mat('LightRear', hexc('#ff3b5c'), rough=0.25, emit=hexc('#ff3b5c'), emit_strength=0.8)
WHITEWALL = lambda: mat('Whitewall', hexc('#f4efe6'), rough=0.6)
def paint(kind, hx): return mat(f'Paint_{kind}', hexc(hx), rough=0.3, coat=0.7)

def wheel(name, x, y, r, w, kind='std'):
    parts, side = [], (1 if y > 0 else -1)
    parts.append(cyl(name + '_tire', r, w, (x, y, r), (math.pi / 2, 0, 0), bevel=w * 0.4, seg=4, material=RUBBER(), verts=40))
    hub_m = CHROME()
    if kind == 'wire':
        parts.append(torus(name + '_ww', r * 0.74, r * 0.085, (x, y + side * w * 0.46, r), (math.pi / 2, 0, 0), material=WHITEWALL()))
        parts.append(cyl(name + '_rim', r * 0.6, w * 0.3, (x, y + side * w * 0.36, r), (math.pi / 2, 0, 0), bevel=r * 0.05, seg=2, material=hub_m, verts=32))
        for i in range(14):
            a = i * 2 * math.pi / 14
            sp = cyl(f'{name}_sp{i}', r * 0.022, r * 0.5, (x + math.cos(a) * r * 0.27, y + side * w * 0.53, r + math.sin(a) * r * 0.27), (0, 0, 0), material=hub_m, verts=6)
            sp.rotation_euler = (0, math.pi / 2 - a, 0)
            parts.append(sp)
        parts.append(sphere(name + '_knock', r * 0.16, (x, y + side * w * 0.6, r), material=hub_m, scale=(1, 0.6, 1)))
    else:
        parts.append(cyl(name + '_hub', r * 0.55, w * 0.3, (x, y + side * w * 0.38, r), (math.pi / 2, 0, 0), bevel=r * 0.1, seg=3, material=hub_m, verts=32))
        for i in range(5):  # 轮毂上的五个凹坑
            a = i * 2 * math.pi / 5
            parts.append(sphere(f'{name}_lug{i}', r * 0.07, (x + math.cos(a) * r * 0.3, y + side * w * 0.54, r + math.sin(a) * r * 0.3), material=TRIM(), scale=(1, 0.4, 1), seg=10, rings=6))
        parts.append(sphere(name + '_cap', r * 0.15, (x, y + side * w * 0.55, r), material=hub_m, scale=(1, 0.45, 1)))
    return parts

def body(kind, P, pts, W, belt, k, top, arches, bevel=0.024):
    b = profile_solid(f'{kind}_body', pts, W, P, bevel=bevel, seg=5, tumble=(belt, k, top), angle=30)
    cutters = [cyl(f'{kind}_arch{i}', r * 1.13, W * 1.6, (x, 0, r), (math.pi / 2, 0, 0), verts=48) for i, (x, r) in enumerate(arches)]
    boolean_diff(b, cutters)
    add_second_bevel(b, 0.007, 2, 50)
    return b

def windows(kind, W, belt, k, top, side_pts, front_seg=None, rear_seg=None, pillars=(), pillar_mat=None):
    parts = [profile_solid(f'{kind}_sideglass', side_pts, W + 0.007, GLASS(), bevel=0.01, seg=3, tumble=(belt, k, top), angle=30)]
    def width_at(z):
        t = min(1, max(0, (z - belt) / (top - belt)))
        return W * (1 - (1 - k) * t)
    for seg_, nm in ((front_seg, 'wind'), (rear_seg, 'rear')):
        if seg_:
            zm = (seg_[0][1] + seg_[1][1]) / 2
            parts.append(slope_plate(f'{kind}_{nm}', seg_[0], seg_[1], width_at(zm) * 0.84, 0.01, GLASS(), out=0.0035, inset=0.012))
    for i, (x0, x1) in enumerate(pillars):
        zs = [z for _, z in side_pts]
        parts.append(profile_solid(f'{kind}_pillar{i}', [(x0, min(zs) - 0.006), (x1, min(zs) - 0.006), (x1, max(zs) + 0.006), (x0, max(zs) + 0.006)], W + 0.012, pillar_mat, bevel=0.004, seg=2, tumble=(belt, k, top)))
    return parts

def bumpers(kind, L, W, z, mat_, h=0.034):
    return [rbox(f'{kind}_bf', (0.03, W * 1.03, h), (L / 2 + 0.006, 0, z), bevel=0.013, seg=4, material=mat_),
            rbox(f'{kind}_br', (0.03, W * 1.03, h), (-L / 2 - 0.006, 0, z), bevel=0.013, seg=4, material=mat_)]

def lamps(kind, L, W, zf, zr, hl=0.022):
    out = []
    for s in (-1, 1):
        out.append(sphere(f'{kind}_hl{s}', hl, (L / 2 - 0.004, s * W * 0.31, zf), material=HEAD(), scale=(0.55, 1, 1)))
        out.append(torus(f'{kind}_hlr{s}', hl * 1.02, 0.005, (L / 2 - 0.001, s * W * 0.31, zf), (0, math.pi / 2, 0), material=CHROME(), seg=24, sides=8))
        out.append(rbox(f'{kind}_tl{s}', (0.012, W * 0.15, 0.024), (-L / 2 - 0.0005, s * W * 0.32, zr), bevel=0.005, seg=2, material=TAIL()))
    return out

def wheels(kind, W, ww, axles, wire=False):
    out = []
    for i, (x, r) in enumerate(axles):
        for s in (-1, 1):
            out += wheel(f'{kind}_w{i}{s}', x, s * (W / 2 - ww * 0.3), r, ww, 'wire' if wire else 'std')
    return out

def underbody(kind, L, W, z):
    return [rbox(f'{kind}_under', (L * 0.86, W * 0.78, 0.03), (0, 0, z), bevel=0.01, seg=2, material=TRIM())]

def mirrors(kind, x, W, z, P):
    return [rbox(f'{kind}_mir{s}', (0.022, 0.03, 0.02), (x, s * (W / 2 + 0.008), z), bevel=0.007, seg=3, material=P) for s in (-1, 1)]

# ---------------- 各车型 ----------------
def sedan(kind='sedan', col='#3e8ef7', roof=0.235, extra=True):
    L, W = 0.55, 0.30
    P = paint(kind, col)
    pts = [(-0.275, 0.045), (0.275, 0.045), (0.275, 0.11), (0.245, 0.136), (0.085, 0.15), (0.005, roof), (-0.125, roof), (-0.185, 0.155), (-0.258, 0.146), (-0.275, 0.112)]
    belt, k, top = 0.15, 0.82, roof
    ax = [(0.17, 0.064), (-0.17, 0.064)]
    parts = [body(kind, P, pts, W, belt, k, top, ax)]
    parts += windows(kind, W, belt, k, top, [(-0.172, 0.158), (0.066, 0.158), (0.012, roof - 0.01), (-0.115, roof - 0.01)],
                     ((0.085, 0.15), (0.005, roof)), ((-0.125, roof), (-0.185, 0.155)), pillars=[(-0.06, -0.042)], pillar_mat=P)
    parts += bumpers(kind, L, W, 0.068, CHROME()) + lamps(kind, L, W, 0.095, 0.1) + wheels(kind, W, 0.066, ax) + underbody(kind, L, W, 0.05) + mirrors(kind, 0.07, W * 0.86, 0.165, P)
    parts.append(rbox(f'{kind}_grille', (0.008, W * 0.36, 0.03), (L / 2 + 0.0005, 0, 0.09), bevel=0.004, seg=2, material=TRIM()))
    return parts, P

def lowrider():
    kind, L, W = 'lowrider', 0.62, 0.30
    P = paint(kind, '#8e5cf7')
    pts = [(-0.31, 0.03), (0.31, 0.03), (0.31, 0.085), (0.29, 0.106), (0.1, 0.116), (0.025, 0.192), (-0.12, 0.192), (-0.19, 0.121), (-0.292, 0.112), (-0.31, 0.088)]
    belt, k, top = 0.116, 0.8, 0.192
    ax = [(0.2, 0.05), (-0.2, 0.05)]
    parts = [body(kind, P, pts, W, belt, k, top, ax)]
    parts += windows(kind, W, belt, k, top, [(-0.178, 0.123), (0.086, 0.123), (0.03, 0.184), (-0.112, 0.184)],
                     ((0.1, 0.116), (0.025, 0.192)), ((-0.12, 0.192), (-0.19, 0.121)), pillars=[(-0.05, -0.034)], pillar_mat=CHROME())
    parts += bumpers(kind, L, W, 0.052, CHROME(), 0.03) + lamps(kind, L, W, 0.07, 0.085, 0.02) + wheels(kind, W, 0.056, ax, wire=True) + underbody(kind, L, W, 0.035)
    gold = mat('Accent', hexc('#ffd23f'), rough=0.25, metal=0.6)
    for s in (-1, 1):
        parts.append(rbox(f'lr_stripe{s}', (0.5, 0.006, 0.008), (0.0, s * (W / 2 + 0.0005), 0.075), bevel=0.0025, seg=2, material=gold))
        parts.append(profile_solid(f'lr_fin{s}', [(-0.31, 0.105), (-0.2, 0.113), (-0.302, 0.148)], 0.03, P, bevel=0.008, seg=3))
        parts[-1].location.y = s * (W / 2 - 0.025)
    parts.append(rbox('lr_grille', (0.008, W * 0.5, 0.026), (L / 2 + 0.001, 0, 0.068), bevel=0.004, seg=2, material=CHROME()))
    return parts, P

def hotrod():
    kind, L, W = 'hotrod', 0.5, 0.28
    P = paint(kind, '#ff5b3a')
    pts = [(-0.25, 0.05), (0.25, 0.05), (0.25, 0.1), (0.225, 0.116), (0.02, 0.126), (-0.03, 0.205), (-0.15, 0.205), (-0.2, 0.135), (-0.245, 0.128), (-0.25, 0.104)]
    belt, k, top = 0.126, 0.86, 0.205
    ax = [(0.165, 0.052), (-0.15, 0.08)]
    parts = [body(kind, P, pts, W, belt, k, top, ax, bevel=0.022)]
    parts += windows(kind, W, belt, k, top, [(-0.188, 0.134), (0.004, 0.134), (-0.033, 0.197), (-0.142, 0.197)], ((0.02, 0.126), (-0.03, 0.205)), ((-0.15, 0.205), (-0.2, 0.135)))
    ch = CHROME()
    parts.append(rbox('hr_engine', (0.13, 0.13, 0.055), (0.12, 0, 0.145), bevel=0.012, seg=3, material=ch))
    for i in range(4):
        parts.append(cyl(f'hr_stack{i}', 0.011, 0.03, (0.07 + i * 0.033, 0, 0.185), material=ch, verts=16))
    parts.append(rbox('hr_blower', (0.07, 0.07, 0.03), (0.12, 0, 0.18), bevel=0.01, seg=3, material=TRIM()))
    for s in (-1, 1):
        parts.append(cyl(f'hr_pipe{s}', 0.011, 0.26, (0.02, s * (W / 2 + 0.004), 0.062), (0, math.pi / 2, 0), material=ch, verts=16))
    parts += lamps(kind, L, W, 0.098, 0.11) + wheels(kind, W, 0.06, [(0.165, 0.052)]) + wheels(kind + 'r', W, 0.085, [(-0.15, 0.08)]) + underbody(kind, L, W, 0.06)
    parts.append(rbox('hr_bf', (0.025, W * 0.9, 0.028), (L / 2 + 0.006, 0, 0.07), bevel=0.011, seg=3, material=ch))
    return parts, P

def taxi():
    parts, P = sedan('taxi', '#ffcc1a', roof=0.245)
    parts.append(profile_solid('tx_check', [(-0.27, 0.118), (0.27, 0.118), (0.27, 0.136), (-0.27, 0.136)], 0.30 + 0.006, mat('Checker', hexc('#2b2140'), rough=0.4), bevel=0.003, seg=2))
    parts.append(rbox('tx_sign', (0.1, 0.15, 0.04), (-0.06, 0, 0.245 + 0.022), bevel=0.012, seg=3, material=mat('Sign', hexc('#ffffff'), rough=0.3, emit=hexc('#ffe07a'), emit_strength=0.5), taper=(0.85, 0.9)))
    return parts, P

def van(kind, L, col):
    W = 0.32
    P = paint(kind, col)
    pts = [(-L / 2, 0.045), (L / 2, 0.045), (L / 2, 0.125), (L / 2 - 0.03, 0.152), (L / 2 - 0.09, 0.162), (L / 2 - 0.155, 0.29), (-L / 2 + 0.012, 0.29), (-L / 2, 0.272)]
    belt, k, top = 0.162, 0.94, 0.29
    ax = [(L / 2 - 0.11, 0.064), (-L / 2 + 0.13, 0.064)]
    parts = [body(kind, P, pts, W, belt, k, top, ax, bevel=0.03)]
    parts += windows(kind, W, belt, k, top, [(L / 2 - 0.24, 0.172), (L / 2 - 0.105, 0.172), (L / 2 - 0.15, 0.275), (L / 2 - 0.24, 0.275)], ((L / 2 - 0.09, 0.162), (L / 2 - 0.155, 0.29)))
    parts += bumpers(kind, L, W, 0.07, TRIM(), 0.04) + lamps(kind, L, W, 0.105, 0.14, 0.024) + wheels(kind, W, 0.066, ax) + underbody(kind, L, W, 0.05) + mirrors(kind, L / 2 - 0.1, W * 0.94, 0.2, TRIM())
    return parts, P, W, L

def icecream():
    parts, P, W, L = van('icecream', 0.6, '#ffd1e8')
    parts.append(rbox('ic_window', (0.2, 0.012, 0.085), (-0.09, W / 2 - 0.002, 0.215), bevel=0.012, seg=3, material=GLASS()))
    parts.append(rbox('ic_sill', (0.22, 0.03, 0.01), (-0.09, W / 2 + 0.01, 0.17), bevel=0.004, seg=2, material=mat('Awning2', hexc('#ffffff'), rough=0.5)))
    for i in range(6):
        parts.append(rbox(f'ic_awn{i}', (0.04, 0.06, 0.008), (-0.19 + 0.02 + i * 0.04, W / 2 + 0.026, 0.268), bevel=0.003, seg=2, material=mat('Awning', hexc('#21c7c0'), rough=0.5) if i % 2 == 0 else mat('Awning2', hexc('#ffffff'), rough=0.5), rot=(math.radians(-20), 0, 0)))
    parts.append(cone('ic_cone', 0.048, 0.11, (-0.1, 0, 0.29 + 0.055), (math.pi, 0, 0), material=mat('Cone', hexc('#e0a96d'), rough=0.6)))
    parts.append(sphere('ic_scoop1', 0.056, (-0.1, 0, 0.29 + 0.125), material=mat('Cream', hexc('#ff8fc1'), rough=0.45)))
    parts.append(sphere('ic_scoop2', 0.044, (-0.1, 0, 0.29 + 0.18), material=mat('Cream2', hexc('#8fe3c0'), rough=0.45)))
    parts.append(sphere('ic_cherry', 0.015, (-0.1, 0, 0.29 + 0.228), material=mat('Cherry', hexc('#ff3b5c'), rough=0.15)))
    return parts, P

def ambulance():
    parts, P, W, L = van('ambulance', 0.65, '#f7f5f0')
    parts.append(profile_solid('amb_stripe', [(-L / 2 - 0.001, 0.13), (L / 2 + 0.001, 0.13), (L / 2 + 0.001, 0.158), (-L / 2 - 0.001, 0.158)], W + 0.006, mat('Accent_red', hexc('#ff3b5c'), rough=0.35), bevel=0.004, seg=2))
    parts.append(rbox('amb_bar', (0.07, 0.2, 0.012), (L / 2 - 0.2, 0, 0.297), bevel=0.004, seg=2, material=TRIM()))
    parts.append(rbox('amb_bar_r', (0.06, 0.085, 0.032), (L / 2 - 0.2, -0.05, 0.318), bevel=0.012, seg=3, material=mat('SirenRed', hexc('#ff3b5c'), rough=0.2, emit=hexc('#ff3b5c'), emit_strength=1.6)))
    parts.append(rbox('amb_bar_b', (0.06, 0.085, 0.032), (L / 2 - 0.2, 0.05, 0.318), bevel=0.012, seg=3, material=mat('SirenBlue', hexc('#3e8ef7'), rough=0.2, emit=hexc('#3e8ef7'), emit_strength=1.6)))
    parts.append(rbox('amb_door', (0.006, 0.004, 0.17), (-L / 2 - 0.001, 0, 0.17), bevel=0.001, seg=1, material=TRIM()))
    return parts, P

def truck():
    kind, L, W = 'truck', 1.0, 0.34
    P = paint(kind, '#ff5fa2')
    pts = [(0.235, 0.045), (0.5, 0.045), (0.5, 0.25), (0.475, 0.302), (0.235, 0.302)]
    cab = profile_solid('tr_cab', pts, W, P, bevel=0.035, seg=5, tumble=(0.2, 0.95, 0.302), angle=30)
    boolean_diff(cab, [cyl('tr_a0', 0.066 * 1.13, W * 1.6, (0.38, 0, 0.066), (math.pi / 2, 0, 0), verts=48)])
    add_second_bevel(cab, 0.007, 2, 50)
    parts = [cab]
    parts.append(rbox('tr_wind', (0.012, W * 0.8, 0.085), (0.5 + 0.004, 0, 0.215), bevel=0.012, seg=3, material=GLASS()))
    for s in (-1, 1):
        parts.append(rbox(f'tr_sidewin{s}', (0.11, 0.01, 0.07), (0.43, s * (W / 2 + 0.002), 0.22), bevel=0.01, seg=3, material=GLASS()))
    cont_m = mat('Container', hexc('#5c6bc0'), rough=0.55)
    parts.append(rbox('tr_cont', (0.71, W * 1.04, 0.3), (-0.13, 0, 0.065 + 0.15), bevel=0.02, seg=3, material=cont_m))
    rib = mat('ContainerRib', hexc('#4652a8'), rough=0.5)
    for i in range(9):
        x = -0.13 - 0.34 + i * 0.085
        for s in (-1, 1):
            parts.append(rbox(f'tr_rib{i}{s}', (0.012, 0.008, 0.29), (x, s * W * 0.523, 0.215), bevel=0.003, seg=2, material=rib))
    parts.append(rbox('tr_bed', (0.74, W * 0.86, 0.035), (-0.13, 0, 0.055), bevel=0.008, seg=2, material=TRIM()))
    for s in (-1, 1):
        parts.append(cyl(f'tr_tank{s}', 0.035, 0.1, (0.17, s * (W / 2 - 0.02), 0.07), (0, math.pi / 2, 0), bevel=0.01, seg=2, material=CHROME(), verts=24))
        parts.append(rbox(f'tr_mir{s}', (0.02, 0.05, 0.05), (0.44, s * (W / 2 + 0.03), 0.22), bevel=0.008, seg=2, material=TRIM()))
    parts += lamps(kind, L, W, 0.09, 0.12, 0.024) + wheels(kind, W, 0.07, [(0.38, 0.066), (-0.3, 0.066), (-0.43, 0.066)])
    parts.append(rbox('tr_bf', (0.035, W * 1.03, 0.04), (0.5 + 0.006, 0, 0.06), bevel=0.013, seg=3, material=CHROME()))
    return parts, P

BUILDERS = {'sedan': sedan, 'lowrider': lowrider, 'hotrod': hotrod, 'taxi': taxi, 'icecream': icecream, 'ambulance': ambulance, 'truck': truck}
built = {}
for k, fn in BUILDERS.items():
    parts, _ = fn()
    built[k] = join(parts, k)
cleanup_cutters()
for k, ob in built.items():
    export_fbx([ob], os.path.join(OUT, f'car_{k}.fbx'))
    print('exported', k, len(ob.data.polygons), 'faces')

if PREVIEW:
    grid = {'sedan': (0, 0), 'taxi': (1, 0), 'lowrider': (2, 0), 'hotrod': (3, 0), 'icecream': (0, 1), 'ambulance': (1, 1), 'truck': (2.4, 1)}
    for k, ob in built.items():
        gx, gy = grid[k]
        ob.location = (gx * 0.85, -gy * 0.75 + gx * 0.0, 0)
    preview_setup()
    cam = preview_camera((1.25, -0.4, 0.05), 3.6, elev=32, azim=-62, lens=50)
    render(os.path.join(OUT, 'lineup.png'))
    # 近景：三辆
    for k, ob in built.items():
        ob.hide_render = k not in ('sedan', 'lowrider', 'icecream')
    built['sedan'].location = (0, 0, 0); built['lowrider'].location = (0.75, 0.0, 0); built['icecream'].location = (-0.75, 0.0, 0)
    preview_camera((0.0, 0, 0.1), 1.9, elev=24, azim=-58, lens=50)
    render(os.path.join(OUT, 'closeup.png'))
