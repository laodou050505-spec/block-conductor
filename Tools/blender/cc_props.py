# 街道道具：红绿灯 / 路灯 / 消防栓 / 垃圾桶 / 音箱堆 / 篮球架 / 路锥 / 警戒桩 / 油漆桶 / 球鞋。单位 = 游戏尺寸 × 10。
# 用法：Blender -b -P cc_props.py -- <输出目录> <名字,名字|all> [preview]
# 需要在 Unity 里单独控制的零件（红绿灯的 12 盏灯、顶上的圆环、路灯灯罩）保持独立物体，其余合并成一个网格。
import bpy, bmesh, sys, math, os, random
from mathutils import Vector, Matrix
sys.path.insert(0, os.path.dirname(__file__))
from cc_lib import *
from cc_lib import _obj

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else '/tmp/cc_props'
WANT = (args[1] if len(args) > 1 else 'all').split(',')
PREVIEW = 'preview' in args
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
TEX = os.path.join(ROOT, 'ArtSource', 'CityTex')
os.makedirs(OUT, exist_ok=True)
reset()

IRON = lambda: mat('C_Iron', hexc('#3b3f46'), rough=0.55, metal=0.4)
METAL = lambda: mat('C_Metal', hexc('#c9cdd4'), rough=0.35, metal=0.85)
DARKC = lambda: mat('C_Dark', hexc('#25222b'), rough=0.85)
POLE = lambda: mat('P_Pole', hexc('#6e6a7c'), rough=0.45, metal=0.5)
HOUSING = lambda: mat('P_Housing', hexc('#2e2b36'), rough=0.5)
BACKPLATE = lambda: mat('P_Backplate', hexc('#ffcf3a'), rough=0.45)
LENS_OFF = lambda: mat('P_LensOff', hexc('#3a3542'), rough=0.15)
WHITE = lambda: mat('P_White', hexc('#f4f1ea'), rough=0.5)
RED = lambda: mat('P_Red', hexc('#e8382e'), rough=0.45)
ORANGE = lambda: mat('P_Orange', hexc('#ff7a2b'), rough=0.5)
RUBBER = lambda: mat('Rubber', hexc('#2b2733'), rough=0.9)
CONC = lambda: mat('C_Concrete', hexc('#a8a4a8'), rough=0.9)
STONE = lambda: mat('C_Stone', hexc('#d8d2c8'), rough=0.75)
GLOBE = lambda: mat('P_Globe', hexc('#fff1c9'), rough=0.2, emit=hexc('#ffd88a'), emit_strength=0.0)
WOODB = lambda: mat('P_SpeakerWood', hexc('#2f2a36'), rough=0.6)

def tex_mat(name, path, rough=0.6):
    if name in MATS: return MATS[name]
    m = mat(name, (1, 1, 1), rough=rough)
    nt = m.node_tree; b = nt.nodes['Principled BSDF']
    tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = bpy.data.images.load(path, check_existing=True); tx.extension = 'CLIP'
    nt.links.new(tx.outputs['Color'], b.inputs['Base Color']); nt.links.new(tx.outputs['Alpha'], b.inputs['Alpha'])
    return m

def lathe_z(name, prof, seg, material, loc=(0, 0, 0), cap_top=True, cap_bot=True, smooth=True):
    """绕竖直轴车削：prof = [(半径, 高度), ...] 从下往上；两头半径 > 0 时自动封口"""
    bm = bmesh.new()
    rings = []
    for r, z in prof:
        rings.append([bm.verts.new((loc[0] + r * math.cos(2 * math.pi * k / seg), loc[1] + r * math.sin(2 * math.pi * k / seg), loc[2] + z)) for k in range(seg)])
    for i in range(len(rings) - 1):
        for k in range(seg):
            bm.faces.new((rings[i][k], rings[i][(k + 1) % seg], rings[i + 1][(k + 1) % seg], rings[i + 1][k]))
    if cap_bot and prof[0][0] > 1e-5: bm.faces.new(list(reversed(rings[0])))
    if cap_top and prof[-1][0] > 1e-5: bm.faces.new(rings[-1])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(material)
    for p in ob.data.polygons: p.use_smooth = smooth
    return ob

def sticker(name, cell, r, z, ang, w, h, seg=6):
    """贴纸：贴在圆杆上的一小段弧面（半径 r 稍大于杆），UV 对应贴纸图集 4×4 里的第 cell 格"""
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    span = w / r
    cu, cv = (cell % 4) / 4, 1 - (cell // 4 + 1) / 4
    rows = []
    for j in range(2):
        row = []
        for i in range(seg + 1):
            a = ang - span / 2 + span * i / seg
            row.append((bm.verts.new((r * math.cos(a), r * math.sin(a), z - h / 2 + h * j)), (cu + 0.25 * i / seg, cv + 0.25 * j)))
        rows.append(row)
    for i in range(seg):
        vs = [rows[0][i], rows[0][i + 1], rows[1][i + 1], rows[1][i]]
        f = bm.faces.new([v[0] for v in vs]); f.normal_update()
        c = f.calc_center_median()
        if f.normal.dot(Vector((c.x, c.y, 0))) < 0: f.normal_flip()
        for l in f.loops: l[uvl].uv = next(v[1] for v in vs if v[0] is l.vert)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(tex_mat('Decal_stickers', os.path.join(TEX, 'stickers.png')))
    for p in ob.data.polygons: p.use_smooth = True
    return ob

def visor(name, cx, cy, cz, nrm, r, length, material, seg=10):
    """遮光罩：灯上方的半圆筒，从背板往外伸，下面敞开"""
    bm = bmesh.new()
    n = Vector(nrm); side = Vector((-n.y, n.x, 0))
    rings = []
    for t in (0.0, length):
        row = []
        for k in range(seg + 1):
            a = math.pi * k / seg
            p = Vector((cx, cy, cz)) + n * t + side * math.cos(a) * r + Vector((0, 0, math.sin(a) * r))
            row.append(bm.verts.new(p))
        rings.append(row)
    for k in range(seg):
        bm.faces.new((rings[0][k], rings[0][k + 1], rings[1][k + 1], rings[1][k]))
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(material)
    md = ob.modifiers.new('sol', 'SOLIDIFY'); md.thickness = 0.006; md.offset = 1
    for p in ob.data.polygons: p.use_smooth = True
    return ob

# ---------------- 红绿灯 ----------------
def traffic_light(lod):
    """改装信号灯杆：混凝土基础 + 方底板 + 地脚螺栓 → 锥形灯杆（检修门、贴纸、行人按钮盒）→ 杆顶法兰 → 四面信号机（黄背板 + 黑白反光边 + 红黄绿三灯 + 遮光罩）→ 顶盖 + 圆环指示灯。
    返回 (合并零件, 独立零件{名字: 物体})"""
    parts, sep = [], {}
    seg = 16 if lod == 0 else 10
    parts.append(rbox('tl_found', (0.12, 0.12, 0.02), (0, 0, 0.01), material=CONC(), bevel=0.004 if lod == 0 else 0, seg=1))
    parts.append(rbox('tl_plate', (0.09, 0.09, 0.012), (0, 0, 0.026), material=POLE(), bevel=0.003 if lod == 0 else 0, seg=1))
    if lod == 0:
        for i, (sx, sy) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):
            parts.append(cyl(f'tl_bolt{i}', 0.006, 0.012, (sx * 0.033, sy * 0.033, 0.036), material=METAL(), verts=6))
    H = 0.62
    parts.append(lathe_z('tl_pole', [(0.03, 0.032), (0.027, 0.06), (0.024, H)], seg, POLE()))
    parts.append(lathe_z('tl_collar', [(0.036, 0.032), (0.036, 0.05), (0.029, 0.062)], seg, POLE()))
    # 检修门（朝 -y）+ 两颗螺丝
    parts.append(rbox('tl_door', (0.026, 0.006, 0.06), (0, -0.026, 0.12), material=POLE(), bevel=0.002 if lod == 0 else 0, seg=1))
    if lod == 0:
        for k, z in enumerate((0.1, 0.14)):
            parts.append(cyl(f'tl_dscrew{k}', 0.0025, 0.003, (0, -0.0295, z), (math.pi / 2, 0, 0), material=METAL(), verts=6))
    # 行人按钮盒（朝 -y，在人站的高度）
    parts.append(rbox('tl_pbbox', (0.04, 0.03, 0.06), (0, -0.036, 0.3), material=BACKPLATE(), bevel=0.004 if lod == 0 else 0, seg=1))
    parts.append(cyl('tl_pbbtn', 0.009, 0.006, (0, -0.052, 0.31), (math.pi / 2, 0, 0), material=METAL(), verts=12))
    # 贴纸：杆身上下交错 9 张
    rnd = random.Random(4)
    for k in range(9 if lod == 0 else 5):
        z = 0.08 + k * 0.055 + rnd.uniform(-0.01, 0.01)
        ang = k * 2.2 + rnd.uniform(-0.3, 0.3)
        r = 0.03 - (z - 0.032) / (H - 0.032) * 0.006 + 0.0012
        parts.append(sticker(f'tl_st{k}', rnd.randrange(16), r, z, ang, 0.032, 0.032))
    # 杆顶法兰 + 信号机
    parts.append(cyl('tl_flange', 0.04, 0.012, (0, 0, H + 0.006), material=POLE(), verts=seg))
    hw, hh = 0.13, 0.34                     # 机头横截面边长、高度
    zc = H + 0.012 + hh / 2
    parts.append(rbox('tl_head', (hw, hw, hh), (0, 0, zc), material=HOUSING(), bevel=0.014 if lod == 0 else 0, seg=2))
    r = 0.04
    for dname, n in (('px', (1, 0)), ('nx', (-1, 0)), ('py', (0, 1)), ('ny', (0, -1))):
        nv = Vector((n[0], n[1], 0))
        bp = nv * (hw / 2 + 0.004)
        size = (0.008, 0.15, hh + 0.03) if n[0] else (0.15, 0.008, hh + 0.03)
        parts.append(rbox(f'tl_bp_{dname}', size, (bp.x, bp.y, zc), material=BACKPLATE(), bevel=0.012 if lod == 0 else 0, seg=2))
        # 黑白反光边（背板外圈一条细边）
        edge = (0.004, 0.156, hh + 0.036) if n[0] else (0.156, 0.004, hh + 0.036)
        e = nv * (hw / 2 + 0.001)
        parts.append(rbox(f'tl_edge_{dname}', edge, (e.x, e.y, zc), material=WHITE(), bevel=0.012 if lod == 0 else 0, seg=2))
        for k, col in enumerate(('R', 'Y', 'G')):
            z = zc + 0.105 - k * 0.105
            c = nv * (hw / 2 + 0.008)
            parts.append(cyl(f'tl_ring_{dname}{col}', r + 0.008, 0.008, (c.x, c.y, z), (math.pi / 2, 0, math.atan2(n[1], n[0]) + math.pi / 2), material=HOUSING(), verts=seg))
            lens = sphere(f'lamp_{dname}_{col}', r, (c.x + n[0] * 0.004, c.y + n[1] * 0.004, z), material=LENS_OFF(), scale=(0.35 if n[0] else 1, 0.35 if n[1] else 1, 1), seg=seg, rings=8 if lod == 0 else 6)
            sep[lens.name] = lens
            parts.append(visor(f'tl_vis_{dname}{col}', c.x, c.y, z, (n[0], n[1], 0), r + 0.01, 0.05 if lod == 0 else 0.04, HOUSING(), seg=10 if lod == 0 else 6))
    # 顶盖 + 圆环指示灯（显示最短绿灯进度 / 当前方向）
    zt = zc + hh / 2
    parts.append(rbox('tl_cap', (hw + 0.02, hw + 0.02, 0.014), (0, 0, zt + 0.007), material=HOUSING(), bevel=0.005 if lod == 0 else 0, seg=1))
    parts.append(cyl('tl_ringbase', 0.07, 0.012, (0, 0, zt + 0.02), material=HOUSING(), verts=24 if lod == 0 else 14))
    ring = torus('ring', 0.06, 0.008, (0, 0, zt + 0.028), material=mat('P_Ring', hexc('#ffffff'), rough=0.3, emit=hexc('#ffffff'), emit_strength=0.5), seg=32 if lod == 0 else 16, sides=6)
    sep['ring'] = ring
    return parts, sep

# ---------------- 路灯 ----------------
def street_lamp(lod):
    """铸铁路灯：阶梯底座（车削）→ 带凹槽的杆身 → 装饰环 → 弯曲的灯臂（吊在杆侧）→ 灯头：顶罩 + 顶尖 + 橡果形灯罩（独立物体，夜里发光）"""
    parts, sep = [], {}
    seg = 16 if lod == 0 else 10
    parts.append(lathe_z('sl_base', [(0.045, 0.0), (0.045, 0.02), (0.038, 0.03), (0.032, 0.05), (0.024, 0.065), (0.02, 0.09)], seg, IRON()))
    H = 0.78
    parts.append(lathe_z('sl_pole', [(0.017, 0.09), (0.014, H)], seg, IRON()))
    if lod == 0:
        for k in range(8):
            a = 2 * math.pi * k / 8
            parts.append(rbox(f'sl_flute{k}', (0.004, 0.004, 0.25), (math.cos(a) * 0.0165, math.sin(a) * 0.0165, 0.22), material=IRON(), rot=(0, 0, a)))
    for k, z in enumerate((0.35, H - 0.02)):
        parts.append(torus(f'sl_ring{k}', 0.018, 0.005, (0, 0, z), material=IRON(), seg=seg, sides=6))
    # 灯臂：从杆顶弯出去
    arm = [(0, 0, H - 0.01), (0.03, 0, H + 0.04), (0.09, 0, H + 0.06), (0.15, 0, H + 0.045)]
    parts.append(tube('sl_arm', arm, 0.008, IRON(), sides=8))
    if lod == 0:
        parts.append(tube('sl_scroll', [(0.012, 0, H - 0.06), (0.05, 0, H - 0.02), (0.08, 0, H + 0.035)], 0.004, IRON(), sides=6))
    parts.append(sphere('sl_finial', 0.012, (0, 0, H + 0.008), material=IRON(), seg=10, rings=6))
    lx, lz = 0.15, H + 0.03
    parts.append(lathe_z('sl_hood', [(0.006, 0.03), (0.035, 0.012), (0.045, 0.0), (0.04, -0.004)], seg, IRON(), loc=(lx, 0, lz)))
    parts.append(sphere('sl_tip', 0.007, (lx, 0, lz + 0.034), material=IRON(), seg=8, rings=5))
    globe = lathe_z('globe', [(0.034, -0.004), (0.04, -0.03), (0.036, -0.06), (0.02, -0.08), (0.0, -0.085)], seg, GLOBE(), loc=(lx, 0, lz))
    sep['globe'] = globe
    return parts, sep

# ---------------- 消防栓 ----------------
def hydrant(lod):
    """消防栓：底法兰（带螺栓）→ 筒身 → 上腰箍 → 圆顶帽 + 五角操作螺母 → 两侧出水口（短管 + 帽 + 帽上的螺母）→ 正面大出水口"""
    parts = []
    seg = 16 if lod == 0 else 10
    body = mat('P_Hydrant', hexc('#e8382e'), rough=0.45)
    cap = mat('P_HydrantCap', hexc('#ffd23f'), rough=0.45)
    parts.append(lathe_z('hy_body', [(0.03, 0.0), (0.03, 0.01), (0.022, 0.014), (0.02, 0.08), (0.024, 0.086), (0.024, 0.094), (0.02, 0.098)], seg, body))
    parts.append(lathe_z('hy_bonnet', [(0.021, 0.096), (0.02, 0.105), (0.014, 0.118), (0.0, 0.122)], seg, cap))
    parts.append(cyl('hy_nut', 0.006, 0.01, (0, 0, 0.125), material=cap, verts=5))
    if lod == 0:
        for k in range(6):
            a = 2 * math.pi * k / 6
            parts.append(cyl(f'hy_bolt{k}', 0.0028, 0.004, (math.cos(a) * 0.026, math.sin(a) * 0.026, 0.012), material=METAL(), verts=6))
    for s in (-1, 1):
        parts.append(cyl(f'hy_out{s}', 0.009, 0.016, (s * 0.026, 0, 0.06), (0, math.pi / 2, 0), material=body, verts=12))
        parts.append(cyl(f'hy_outcap{s}', 0.011, 0.008, (s * 0.036, 0, 0.06), (0, math.pi / 2, 0), material=cap, verts=12))
        parts.append(cyl(f'hy_outnut{s}', 0.004, 0.006, (s * 0.043, 0, 0.06), (0, math.pi / 2, 0), material=cap, verts=5))
    parts.append(cyl('hy_front', 0.012, 0.016, (0, -0.026, 0.055), (math.pi / 2, 0, 0), material=body, verts=12))
    parts.append(cyl('hy_frontcap', 0.014, 0.008, (0, -0.036, 0.055), (math.pi / 2, 0, 0), material=cap, verts=12))
    if lod == 0:   # 挂帽子的小链条
        parts.append(tube('hy_chain', [(0.036, -0.004, 0.052), (0.03, -0.016, 0.04), (0.02, -0.022, 0.045)], 0.0012, METAL(), sides=4))
    return parts, {}

# ---------------- 垃圾桶 ----------------
def trash_can(lod):
    """金属垃圾桶：波纹桶身（车削出一圈圈凸棱）+ 底圈 + 桶盖（拱顶 + 提手）+ 两侧把手"""
    parts = []
    seg = 16 if lod == 0 else 10
    gm = mat('P_Can', hexc('#8e96a3'), rough=0.4, metal=0.75)
    prof = [(0.036, 0.0), (0.038, 0.006)]
    for k in range(4):
        z0 = 0.012 + k * 0.025
        prof += [(0.039, z0), (0.042, z0 + 0.006), (0.039, z0 + 0.012)] if lod == 0 else [(0.04, z0 + 0.006)]
    prof += [(0.042, 0.11), (0.0418, 0.113)]
    parts.append(lathe_z('tc_body', prof, seg, gm))
    parts.append(lathe_z('tc_lid', [(0.046, 0.112), (0.046, 0.118), (0.035, 0.128), (0.0, 0.132)], seg, gm))
    parts.append(tube('tc_handle', [(-0.012, 0, 0.13), (-0.01, 0, 0.142), (0.01, 0, 0.142), (0.012, 0, 0.13)], 0.003, gm, sides=6))
    for s in (-1, 1):
        parts.append(tube(f'tc_side{s}', [(s * 0.041, -0.014, 0.09), (s * 0.05, -0.012, 0.094), (s * 0.05, 0.012, 0.094), (s * 0.041, 0.014, 0.09)], 0.003, gm, sides=6))
    return parts, {}

# ---------------- 音箱堆 ----------------
def speaker(name, x, y, z, w, d, h, lod, parts):
    """落地音箱：箱体 + 低音单元（盆 + 折环 + 防尘帽）+ 高音 + 四角护角"""
    parts.append(rbox(name, (w, d, h), (x, y, z + h / 2), material=WOODB(), bevel=0.006 if lod == 0 else 0, seg=2))
    fy = y - d / 2
    seg = 20 if lod == 0 else 12
    rw = w * 0.36
    zw = z + h * 0.36
    parts.append(cyl(name + '_wf', rw + 0.006, 0.006, (x, fy - 0.002, zw), (math.pi / 2, 0, 0), material=METAL(), verts=seg))
    parts.append(lathe_z(name + '_cone', [(rw, 0.0), (rw * 0.4, 0.02), (0.0, 0.022)], seg, DARKC(), loc=(0, 0, 0), smooth=True))
    cone_ob = parts[-1]; cone_ob.rotation_euler = (math.pi / 2, 0, 0); cone_ob.location = (x, fy - 0.004 + 0.022, zw)
    parts.append(torus(name + '_sur', rw, 0.005, (x, fy - 0.005, zw), (math.pi / 2, 0, 0), material=RUBBER(), seg=seg, sides=6))
    parts.append(sphere(name + '_dust', rw * 0.3, (x, fy - 0.004, zw), material=DARKC(), scale=(1, 0.5, 1), seg=12, rings=6))
    parts.append(cyl(name + '_tw', w * 0.13, 0.006, (x, fy - 0.002, z + h * 0.8), (math.pi / 2, 0, 0), material=METAL(), verts=seg))
    parts.append(sphere(name + '_twd', w * 0.08, (x, fy - 0.004, z + h * 0.8), material=DARKC(), scale=(1, 0.5, 1), seg=10, rings=5))
    if lod == 0:
        for sx in (-1, 1):
            for sz in (0, 1):
                parts.append(rbox(f'{name}_cn{sx}{sz}', (0.014, 0.014, 0.014), (x + sx * (w / 2 - 0.004), fy + 0.004, z + 0.004 + sz * (h - 0.008)), material=METAL(), bevel=0.003, seg=1))

def boombox_stack(lod):
    """两只落地音箱 + 上面一台手提录音机（两只喇叭、磁带仓、按键、提手、天线）"""
    parts = []
    speaker('bb_spkL', -0.06, 0, 0, 0.11, 0.09, 0.16, lod, parts)
    speaker('bb_spkR', 0.06, 0, 0, 0.11, 0.09, 0.16, lod, parts)
    z = 0.16
    body = mat('P_Boombox', hexc('#c9cdd4'), rough=0.35, metal=0.6)
    parts.append(rbox('bb_body', (0.2, 0.06, 0.1), (0, 0, z + 0.05), material=body, bevel=0.012 if lod == 0 else 0, seg=2))
    seg = 18 if lod == 0 else 12
    for s in (-1, 1):
        parts.append(cyl(f'bb_grill{s}', 0.034, 0.006, (s * 0.06, -0.031, z + 0.045), (math.pi / 2, 0, 0), material=DARKC(), verts=seg))
        parts.append(torus(f'bb_gring{s}', 0.034, 0.003, (s * 0.06, -0.034, z + 0.045), (math.pi / 2, 0, 0), material=METAL(), seg=seg, sides=4))
        parts.append(sphere(f'bb_cone{s}', 0.012, (s * 0.06, -0.033, z + 0.045), material=METAL(), scale=(1, 0.4, 1), seg=10, rings=5))
    parts.append(rbox('bb_deck', (0.05, 0.006, 0.032), (0, -0.031, z + 0.04), material=mat('P_DeckGlass', hexc('#2c3a56'), rough=0.1)))
    parts.append(rbox('bb_meter', (0.05, 0.006, 0.014), (0, -0.031, z + 0.078), material=mat('P_Meter', hexc('#ffd23f'), rough=0.3, emit=hexc('#ffb02e'), emit_strength=0.3)))
    if lod == 0:
        for k in range(5):
            parts.append(rbox(f'bb_key{k}', (0.012, 0.008, 0.006), (-0.04 + k * 0.02, 0.0, z + 0.102), material=DARKC()))
    parts.append(tube('bb_handle', [(-0.07, 0, z + 0.1), (-0.06, 0, z + 0.13), (0.06, 0, z + 0.13), (0.07, 0, z + 0.1)], 0.006, METAL(), sides=8))
    parts.append(tube('bb_ant', [(0.085, 0.02, z + 0.1), (0.13, 0.03, z + 0.24)], 0.002, METAL(), sides=4))
    parts.append(sphere('bb_anttip', 0.004, (0.13, 0.03, z + 0.24), material=METAL(), seg=6, rings=4))
    return parts, {}

# ---------------- 篮球架 ----------------
def hoop(lod):
    """篮球架：底板 + 立柱 → 鹅颈弯臂 → 篮板（白板 + 外框 + 小方框）→ 篮筐（圈 + 连接板）→ 篮网（12 根网绳 + 两道横圈）"""
    parts = []
    pm = mat('P_HoopPole', hexc('#3d3550'), rough=0.45, metal=0.3)
    parts.append(rbox('hp_base', (0.1, 0.1, 0.012), (0, 0.04, 0.006), material=pm))
    parts.append(tube('hp_pole', [(0, 0.04, 0.0), (0, 0.04, 0.42), (0, 0.02, 0.48), (0, -0.02, 0.5)], 0.012, pm, sides=10))
    parts.append(rbox('hp_board', (0.18, 0.01, 0.12), (0, -0.026, 0.52), material=WHITE(), bevel=0.004 if lod == 0 else 0, seg=1))
    om = mat('P_HoopOrange', hexc('#ff7a2b'), rough=0.45)
    fr = [(-0.088, -0.032, 0.462), (0.088, -0.032, 0.462), (0.088, -0.032, 0.578), (-0.088, -0.032, 0.578), (-0.088, -0.032, 0.462)]
    parts.append(tube('hp_frame', fr, 0.003, om, sides=4))
    sq = [(-0.03, -0.032, 0.475), (0.03, -0.032, 0.475), (0.03, -0.032, 0.52), (-0.03, -0.032, 0.52), (-0.03, -0.032, 0.475)]
    parts.append(tube('hp_sq', sq, 0.0025, om, sides=4))
    parts.append(rbox('hp_brk', (0.03, 0.02, 0.012), (0, -0.04, 0.47), material=om))
    R = 0.04
    parts.append(torus('hp_rim', R, 0.004, (0, -0.032 - 0.018 - R, 0.47), material=om, seg=20 if lod == 0 else 12, sides=6))
    if lod == 0:
        cy, cz = -0.032 - 0.018 - R, 0.47
        for k in range(12):
            a = 2 * math.pi * k / 12
            parts.append(tube(f'hp_net{k}', [(math.cos(a) * R, cy + math.sin(a) * R, cz), (math.cos(a + 0.4) * R * 0.8, cy + math.sin(a + 0.4) * R * 0.8, cz - 0.03), (math.cos(a) * R * 0.62, cy + math.sin(a) * R * 0.62, cz - 0.06)], 0.0012, WHITE(), sides=3))
        for k, (rr, zz) in enumerate(((R * 0.8, cz - 0.03), (R * 0.62, cz - 0.06))):
            parts.append(torus(f'hp_netring{k}', rr, 0.0012, (0, cy, zz), material=WHITE(), seg=16, sides=3))
    return parts, {}

# ---------------- 路锥 / 警戒桩 ----------------
def traffic_cone(lod):
    """路锥：方底座（四角圆）+ 锥身 + 两道白色反光带"""
    parts = []
    seg = 16 if lod == 0 else 10
    parts.append(rbox('cn_base', (0.07, 0.07, 0.008), (0, 0, 0.004), material=ORANGE(), bevel=0.01 if lod == 0 else 0, seg=2))
    parts.append(lathe_z('cn_body', [(0.026, 0.008), (0.006, 0.11), (0.0, 0.112)], seg, ORANGE()))
    for k, (z0, z1) in enumerate(((0.04, 0.054), (0.07, 0.082))):
        r0 = 0.026 - (z0 - 0.008) / 0.102 * 0.02 + 0.0008; r1 = 0.026 - (z1 - 0.008) / 0.102 * 0.02 + 0.0008
        parts.append(lathe_z(f'cn_band{k}', [(r0, z0), (r1, z1)], seg, WHITE(), cap_top=False, cap_bot=False))
    return parts, {}

def bollard(lod):
    """警戒桩（拉警戒胶带用）：底座 + 立柱 + 顶帽 + 挂胶带的卡扣"""
    parts = []
    seg = 14 if lod == 0 else 8
    parts.append(lathe_z('bo_base', [(0.026, 0.0), (0.026, 0.01), (0.012, 0.016)], seg, DARKC()))
    parts.append(lathe_z('bo_post', [(0.01, 0.014), (0.01, 0.15)], seg, ORANGE()))
    parts.append(lathe_z('bo_band', [(0.0108, 0.08), (0.0108, 0.1)], seg, WHITE(), cap_top=False, cap_bot=False))
    parts.append(sphere('bo_top', 0.013, (0, 0, 0.152), material=ORANGE(), scale=(1, 1, 0.6), seg=seg, rings=6))
    parts.append(rbox('bo_clip', (0.02, 0.008, 0.016), (0, -0.012, 0.135), material=DARKC()))
    return parts, {}

# ---------------- 油漆桶 ----------------
def paint_can(lod):
    """油漆桶：桶身 + 上下卷边 + 提梁（两个耳 + 铁丝）+ 盖子 + 桶身外流下来的漆（三道滴流）"""
    parts = []
    seg = 16 if lod == 0 else 10
    parts.append(lathe_z('pc_body', [(0.03, 0.0), (0.032, 0.003), (0.03, 0.006), (0.03, 0.06), (0.032, 0.063), (0.03, 0.066)], seg, METAL()))
    parts.append(cyl('pc_lid', 0.029, 0.003, (0, 0, 0.066), material=METAL(), verts=seg))
    pm = mat('P_PaintDrip', hexc('#ff5fa2'), rough=0.3)
    parts.append(cyl('pc_paint', 0.026, 0.002, (0, 0, 0.0675), material=pm, verts=seg))
    for k, a in enumerate((0.3, 1.4, 2.6)):
        x, y = math.cos(a) * 0.0305, math.sin(a) * 0.0305
        ln = 0.02 + 0.012 * k
        parts.append(tube(f'pc_drip{k}', [(x, y, 0.066), (x * 1.01, y * 1.01, 0.066 - ln)], 0.003, pm, sides=6))
        parts.append(sphere(f'pc_dripend{k}', 0.004, (x * 1.01, y * 1.01, 0.066 - ln), material=pm, seg=8, rings=5))
    for s in (-1, 1):
        parts.append(rbox(f'pc_ear{s}', (0.004, 0.008, 0.008), (s * 0.031, 0, 0.056), material=METAL()))
    parts.append(tube('pc_bail', [(-0.032, 0, 0.056), (-0.026, -0.01, 0.075), (0, -0.014, 0.082), (0.026, -0.01, 0.075), (0.032, 0, 0.056)], 0.0012, METAL(), sides=4))
    return parts, {}

# ---------------- 球鞋（挂电线用，一双，鞋带系在一起） ----------------
def _foot_hw(s, W):
    """脚形半宽：s = 0 后跟 → 1 鞋头；后跟窄、前掌最宽、鞋头收圆"""
    base = math.sqrt(max(0.0, 1 - (2 * s - 1) ** 2)) ** 0.55
    return W / 2 * base * (0.82 + 0.18 * min(1, s / 0.7))

def sneaker(name, lod, col):
    """高帮球鞋（局部坐标：x 后跟→鞋头，z 向上，鞋底在 z=0）：
    脚形轮廓挤出的中底（鞋头上翘）+ 深色外底 → 沿脚形放样的鞋面（平底圆顶的 D 形截面，后跟高帮、鞋头低）→ 白色鞋头包片
    → 鞋口（深色开口 + 加厚包边）→ 鞋舌 → 交叉鞋带 → 侧面装饰条 → 后跟提带"""
    L, W = 0.1, 0.038
    up_m = mat(f'P_Shoe{col}', hexc({'red': '#e8382e', 'teal': '#21c7c0'}[col]), rough=0.55)
    sole_m = WHITE(); out_m = mat('P_Outsole', hexc('#3a3442'), rough=0.85)
    ps = []
    n = 18 if lod == 0 else 12
    def outline(scale=1.0):
        pts = []
        for k in range(n):
            s_ = k / (n - 1)
            pts.append((-L / 2 + L * s_, _foot_hw(s_, W) * scale))
        return pts + [(x, -y) for x, y in reversed(pts[1:-1])]
    def spring(x):        # 鞋头上翘
        s_ = (x + L / 2) / L
        return 0.008 * max(0, (s_ - 0.72) / 0.28) ** 2
    def slab(nm, pts, z0, z1, material):
        bm = bmesh.new()
        bot = [bm.verts.new((x, y, z0 + spring(x))) for x, y in pts]
        top = [bm.verts.new((x, y, z1 + spring(x))) for x, y in pts]
        m_ = len(pts)
        for i in range(m_):
            bm.faces.new((bot[i], bot[(i + 1) % m_], top[(i + 1) % m_], top[i]))
        bm.faces.new(list(reversed(bot))); bm.faces.new(top)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        me = bpy.data.meshes.new(nm); bm.to_mesh(me); bm.free()
        ob = bpy.data.objects.new(nm, me); bpy.context.collection.objects.link(ob); ob.data.materials.append(material)
        if lod == 0:
            md = ob.modifiers.new('bev', 'BEVEL'); md.width = 0.002; md.segments = 1; md.limit_method = 'ANGLE'
        for p_ in ob.data.polygons: p_.use_smooth = True
        return ob
    ps.append(slab(name + '_out', outline(0.97), 0.0, 0.004, out_m))
    ps.append(slab(name + '_mid', outline(1.0), 0.004, 0.016, sole_m))
    # 鞋面：截面 = 平底圆顶（超椭圆），高度沿长度从高帮后跟降到鞋头
    z0 = 0.015
    def height(s_):
        hi, lo = 0.062, 0.026
        t = min(1, max(0, (s_ - 0.3) / 0.45)); t = t * t * (3 - 2 * t)
        h = hi + (lo - hi) * t
        if s_ > 0.86: h *= math.sqrt(max(0.0, 1 - ((s_ - 0.86) / 0.14) ** 2)) * 0.6 + 0.4
        return h
    secs = [0.02, 0.06, 0.14, 0.26, 0.38, 0.5, 0.62, 0.74, 0.84, 0.92, 0.97, 0.995]
    m_ring = 14
    bm = bmesh.new(); rings = []
    for s_ in secs:
        x = -L / 2 + L * s_
        hw = _foot_hw(s_, W) * 0.94; h = height(s_)
        ring = []
        for k in range(m_ring):
            a = 2 * math.pi * k / m_ring
            c, sn = math.cos(a), math.sin(a)
            yy = hw * math.copysign(abs(c) ** 0.55, c)
            zz = z0 + spring(x) + (h * math.copysign(abs(sn) ** 0.8, sn) if sn > 0 else 0.001 * sn)
            ring.append(bm.verts.new((x, yy, zz)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for k in range(m_ring):
            bm.faces.new((rings[i][k], rings[i][(k + 1) % m_ring], rings[i + 1][(k + 1) % m_ring], rings[i + 1][k]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name + '_up'); bm.to_mesh(me); bm.free()
    up = bpy.data.objects.new(name + '_up', me); bpy.context.collection.objects.link(up); up.data.materials.append(up_m)
    if lod == 0:
        md = up.modifiers.new('sub', 'SUBSURF'); md.levels = 1
    for p_ in up.data.polygons: p_.use_smooth = True
    ps.append(up)
    # 鞋头包片：前段放大一点点的白色壳
    cap = up.copy(); cap.data = up.data.copy(); cap.name = name + '_toecap'; bpy.context.collection.objects.link(cap)
    cap.data.materials.clear(); cap.data.materials.append(sole_m)
    bm = bmesh.new(); bm.from_mesh(cap.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.x < -L / 2 + L * 0.8], context='VERTS')
    x0c = -L / 2 + L * 0.8
    for v in bm.verts: v.co.y *= 1.04; v.co.z = z0 + (v.co.z - z0) * 1.06; v.co.x = x0c + (v.co.x - x0c) * 1.03   # 长度方向也放大，鞋头尖不露红
    bm.to_mesh(cap.data); bm.free()
    ps.append(cap)
    # 鞋口（后跟上方）：深色开口 + 包边
    cx, cz = -L / 2 + L * 0.16, z0 + height(0.16)
    ps.append(sphere(name + '_open', 0.012, (cx, 0, cz - 0.0015), material=DARKC(), scale=(1.3, 0.85, 0.12), seg=12, rings=5))
    ps.append(torus(name + '_collar', 0.0125, 0.0032, (cx, 0, cz - 0.0012), material=up_m, seg=14 if lod == 0 else 10, sides=5))
    ps[-1].scale = (1.3, 0.85, 1.0)      # 鞋口包边：贴着鞋口一圈，不伸出鞋面
    # 鞋舌：从鞋口前沿翘出来
    ps.append(rbox(name + '_tongue', (0.026, 0.022, 0.008), (cx + 0.016, 0, cz + 0.001), material=up_m, rot=(0, math.radians(-18), 0), bevel=0.003 if lod == 0 else 0, seg=2))
    # 鞋带：鞋面中线两侧交叉
    if lod == 0:
        for k in range(4):
            s0 = 0.32 + k * 0.09; s1 = s0 + 0.09
            x0, x1 = -L / 2 + L * s0, -L / 2 + L * s1
            h0, h1 = z0 + height(s0) + 0.0015, z0 + height(s1) + 0.0015
            ps.append(tube(f'{name}_lace{k}a', [(x0, -0.007, h0), (x1, 0.007, h1)], 0.0012, WHITE(), sides=4))
            ps.append(tube(f'{name}_lace{k}b', [(x0, 0.007, h0), (x1, -0.007, h1)], 0.0012, WHITE(), sides=4))
    # 侧面装饰条（两侧各一道通用的弧形条，不是任何品牌标志）+ 后跟提带
    for sd in (-1, 1):
        pts = []
        for k in range(7):
            s_ = 0.2 + k * 0.08
            x = -L / 2 + L * s_
            pts.append((x, sd * (_foot_hw(s_, W) * 0.94 + 0.0012), z0 + height(s_) * (0.35 + 0.25 * math.sin(k / 6 * math.pi))))
        ps.append(tube(f'{name}_stripe{sd}', pts, 0.0022, sole_m, sides=4))
    ps.append(rbox(name + '_pull', (0.004, 0.01, 0.016), (-L / 2 + L * 0.02 - 0.0015, 0, cz - 0.01), material=sole_m))   # 后跟提带贴在后跟上
    return ps, (cx, cz)

def sneakers(lod):
    """一双球鞋鞋带系在一起，挂在电线上（原点 = 挂点；电线由 Unity 画）：两只都是鞋头朝下吊着，鞋带从鞋口拉到挂点打结"""
    parts = []
    for k, (dx, rz, drop) in enumerate(((-0.016, 0.25, 0.06), (0.018, -0.35, 0.075))):
        ps, (cx, cz) = sneaker(f'sn_{k}', lod, 'red')
        # 先把鞋口移到原点，再让鞋头朝下（绕 y 转 -95°），再转一点角度、挂到挂点下面
        M = Matrix.Translation((dx, 0, -drop)) @ Matrix.Rotation(rz, 4, 'Z') @ Matrix.Rotation(math.radians(95), 4, 'Y') @ Matrix.Translation((-cx, 0, -cz))
        for p_ in ps:
            apply_all(p_)
            p_.matrix_world = M @ p_.matrix_world
        parts += ps
        parts.append(tube(f'sn_lace{k}', [(dx, 0, -drop + 0.004), (dx * 0.5, 0, -drop * 0.5), (0, 0, 0.0)], 0.0013, WHITE(), sides=4))
    parts.append(sphere('sn_knot', 0.0035, (0, 0, 0), material=WHITE(), seg=8, rings=5))
    return parts, {}

# ---------------- 街具（11-24 用户：街道两旁不能只有房子） ----------------
GREEN = lambda: mat('P_Leaf', hexc('#58b86a'), rough=0.7)
GREEN2 = lambda: mat('P_Leaf2', hexc('#3f9a5c'), rough=0.7)
BARK = lambda: mat('P_Bark', hexc('#7a5236'), rough=0.85)
WOODSL = lambda: mat('P_Slat', hexc('#c98a4e'), rough=0.6)
GLASSP = lambda: mat('P_ShelterGlass', hexc('#9cc7d8'), rough=0.08)

def blob(name, r, loc, material, seed, lod, squash=1.0):
    """一团树冠：二十面体细分球 + 低频起伏（卡通的一团一团）"""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=3 if lod == 0 else 2, radius=r)
    rnd = random.Random(seed)
    ph = [rnd.uniform(0, 6.28) for _ in range(6)]
    for v in bm.verts:
        d = v.co.normalized()
        k = 1 + 0.1 * math.sin(d.x * 3 + ph[0]) * math.cos(d.y * 3 + ph[1]) + 0.07 * math.sin(d.z * 4 + ph[2])
        v.co = d * r * k
        v.co.z *= squash
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(material); ob.location = loc
    for p in ob.data.polygons: p.use_smooth = True
    return ob

def street_tree(lod):
    """行道树：树池（路缘石框 + 铸铁格栅：外框 + 放射状格条）→ 树干（车削，底部根张开）→ 3 根主枝 → 5 团树冠（主冠 + 四周小冠，两种绿）"""
    parts = []
    seg = 12 if lod == 0 else 8
    # 树池：方形路缘框 + 格栅
    S = 0.13
    for k, (sx, sy, lx, ly) in enumerate(((S, 0.012, 0, -S / 2), (S, 0.012, 0, S / 2), (0.012, S, -S / 2, 0), (0.012, S, S / 2, 0))):
        parts.append(rbox(f'tr_curb{k}', (sx + (0.012 if sx < 0.05 else 0), sy, 0.012), (lx, ly, 0.006), material=CONC()))
    parts.append(rbox('tr_soil', (S - 0.012, S - 0.012, 0.004), (0, 0, 0.004), material=mat('P_Soil', hexc('#4a3a30'), rough=0.95)))
    if lod == 0:
        for k in range(8):
            a = math.pi * k / 4
            parts.append(rbox(f'tr_grate{k}', (0.05, 0.005, 0.003), (math.cos(a) * 0.035, math.sin(a) * 0.035, 0.0075), material=IRON(), rot=(0, 0, a)))
        parts.append(torus('tr_gring', 0.022, 0.003, (0, 0, 0.0075), material=IRON(), seg=16, sides=4))
    # 树干（粗一点、矮一点：分枝点在 0.2）
    parts.append(lathe_z('tr_trunk', [(0.03, 0.0), (0.02, 0.03), (0.016, 0.16), (0.014, 0.36), (0.01, 0.42)], seg, BARK()))     # 真实街树：树干净高高（树冠在店铺雨棚以上）
    # 4 根主枝，往外斜着伸进树冠
    tops = []
    for k in range(4):
        a = 2 * math.pi * k / 4 + 0.4
        p0 = (0, 0, 0.36 + (k % 2) * 0.03); p1 = (math.cos(a) * 0.045, math.sin(a) * 0.045, 0.44); p2 = (math.cos(a) * 0.085, math.sin(a) * 0.085, 0.5)
        parts.append(tube(f'tr_br{k}', [p0, p1, p2], 0.008, BARK(), sides=6))
        tops.append(p2)
    # 树冠：中间一大团 + 四周 4 团 + 顶上一团，团与团互相压着（连成一整片，不是分开的球）
    parts.append(blob('tr_crown0', 0.13, (0, 0, 0.57), GREEN(), 1, lod, 0.82))
    for k, (x, y, z) in enumerate(tops):
        parts.append(blob(f'tr_crown{k + 1}', 0.09, (x * 1.05, y * 1.05, z + 0.02), GREEN2() if k % 2 else GREEN(), k + 2, lod, 0.8))
    parts.append(blob('tr_crown5', 0.085, (0.01, -0.01, 0.67), GREEN2(), 9, lod, 0.8))
    return parts, {}

def bench(lod):
    """公园长椅：两片铸铁侧架（带扶手的轮廓挤出）→ 3 根座板 + 2 根靠背板（木）→ 侧架间的拉杆"""
    parts = []
    L = 0.22
    side = [(-0.03, 0.0), (-0.022, 0.0), (-0.02, 0.04), (0.02, 0.04), (0.024, 0.0), (0.032, 0.0), (0.028, 0.048), (0.032, 0.058), (0.03, 0.064), (-0.012, 0.064),
            (-0.02, 0.052), (-0.026, 0.1), (-0.034, 0.1), (-0.028, 0.05)]
    for s in (-1, 1):
        o = profile_solid(f'be_side{s}', side, 0.008, IRON(), bevel=0.0015 if lod == 0 else 0, seg=1)
        o.rotation_euler = (0, 0, math.pi / 2); o.location = (s * (L / 2 - 0.012), 0, 0)
        parts.append(o)
    for k in range(3):
        parts.append(rbox(f'be_seat{k}', (L, 0.014, 0.006), (0, -0.018 + k * 0.016, 0.05), material=WOODSL(), bevel=0.002 if lod == 0 else 0, seg=1))
    for k in range(2):
        parts.append(rbox(f'be_back{k}', (L, 0.006, 0.014), (0, 0.022 + k * 0.004, 0.072 + k * 0.02), material=WOODSL(), bevel=0.002 if lod == 0 else 0, seg=1, rot=(math.radians(-12), 0, 0)))
    parts.append(cyl('be_tie', 0.0025, L - 0.02, (0, 0.0, 0.02), (0, math.pi / 2, 0), material=IRON(), verts=6))
    return parts, {}

def bus_shelter(lod):
    """公交候车亭：4 根方钢立柱 → 微弧顶棚（带檐口和排水檐沟）→ 背板 3 块玻璃（带横档）→ 一侧发光灯箱广告 → 里面的长凳 → 门口站牌杆（圆牌）"""
    parts = []
    L, Dp, H = 0.42, 0.14, 0.3
    for i, (x, y) in enumerate(((-L / 2, -Dp / 2), (L / 2, -Dp / 2), (-L / 2, Dp / 2), (L / 2, Dp / 2))):
        parts.append(rbox(f'bs_post{i}', (0.012, 0.012, H), (x, y, H / 2), material=METAL(), bevel=0.002 if lod == 0 else 0, seg=1))
    # 顶棚：轮廓挤出的弧顶（沿 x 长）
    prof = [(-Dp / 2 - 0.02, 0.0), (Dp / 2 + 0.02, 0.0), (Dp / 2 + 0.02, 0.012)] + [((Dp / 2 + 0.02) * math.cos(math.pi * k / 8), 0.012 + 0.025 * math.sin(math.pi * k / 8)) for k in range(1, 8)] + [(-Dp / 2 - 0.02, 0.012)]
    roof = profile_solid('bs_roof', prof, L + 0.04, mat('P_ShelterRoof', hexc('#21c7c0'), rough=0.4), bevel=0.003 if lod == 0 else 0, seg=1)
    roof.rotation_euler = (0, 0, math.pi / 2); roof.location = (0, 0, H)
    parts.append(roof)
    parts.append(rbox('bs_gutter', (L + 0.04, 0.008, 0.008), (0, -Dp / 2 - 0.022, H + 0.004), material=METAL()))
    # 背板玻璃（后面 y = +Dp/2）
    for k in range(3):
        x = -L / 2 + L * (k + 0.5) / 3
        parts.append(rbox(f'bs_glass{k}', (L / 3 - 0.012, 0.003, H - 0.05), (x, Dp / 2, H / 2 + 0.015), material=GLASSP()))
        if k: parts.append(rbox(f'bs_mull{k}', (0.008, 0.008, H - 0.04), (-L / 2 + L * k / 3, Dp / 2, H / 2 + 0.015), material=METAL()))
    parts.append(rbox('bs_rail', (L, 0.008, 0.008), (0, Dp / 2, 0.02), material=METAL()))
    # 侧面灯箱（x = +L/2）
    parts.append(rbox('bs_adframe', (0.02, Dp - 0.01, H - 0.06), (L / 2, 0, H / 2 + 0.01), material=METAL(), bevel=0.003 if lod == 0 else 0, seg=1))
    for s in (-1, 1):
        parts.append(rbox(f'bs_ad{s}', (0.003, Dp - 0.03, H - 0.08), (L / 2 + s * 0.0105, 0, H / 2 + 0.01), material=mat('P_AdPanel', hexc('#ffe2b0'), rough=0.2, emit=hexc('#ffe2b0'), emit_strength=0.4)))
    # 长凳
    parts.append(rbox('bs_bench', (L * 0.6, 0.04, 0.008), (-0.03, Dp / 2 - 0.03, 0.06), material=WOODSL(), bevel=0.002 if lod == 0 else 0, seg=1))
    for s in (-1, 1):
        parts.append(rbox(f'bs_bleg{s}', (0.008, 0.03, 0.056), (-0.03 + s * L * 0.26, Dp / 2 - 0.03, 0.028), material=METAL()))
    # 站牌
    sx = -L / 2 - 0.05
    parts.append(cyl('bs_signpole', 0.005, 0.36, (sx, -Dp / 2, 0.18), material=METAL(), verts=8))
    parts.append(cyl('bs_sign', 0.035, 0.006, (sx, -Dp / 2, 0.33), (0, math.pi / 2, 0), material=mat('P_BusSign', hexc('#ff5fa2'), rough=0.4), verts=20 if lod == 0 else 12))
    parts.append(cyl('bs_signdot', 0.016, 0.008, (sx, -Dp / 2, 0.33), (0, math.pi / 2, 0), material=WHITE(), verts=16 if lod == 0 else 10))
    return parts, {}

def news_boxes(lod):
    """报箱 3 个并排：每个 = 箱体 + 斜顶 + 正面透明窗（窗框）+ 投币器 + 把手 + 四条腿"""
    parts = []
    cols = ['#e8382e', '#3e8ef7', '#ffd23f']
    for k, c in enumerate(cols):
        x = (k - 1) * 0.052
        m = mat(f'P_News{k}', hexc(c), rough=0.45)
        parts.append(rbox(f'nb_body{k}', (0.046, 0.04, 0.05), (x, 0, 0.055), material=m, bevel=0.003 if lod == 0 else 0, seg=1))
        top = profile_solid(f'nb_top{k}', [(-0.02, 0.0), (0.02, 0.0), (0.02, 0.008), (-0.02, 0.016)], 0.046, m, bevel=0.002 if lod == 0 else 0, seg=1)
        top.rotation_euler = (0, 0, math.pi / 2); top.location = (x, 0, 0.08)
        parts.append(top)
        parts.append(rbox(f'nb_win{k}', (0.034, 0.003, 0.026), (x, -0.0205, 0.06), material=GLASSP()))
        parts.append(rbox(f'nb_coin{k}', (0.012, 0.006, 0.014), (x + 0.012, -0.022, 0.087 - 0.004), material=METAL()))
        parts.append(rbox(f'nb_hand{k}', (0.016, 0.006, 0.004), (x, -0.023, 0.044), material=METAL()))
        for i, (sx, sy) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):
            parts.append(rbox(f'nb_leg{k}{i}', (0.004, 0.004, 0.03), (x + sx * 0.019, sy * 0.016, 0.015), material=IRON()))
    return parts, {}

def mailbox(lod):
    """邮筒（通用款，不带任何标志）：圆顶箱体（轮廓挤出）+ 投信口（带翻盖）+ 4 条腿 + 腿间横撑"""
    parts = []
    m = mat('P_Mailbox', hexc('#2f6fd6'), rough=0.4)
    prof = [(-0.025, 0.0), (0.025, 0.0), (0.025, 0.06)] + [(0.025 * math.cos(math.pi * k / 8), 0.06 + 0.025 * math.sin(math.pi * k / 8)) for k in range(1, 8)] + [(-0.025, 0.06)]
    body = profile_solid('mb_body', prof, 0.045, m, bevel=0.003 if lod == 0 else 0, seg=2)
    body.location = (0, 0, 0.035); parts.append(body)
    parts.append(rbox('mb_slot', (0.03, 0.006, 0.008), (0, -0.0235, 0.105), material=DARKC()))
    parts.append(rbox('mb_flap', (0.034, 0.008, 0.01), (0, -0.026, 0.112), material=m, bevel=0.002 if lod == 0 else 0, seg=1, rot=(math.radians(-20), 0, 0)))
    parts.append(rbox('mb_band', (0.052, 0.047, 0.006), (0, 0, 0.065), material=WHITE()))
    for i, (sx, sy) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):
        parts.append(rbox(f'mb_leg{i}', (0.006, 0.006, 0.036), (sx * 0.02, sy * 0.017, 0.018), material=IRON()))
    parts.append(rbox('mb_brace', (0.044, 0.004, 0.004), (0, -0.017, 0.01), material=IRON()))
    return parts, {}

def bike_rack(lod):
    """自行车架（3 个倒 U 形钢管 + 底部扁钢）+ 一辆靠着的自行车（两轮：胎 + 圈 + 辐条；车架三角；车座；车把；脚踏）"""
    parts = []
    for k in range(3):
        x = (k - 1) * 0.06
        parts.append(tube(f'br_hoop{k}', [(x, -0.03, 0.0), (x, -0.03, 0.06), (x, -0.02, 0.072), (x, 0.02, 0.072), (x, 0.03, 0.06), (x, 0.03, 0.0)], 0.004, METAL(), sides=8))
    parts.append(rbox('br_base', (0.15, 0.008, 0.004), (0, 0, 0.002), material=IRON()))
    # 自行车：沿 y 方向，靠在中间车架的左侧
    bx = -0.018
    R = 0.036
    frame_m = mat('P_Bike', hexc('#ff5fa2'), rough=0.4)
    for s, y in (('f', -0.06), ('r', 0.06)):
        parts.append(torus(f'bk_tire{s}', R, 0.004, (bx, y, R + 0.004), (0, math.pi / 2, 0), material=RUBBER(), seg=24 if lod == 0 else 14, sides=6))
        parts.append(torus(f'bk_rim{s}', R - 0.004, 0.0015, (bx, y, R + 0.004), (0, math.pi / 2, 0), material=METAL(), seg=20 if lod == 0 else 12, sides=4))
        if lod == 0:
            for k in range(8):
                a = math.pi * k / 8
                parts.append(rbox(f'bk_sp{s}{k}', (0.001, (R - 0.005) * 2, 0.001), (bx, y, R + 0.004), material=METAL(), rot=(a, 0, 0)))
        parts.append(cyl(f'bk_hub{s}', 0.004, 0.012, (bx, y, R + 0.004), (0, math.pi / 2, 0), material=METAL(), verts=8))
    zc = R + 0.004
    pts = {'rear': (bx, 0.06, zc), 'bb': (bx, 0.0, zc - 0.002), 'seat': (bx, 0.018, zc + 0.05), 'head': (bx, -0.045, zc + 0.052), 'front': (bx, -0.06, zc)}
    for a, b in (('rear', 'bb'), ('bb', 'seat'), ('seat', 'head'), ('bb', 'head'), ('rear', 'seat'), ('head', 'front')):
        parts.append(tube(f'bk_{a}{b}', [pts[a], pts[b]], 0.003, frame_m, sides=6))
    parts.append(tube('bk_seatpost', [pts['seat'], (bx, 0.022, zc + 0.062)], 0.0022, METAL(), sides=6))
    parts.append(rbox('bk_saddle', (0.012, 0.024, 0.006), (bx, 0.024, zc + 0.065), material=DARKC(), bevel=0.003 if lod == 0 else 0, seg=1))
    parts.append(tube('bk_stem', [pts['head'], (bx, -0.048, zc + 0.066)], 0.0022, METAL(), sides=6))
    parts.append(tube('bk_bar', [(bx - 0.024, -0.042, zc + 0.068), (bx, -0.048, zc + 0.066), (bx + 0.024, -0.042, zc + 0.068)], 0.002, METAL(), sides=6))
    parts.append(cyl('bk_crank', 0.008, 0.004, (bx, 0.0, zc - 0.002), (0, math.pi / 2, 0), material=METAL(), verts=12))
    parts.append(rbox('bk_pedal', (0.012, 0.006, 0.003), (bx - 0.01, 0.006, zc - 0.012), material=DARKC()))
    # 整辆车往车架方向侧倾 8°（靠在车架上）
    return parts, {}

def parking_meter(lod):
    """停车计时器：方底座 + 立柱 + 机头（圆角盒 + 圆顶表盘窗 + 指针 + 投币口 + 旋钮）"""
    parts = []
    parts.append(rbox('pm_base', (0.016, 0.016, 0.006), (0, 0, 0.003), material=IRON()))
    parts.append(cyl('pm_post', 0.004, 0.1, (0, 0, 0.05), material=METAL(), verts=8))
    m = mat('P_Meter', hexc('#c9cdd4'), rough=0.35, metal=0.7)
    parts.append(rbox('pm_head', (0.022, 0.018, 0.026), (0, 0, 0.11), material=m, bevel=0.005 if lod == 0 else 0, seg=2))
    parts.append(sphere('pm_dome', 0.009, (0, -0.009, 0.115), material=GLASSP(), scale=(1, 0.5, 1), seg=12, rings=6))
    parts.append(rbox('pm_needle', (0.001, 0.002, 0.007), (0.002, -0.012, 0.115), material=RED(), rot=(0, math.radians(30), 0)))
    parts.append(rbox('pm_coin', (0.006, 0.003, 0.002), (0, -0.0095, 0.1), material=DARKC()))
    parts.append(cyl('pm_knob', 0.003, 0.004, (0.012, 0, 0.104), (0, math.pi / 2, 0), material=METAL(), verts=8))
    return parts, {}

def planter(lod):
    """花箱：木板箱（4 面板 + 角柱 + 压顶）+ 土 + 叶丛 + 三色小花"""
    parts = []
    W_, D_, H_ = 0.11, 0.05, 0.04
    for k, (sx, sy, lx, ly) in enumerate(((W_, 0.006, 0, -D_ / 2), (W_, 0.006, 0, D_ / 2), (0.006, D_, -W_ / 2, 0), (0.006, D_, W_ / 2, 0))):
        parts.append(rbox(f'pl_board{k}', (sx, sy, H_), (lx, ly, H_ / 2), material=WOODSL(), bevel=0.0015 if lod == 0 else 0, seg=1))
    for i, (sx, sy) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):
        parts.append(rbox(f'pl_post{i}', (0.009, 0.009, H_ + 0.004), (sx * W_ / 2, sy * D_ / 2, H_ / 2 + 0.002), material=BARK()))
    parts.append(rbox('pl_soil', (W_ - 0.006, D_ - 0.006, 0.004), (0, 0, H_ - 0.004), material=mat('P_Soil', hexc('#4a3a30'), rough=0.95)))
    rnd = random.Random(5)
    for k in range(5):
        parts.append(blob(f'pl_bush{k}', 0.018, (-0.04 + k * 0.02, rnd.uniform(-0.008, 0.008), H_ + 0.008), GREEN() if k % 2 else GREEN2(), 20 + k, lod, 0.8))
    fc = ['#ff5fa2', '#ffd23f', '#8e5cf7']
    for k in range(7 if lod == 0 else 4):
        parts.append(sphere(f'pl_fl{k}', 0.006, (-0.045 + k * 0.015, rnd.uniform(-0.012, 0.012), H_ + 0.022 + rnd.uniform(0, 0.006)), material=mat(f'P_Flower{k % 3}', hexc(fc[k % 3]), rough=0.5), seg=8, rings=5))
    return parts, {}

def striped_canopy(name, R, H, n, m1, m2, loc, lod):
    """条纹遮阳伞面：锥面按扇区交替两种材质"""
    bm = bmesh.new()
    seg = n * (2 if lod == 0 else 1)
    apex = bm.verts.new((loc[0], loc[1], loc[2] + H))
    ring = [bm.verts.new((loc[0] + R * math.cos(2 * math.pi * k / seg), loc[1] + R * math.sin(2 * math.pi * k / seg), loc[2])) for k in range(seg)]
    for k in range(seg):
        f = bm.faces.new((apex, ring[k], ring[(k + 1) % seg])); f.material_index = (k * n // seg) % 2
    # 垂边（短裙边）
    low = [bm.verts.new((v.co.x, v.co.y, v.co.z - 0.01)) for v in ring]
    for k in range(seg):
        f = bm.faces.new((ring[k], low[k], low[(k + 1) % seg], ring[(k + 1) % seg])); f.material_index = (k * n // seg) % 2
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(m1); ob.data.materials.append(m2)
    return ob

def food_cart(lod):
    """热狗餐车：圆角车体（不锈钢）+ 前面板（彩色）+ 两个轮子（胎 + 轮毂）+ 支腿 + 推把 + 台面上的调料瓶 + 伞杆 + 条纹遮阳伞"""
    parts = []
    L, Wc, Hc = 0.16, 0.08, 0.07
    z0 = 0.03
    parts.append(rbox('fc_body', (L, Wc, Hc), (0, 0, z0 + Hc / 2), material=METAL(), bevel=0.01 if lod == 0 else 0, seg=2))
    parts.append(rbox('fc_panel', (L - 0.02, 0.004, Hc - 0.02), (0, -Wc / 2 - 0.001, z0 + Hc / 2), material=mat('P_CartPanel', hexc('#ffd23f'), rough=0.4), bevel=0.004 if lod == 0 else 0, seg=1))
    parts.append(rbox('fc_top', (L + 0.006, Wc + 0.006, 0.006), (0, 0, z0 + Hc + 0.003), material=METAL()))
    for s in (-1, 1):
        parts.append(torus(f'fc_tire{s}', 0.022, 0.006, (L / 2 - 0.035, s * (Wc / 2 + 0.006), 0.028), (math.pi / 2, 0, 0), material=RUBBER(), seg=18 if lod == 0 else 10, sides=6))
        parts.append(cyl(f'fc_hub{s}', 0.014, 0.006, (L / 2 - 0.035, s * (Wc / 2 + 0.006), 0.028), (math.pi / 2, 0, 0), material=WHITE(), verts=14))
    parts.append(rbox('fc_leg', (0.006, Wc - 0.02, z0), (-L / 2 + 0.015, 0, z0 / 2), material=IRON()))
    parts.append(tube('fc_handle', [(-L / 2 + 0.005, -Wc / 2 + 0.008, z0 + Hc - 0.01), (-L / 2 - 0.035, -Wc / 2 + 0.008, z0 + Hc + 0.01), (-L / 2 - 0.035, Wc / 2 - 0.008, z0 + Hc + 0.01), (-L / 2 + 0.005, Wc / 2 - 0.008, z0 + Hc - 0.01)], 0.003, METAL(), sides=6))
    zt = z0 + Hc + 0.006
    for k, (c, x) in enumerate((('#e8382e', 0.03), ('#ffd23f', 0.045))):
        parts.append(lathe_z(f'fc_bottle{k}', [(0.006, 0.0), (0.006, 0.022), (0.003, 0.028), (0.0015, 0.034), (0.0, 0.035)], 10, mat(f'P_Bottle{k}', hexc(c), rough=0.3), loc=(x, 0.02, zt)))
    parts.append(cyl('fc_pole', 0.003, 0.2, (0.0, 0.0, zt + 0.1), material=METAL(), verts=8))
    parts.append(striped_canopy('fc_umb', 0.12, 0.05, 8, mat('P_UmbA', hexc('#ff5fa2'), rough=0.5), WHITE(), (0.0, 0.0, zt + 0.19), lod))
    parts.append(sphere('fc_umbtip', 0.006, (0, 0, zt + 0.245), material=METAL(), seg=8, rings=5))
    return parts, {}

def manhole(lod):
    """井盖（路面上）：铸铁圆盖 + 外圈 + 同心圆和十字花纹凸起"""
    parts = []
    seg = 24 if lod == 0 else 14
    parts.append(cyl('mh_ring', 0.034, 0.0015, (0, 0, 0.00075), material=IRON(), verts=seg))
    parts.append(cyl('mh_lid', 0.03, 0.002, (0, 0, 0.001), material=mat('P_Manhole', hexc('#4a4650'), rough=0.6, metal=0.5), verts=seg))
    if lod == 0:
        for k, r in enumerate((0.012, 0.022)):
            parts.append(torus(f'mh_tr{k}', r, 0.0012, (0, 0, 0.002), material=IRON(), seg=seg, sides=4))
        for k in range(4):
            parts.append(rbox(f'mh_bar{k}', (0.052, 0.002, 0.0012), (0, 0, 0.0022), material=IRON(), rot=(0, 0, math.pi * k / 4)))
    return parts, {}

def storm_drain(lod):
    """雨水口（路边）：铸铁框 + 一排格条"""
    parts = []
    parts.append(rbox('sd_frame', (0.06, 0.03, 0.0016), (0, 0, 0.0008), material=IRON()))
    for k in range(7 if lod == 0 else 4):
        parts.append(rbox(f'sd_bar{k}', (0.004, 0.024, 0.0012), (-0.024 + k * 0.008 * (6 / (6 if lod == 0 else 3)), 0, 0.0018), material=DARKC()))
    return parts, {}

# ---------------- 界面载体 / 虚拟工作台 ----------------
def sawhorse(lod):
    """木马架（虚拟工作台的腿）：顶梁（方木）→ 两端各一对 A 字斜腿（插在镀锌折叠铰链盒里）→ 腿间横撑 → 腿脚斜切。原点 = 地面中心，长沿 X。单位同上（模型 × 10）"""
    parts = []
    L, Hh = 7.0, 7.4                     # 长 0.7 m、高 0.74 m（游戏尺寸）
    wood = mat('P_Sawhorse', hexc('#c99a62'), rough=0.7)
    parts.append(rbox('sh_beam', (L, 0.38, 0.38), (0, 0, Hh - 0.19), material=wood, bevel=0.03 if lod == 0 else 0, seg=1))
    spread = 1.6
    for e in (-1, 1):
        x = e * (L / 2 - 0.6)
        parts.append(rbox(f'sh_bracket{e}', (0.5, 0.6, 0.5), (x, 0, Hh - 0.45), material=METAL(), bevel=0.02 if lod == 0 else 0, seg=1))
        for s in (-1, 1):
            top = Vector((x, s * 0.18, Hh - 0.5)); bot = Vector((x + e * 0.35, s * spread, 0.0))
            d = bot - top; ln = d.length
            leg = rbox(f'sh_leg{e}{s}', (0.3, 0.3, ln), tuple((top + bot) / 2), material=wood, bevel=0.025 if lod == 0 else 0, seg=1)
            leg.rotation_euler = Vector((0, 0, 1)).rotation_difference(d.normalized()).to_euler()
            parts.append(leg)
        # 横撑：两腿之间
        y = spread * 0.55
        parts.append(rbox(f'sh_brace{e}', (0.16, 2 * y, 0.3), (x + e * 0.2, 0, Hh * 0.42), material=wood, bevel=0.015 if lod == 0 else 0, seg=1))
    return parts, {}

def plywood(lod):
    """胶合板台面：板（顶面浅木 + 侧边层板纹）+ 一圈封边条 + 四角的螺丝。原点 = 板底中心，尺寸由 Unity 缩放（1 × 1 模型单位）"""
    parts = []
    top = mat('P_Plywood', hexc('#d8b17a'), rough=0.65)
    edge = mat('P_PlyEdge', hexc('#b88d58'), rough=0.7)
    parts.append(rbox('pw_board', (10, 10, 0.18), (0, 0, 0.09), material=top, bevel=0.02 if lod == 0 else 0, seg=1))
    for s in (-1, 1):
        parts.append(rbox(f'pw_edgeX{s}', (10.04, 0.04, 0.16), (0, s * 5.0, 0.09), material=edge))
        parts.append(rbox(f'pw_edgeY{s}', (0.04, 10.04, 0.16), (s * 5.0, 0, 0.09), material=edge))
    return parts, {}


# ---------------- 吊钩（撞车后把残骸从云里吊走）----------------
def taper_tube(name, pts, radii, material, sides=12):
    """沿折线扫圆管，每个点各自的半径（钩身：钩柄粗 → 钩底最粗 → 钩尖细）；两头封口"""
    bm = bmesh.new(); P = [Vector(p) for p in pts]; rings = []; prev = None
    for i, p in enumerate(P):
        t = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized()
        a = t.orthogonal().normalized() if prev is None else (prev - t * prev.dot(t)).normalized()
        prev = a; b = t.cross(a)
        rings.append([bm.verts.new(p + (a * math.cos(2 * math.pi * k / sides) + b * math.sin(2 * math.pi * k / sides)) * radii[i]) for k in range(sides)])
    for i in range(len(rings) - 1):
        for k in range(sides):
            bm.faces.new((rings[i][k], rings[i][(k + 1) % sides], rings[i + 1][(k + 1) % sides], rings[i + 1][k]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = _obj(name, bm, material)
    for f in ob.data.polygons: f.use_smooth = True
    return ob

def crane_hook(lod):
    """起重吊钩（卡通比例）：顶部旋转吊环 → 旋转颈 → 滑轮组（两块黄色夹板 + 中间带绳槽的滑轮 + 滑轮轴 + 四根贯穿螺栓和螺母 + 夹板斜纹警示条）
    → 下横梁 → 六角螺母 → 钩柄 → 钩身（钩柄粗、钩底最粗、钩尖细）→ 安全舌（带小弹簧）。原点 = 吊环顶（绳子挂点），钩子往 -Z 挂。单位同上（游戏 × 10）"""
    parts = []
    seg = 24 if lod == 0 else 12
    yellow = mat('P_HookYellow', hexc('#ffcf3a'), rough=0.45)
    red = mat('P_HookRed', hexc('#e8382e'), rough=0.4)
    steel = METAL(); dark = DARKC()
    # 吊环（竖在 XZ 面里）+ 旋转颈
    parts.append(torus('hk_eye', 0.032, 0.009, (0, 0, -0.035), (math.pi / 2, 0, 0), material=steel, seg=seg, sides=8 if lod else 10))
    parts.append(cyl('hk_neck', 0.013, 0.03, (0, 0, -0.078), material=steel, verts=seg))
    parts.append(cyl('hk_collar', 0.02, 0.012, (0, 0, -0.096), material=dark, verts=seg))
    # 滑轮组：两块夹板（Y 向两侧），中间夹着滑轮
    zc = -0.175
    for sgn in (-1, 1):
        parts.append(rbox(f'hk_cheek{sgn + 1}', (0.13, 0.016, 0.15), (0, sgn * 0.031, zc), bevel=0.012, seg=3 if lod == 0 else 2, material=yellow))
        if lod == 0:
            for k in range(3):   # 夹板外侧的斜纹警示条（黑）：转 35° 后整条都要落在夹板面内（板宽 0.13、高 0.15，四周留 1 cm 倒角）
                ln = 0.085 if k == 1 else 0.05
                st = rbox(f'hk_stripe{sgn + 1}_{k}', (0.014, 0.003, ln), (-0.03 + k * 0.03, sgn * 0.0405, zc), bevel=0.001, seg=1, material=dark)
                st.rotation_euler = (0, math.radians(35), 0); parts.append(st)
        for k, (bx, bz) in enumerate([(-0.045, zc + 0.05), (0.045, zc + 0.05), (-0.045, zc - 0.05), (0.045, zc - 0.05)]):
            parts.append(cyl(f'hk_nut{sgn + 1}_{k}', 0.0085, 0.008, (bx, sgn * 0.043, bz), (math.pi / 2, 0, 0), material=steel, verts=6))
    for k, (bx, bz) in enumerate([(-0.045, zc + 0.05), (0.045, zc + 0.05), (-0.045, zc - 0.05), (0.045, zc - 0.05)]):
        parts.append(cyl(f'hk_bolt{k}', 0.0055, 0.09, (bx, 0, bz), (math.pi / 2, 0, 0), material=steel, verts=8))
    # 滑轮：绕 Y 轴车削，外圈有绳槽；轴穿过两块夹板
    sheave = lathe_y('hk_sheave', [(0.012, -0.014), (0.046, -0.014), (0.05, -0.012), (0.04, -0.004), (0.038, 0.0), (0.04, 0.004), (0.05, 0.012), (0.046, 0.014), (0.012, 0.014)], seg=seg, material=dark, loc=(0, 0, zc + 0.01))
    parts.append(sheave)
    parts.append(cyl('hk_axle', 0.011, 0.1, (0, 0, zc + 0.01), (math.pi / 2, 0, 0), material=steel, verts=seg // 2))
    for sgn in (-1, 1):
        parts.append(cyl(f'hk_axlecap{sgn + 1}', 0.016, 0.006, (0, sgn * 0.05, zc + 0.01), (math.pi / 2, 0, 0), material=steel, verts=seg // 2))
    # 下横梁 + 螺母 + 钩柄
    parts.append(rbox('hk_cross', (0.11, 0.08, 0.026), (0, 0, -0.262), bevel=0.006, seg=2, material=dark))
    parts.append(cyl('hk_hexnut', 0.021, 0.022, (0, 0, -0.287), material=steel, verts=6))
    parts.append(cyl('hk_shank', 0.0135, 0.04, (0, 0, -0.316), material=red, verts=seg // 2))
    # 钩身：钩柄往下 → 绕钩底圆弧 → 往上收成钩尖（XZ 面）
    R, cx, cz = 0.046, 0.046, -0.40
    pts, radii = [(0, 0, -0.334), (0, 0, -0.37)], [0.0155, 0.0165]
    n = 14 if lod == 0 else 8
    for i in range(n + 1):
        a = math.radians(180 + 215 * i / n)            # 从左侧 180° 经过钩底 270° 绕到右上 35°
        pts.append((cx + R * math.cos(a), 0, cz + R * math.sin(a)))
        k = i / n
        radii.append(0.0175 if k < 0.45 else 0.0175 - (k - 0.45) / 0.55 * 0.0115)
    parts.append(taper_tube('hk_hook', pts, radii, red, sides=12 if lod == 0 else 8))
    # 安全舌：从钩柄内侧斜到钩尖，薄钢片 + 枢轴 + 小弹簧
    tip = Vector(pts[-1]); piv = Vector((0.014, 0, -0.35))
    d = tip - piv; L = d.length
    latch = rbox('hk_latch', (L * 0.98, 0.012, 0.0035), ((piv + tip) / 2) + Vector((0, 0, 0.002)), bevel=0.0012, seg=1, material=steel)
    latch.rotation_euler = (0, -math.atan2(d.z, d.x), 0); parts.append(latch)
    parts.append(cyl('hk_pivot', 0.005, 0.02, tuple(piv), (math.pi / 2, 0, 0), material=steel, verts=8))
    if lod == 0:
        coil = [(piv.x + 0.004 + 0.0045 * math.cos(t), 0.006 * math.sin(t) * 0.0 + (t / (6 * math.pi) - 0.5) * 0.012, piv.z + 0.006 + 0.0045 * math.sin(t)) for t in [i * 0.4 for i in range(int(6 * math.pi / 0.4) + 1)]]
        parts.append(tube('hk_spring', coil, 0.0011, steel, sides=5))
    return parts, {}

def rope(lod):
    """三股绞绳：一段 1.0 长（游戏 0.1 m），原点在底端、沿 +Z；Unity 里按需要的长度拉伸 Z"""
    parts = []
    hemp = mat('P_Rope', hexc('#d9c49a'), rough=0.85)
    turns = 8; n = 80 if lod == 0 else 32
    for k in range(3):
        ph = 2 * math.pi * k / 3
        pts = [(0.0042 * math.cos(ph + 2 * math.pi * turns * i / n), 0.0042 * math.sin(ph + 2 * math.pi * turns * i / n), i / n) for i in range(n + 1)]
        parts.append(tube(f'rp_strand{k}', pts, 0.0042, hemp, sides=6 if lod == 0 else 4))
    return parts, {}

BUILDERS = {'trafficlight': traffic_light, 'streetlamp': street_lamp, 'hydrant': hydrant, 'trashcan': trash_can, 'boombox': boombox_stack,
            'hoop': hoop, 'cone': traffic_cone, 'bollard': bollard, 'paintcan': paint_can, 'sneakers': sneakers,
            'tree': street_tree, 'bench': bench, 'busstop': bus_shelter, 'newsbox': news_boxes, 'mailbox': mailbox, 'bikerack': bike_rack,
            'meter': parking_meter, 'planter': planter, 'foodcart': food_cart, 'manhole': manhole, 'drain': storm_drain,
            'sawhorse': sawhorse, 'plywood': plywood, 'hook': crane_hook, 'rope': rope}

def tri_count(ob): return sum(len(p.vertices) - 2 for p in ob.data.polygons)

results = {}
for k, fn in BUILDERS.items():
    if WANT != ['all'] and k not in WANT: continue
    objs = []
    for lod in (0, 1):
        parts, sep = fn(lod)
        ob = join(parts, f'{k}_LOD{lod}')
        for o_ in bpy.context.selected_objects: o_.select_set(False)
        ob.select_set(True); bpy.context.view_layer.objects.active = ob
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        bake_vertex_detail(ob, dist=0.03, rays=24)
        # 独立零件挂在本体下面（Unity 里是子物体，按名字找）
        for nm, so in sep.items():
            apply_all(so)
            for o_ in bpy.context.selected_objects: o_.select_set(False)
            so.select_set(True); bpy.context.view_layer.objects.active = so
            bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
            so.name = f'{nm}_LOD{lod}' if lod else nm
            so.parent = ob
            bake_vertex_detail(so, dist=0.03, rays=8)
        objs.append((ob, list(sep.values())))
    print(f'[tris] {k}: LOD0 {tri_count(objs[0][0]) + sum(tri_count(s) for s in objs[0][1])}  LOD1 {tri_count(objs[1][0]) + sum(tri_count(s) for s in objs[1][1])}  独立零件 {len(objs[0][1])}', flush=True)
    export_fbx([objs[0][0]] + objs[0][1] + [objs[1][0]] + objs[1][1], os.path.join(OUT, f'prop_{k}.fbx'))
    results[k] = objs

if WANT == ['all']: write_materials_json(os.path.join(OUT, 'materials.json'))

if PREVIEW and results:
    preview_setup(res=(2000, 1000)); preview_env()
    for m in bpy.data.materials:
        n = m.name
        if (n.startswith('P_') or n.startswith('C_')) and n not in ('P_Globe', 'P_Ring', 'P_LensOff'):
            detail_material(m, 'metal' if n in ('C_Metal', 'P_Can', 'P_Boombox') else 'plain')
    names = list(results.keys())
    x = 0
    for k in names:
        ob, sep = results[k][1]; ob.hide_render = True
        for s in sep: s.hide_render = True
        ob0, _ = results[k][0]
        ob0.location = (x, 0, 0.16 if k == 'sneakers' else 0.5 if k == 'hook' else 0); x += 0.32     # 吊钩挂在原点下方，同样抬起来     # 球鞋挂在原点下方，预览时抬起来
    preview_camera((x / 2 - 0.16, 0, 0.2), x * 0.62 + 0.4, elev=18, azim=-80, lens=50)
    render(os.path.join(OUT, 'preview.png'))
    for k in names:
        for kk in names: results[kk][0][0].hide_render = kk != k; [setattr(s, 'hide_render', kk != k) for s in results[kk][0][1]]
        ob0 = results[k][0][0]
        zs = [(o_.matrix_world @ v.co).z for o_ in [ob0] + results[k][0][1] for v in o_.data.vertices]
        z0, z1 = min(zs), max(zs)
        preview_camera((ob0.location.x, 0, (z0 + z1) / 2), (z1 - z0) * 3.3 + 0.12, elev=22, azim=-115, lens=50)   # 50mm 横幅竖向视场约 20°，高度 × 3.3 才放得下
        render(os.path.join(OUT, f'{k}.png'))
        if k == 'trafficlight':      # 信号机头特写
            preview_camera((ob0.location.x, 0, z1 - 0.2), 1.25, elev=12, azim=-115, lens=50)
            render(os.path.join(OUT, f'{k}_head.png'))
