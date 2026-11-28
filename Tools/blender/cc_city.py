# 嘻哈涂鸦城的楼房（真实结构 + 卡通表达）。单位 = 游戏尺寸 × 10，和车一致。
# 用法：Blender -b -P cc_city.py -- <输出目录> <楼名,楼名|all> [preview]
# 楼名：b<占地><层数>，占地 88 / 86 / 68 / 66 / 55（单位 cm，前一位是正面宽、后一位是进深），层数 1–5，例如 b884
#
# 结构：勒脚 → 一层店面（卷帘门 / 开着的店铺玻璃 + 门、卷帘箱、导轨、店招、雨棚）→ 腰线 → 上层窗（挖出窗洞，玻璃 + 窗框 + 窗格 + 窗台 + 过梁）
#       → 转角壁柱 → 檐口 + 女儿墙 + 压顶 → 屋顶（油毡、楼梯间、空调外机、水塔、透气管）→ 侧面消防梯（砖楼 3 层以上）→ 落水管
# 正面 = -Y（Unity 里是 +Z，朝玩家），坐标原点在占地中心的地面上。
import bpy, bmesh, sys, math, os, random
from mathutils import Vector
sys.path.insert(0, os.path.dirname(__file__))
from cc_lib import *

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else '/tmp/cc_city'
WANT = (args[1] if len(args) > 1 else 'all').split(',')
PREVIEW = 'preview' in args
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
TEX = os.path.join(ROOT, 'ArtSource', 'CityTex')
LIV = os.path.join(ROOT, 'ArtSource', 'Livery')
os.makedirs(OUT, exist_ok=True)
reset()

LOTS = {'88': (0.8, 0.8), '86': (0.8, 0.6), '68': (0.6, 0.8), '66': (0.6, 0.6), '55': (0.5, 0.5)}
G, F, PAR = 0.32, 0.28, 0.07          # 一层层高、标准层层高、女儿墙高

def tex_mat(name, path, color=(1, 1, 1), rough=0.8):
    if name in MATS: return MATS[name]
    m = mat(name, color, rough=rough)
    nt = m.node_tree; b = nt.nodes['Principled BSDF']
    tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = bpy.data.images.load(path, check_existing=True)
    nt.links.new(tx.outputs['Color'], b.inputs['Base Color'])
    return m

WALL_BRICK = lambda: tex_mat('C_WallBrick', os.path.join(TEX, 'brick.png'))
WALL_STUCCO = lambda: mat('C_WallStucco', hexc('#f4efe8'), rough=0.85)
TRIM = lambda: mat('C_Trim', hexc('#f2ede4'), rough=0.6)
STONE = lambda: mat('C_Stone', hexc('#d8d2c8'), rough=0.75)
PLINTH = lambda: mat('C_Plinth', hexc('#8f8a92'), rough=0.85)
WGLASS = lambda: mat('C_WinGlass', hexc('#2c3a56'), rough=0.12, emit=hexc('#ffd59a'), emit_strength=0.0)
SHOPGLASS = lambda: mat('C_ShopGlass', hexc('#3a4a66'), rough=0.1, emit=hexc('#ffe2b0'), emit_strength=0.0)
FRAMEC = lambda: mat('C_WinFrame', hexc('#ffffff'), rough=0.5)
SHUTTER = lambda: mat('C_Shutter', hexc('#b9bec7'), rough=0.45, metal=0.6)
IRON = lambda: mat('C_Iron', hexc('#3b3f46'), rough=0.55, metal=0.4)
ROOF = lambda: tex_mat('C_Roof', os.path.join(TEX, 'roof.png'), rough=0.9)
CONC = lambda: mat('C_Concrete', hexc('#a8a4a8'), rough=0.9)
WOOD = lambda: mat('C_Wood', hexc('#a8693e'), rough=0.75)
DOORC = lambda: mat('C_Door', hexc('#5a3e6e'), rough=0.5)
METAL = lambda: mat('C_Metal', hexc('#c9cdd4'), rough=0.35, metal=0.85)
DARKC = lambda: mat('C_Dark', hexc('#25222b'), rough=0.85)
SIGNS = [lambda: mat('C_SignPink', hexc('#ff5fa2'), rough=0.45), lambda: mat('C_SignTeal', hexc('#21c7c0'), rough=0.45),
         lambda: mat('C_SignYellow', hexc('#ffd23f'), rough=0.45), lambda: mat('C_SignPurple', hexc('#8e5cf7'), rough=0.45)]

# ---------------- 立面坐标系 ----------------
class Face:
    """一个立面：原点在这一面墙的底边中点，t = 站在楼前看的“右手”方向，n = 朝外法线，L = 这一面的长度"""
    def __init__(self, key, w, d):
        self.key = key
        if key == 'F': self.o, self.t, self.n, self.L = Vector((0, -d / 2, 0)), Vector((1, 0, 0)), Vector((0, -1, 0)), w
        if key == 'B': self.o, self.t, self.n, self.L = Vector((0, d / 2, 0)), Vector((-1, 0, 0)), Vector((0, 1, 0)), w
        if key == 'R': self.o, self.t, self.n, self.L = Vector((w / 2, 0, 0)), Vector((0, 1, 0)), Vector((1, 0, 0)), d
        if key == 'L': self.o, self.t, self.n, self.L = Vector((-w / 2, 0, 0)), Vector((0, -1, 0)), Vector((-1, 0, 0)), d
    def p(self, u, z, out=0.0):
        return self.o + self.t * u + self.n * out + Vector((0, 0, z))
    def size(self, su, sn, sz):
        return (abs(self.t.x) * su + abs(self.n.x) * sn, abs(self.t.y) * su + abs(self.n.y) * sn, sz)
    def box(self, name, u, z, out, su, sn, sz, material, bevel=0.0, seg=1, taper=None):
        """立面上的方块：u / z 是中心，out 是中心离墙面的距离（正 = 往外），su 沿墙、sn 垂直墙、sz 高"""
        kw = {}
        if taper: kw['taper'] = taper
        return rbox(name, self.size(su, sn, sz), tuple(self.p(u, z, out)), bevel=bevel, seg=seg, material=material, **kw)

def bays(L, ww, margin=0.09, gap=0.07):
    """一面墙放几扇窗：窗宽 ww，两头留 margin，窗间距至少 gap；返回窗中心的 u 坐标"""
    n = max(1, int((L - 2 * margin + gap) // (ww + gap)))
    if n == 1: return [0.0]
    step = (L - 2 * margin - ww) / (n - 1)
    return [-L / 2 + margin + ww / 2 + step * i for i in range(n)]

def uv_box(ob, tile):
    """按面朝向做方盒投影 UV（世界坐标 / tile），砖缝在所有面上都是同一个尺寸、横平竖直"""
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me)
    uvl = bm.loops.layers.uv.get('UVMap') or bm.loops.layers.uv.new('UVMap')
    mw = ob.matrix_world
    for f in bm.faces:
        n = f.normal
        for l in f.loops:
            c = mw @ l.vert.co
            if abs(n.z) > max(abs(n.x), abs(n.y)): uv = (c.x, c.y)
            elif abs(n.x) > abs(n.y): uv = (c.y * (1 if n.x > 0 else -1), c.z)
            else: uv = (c.x * (-1 if n.y > 0 else 1), c.z)
            l[uvl].uv = (uv[0] / tile, uv[1] / tile)
    bm.to_mesh(me); bm.free()

def tag_window(ob, rnd):
    """玻璃的顶点色蓝通道 = 这扇窗的随机数（Unity 夜里按它决定哪些窗先亮）"""
    me = ob.data
    if 'Col' not in me.color_attributes: me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    col = me.color_attributes['Col']
    for i in range(len(me.loops)): col.data[i].color = (1, 0.5, 0.06 + 0.94 * rnd, 1)   # 0 留给“不是窗户”

def merged_cutter(name, cutters, material=None):
    """很多块切刀合成一个物体，只做一次布尔"""
    for c in cutters: apply_all(c)
    for o in bpy.context.selected_objects: o.select_set(False)
    for c in cutters: c.select_set(True)
    bpy.context.view_layer.objects.active = cutters[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active; ob.name = name
    if material:
        ob.data.materials.clear(); ob.data.materials.append(material)
    return ob

def boolean(ob, cutter, transfer=False):
    md = ob.modifiers.new('cut', 'BOOLEAN'); md.operation = 'DIFFERENCE'; md.object = cutter; md.solver = 'EXACT'
    if transfer: md.material_mode = 'TRANSFER'
    cutter.hide_render = True; cutter.hide_viewport = True
    apply_all(ob)
    for i, m in enumerate(ob.data.materials):
        if m is None: ob.data.materials[i] = DARKC()

# ---------------- 涂鸦位置标记 ----------------
SLOTS = []
def gslot(kind, face, u, z, out, w, h):
    """涂鸦位置：一个空物体，位置 = 贴花中心（已经离开墙面 / 门板），名字 = gslot_<类型>_<宽>x<高>_<序号>（单位：模型 mm）。
    Unity 按楼中心到这个点的水平方向判断朝哪面。"""
    e = bpy.data.objects.new(f'gslot_{kind}_{int(w * 1000)}x{int(h * 1000)}_{len(SLOTS)}', None)
    e.location = face.p(u, z, out); e.empty_display_size = 0.02
    bpy.context.collection.objects.link(e)
    SLOTS.append(e)
    return e

# ---------------- 部件 ----------------
def window(face, name, u, zb, ww, wh, style, lod, rnd, parts, cut, depth=0.028, muntin=True, simple=False):
    """一扇窗：挖窗洞（切刀进 cut）→ 玻璃 → 窗框（四根）→ 十字窗格 → 窗台 → 过梁（砖楼加拱心石）"""
    zc = zb + wh / 2
    cut.append(face.box(name + '_cut', u, zc, 0, ww, depth * 2, wh, None))
    g = face.box(name + '_glass', u, zc, -depth + 0.003, ww, 0.004, wh, WGLASS())
    tag_window(g, rnd); parts.append(g)
    ft = 0.012
    fz = -depth + 0.008
    if simple:      # 背面（玩家基本看不到）：只有玻璃和窗台
        parts.append(face.box(name + '_sill', u, zb - 0.008, 0.012, ww + 0.03, 0.03, 0.016, STONE() if style == 'brick' else TRIM()))
        return
    parts.append(face.box(name + '_fl', u - ww / 2 + ft / 2, zc, fz, ft, 0.01, wh, FRAMEC()))
    parts.append(face.box(name + '_fr', u + ww / 2 - ft / 2, zc, fz, ft, 0.01, wh, FRAMEC()))
    parts.append(face.box(name + '_fb', u, zb + ft / 2, fz, ww - 2 * ft, 0.01, ft, FRAMEC()))
    parts.append(face.box(name + '_ft', u, zb + wh - ft / 2, fz, ww - 2 * ft, 0.01, ft, FRAMEC()))
    if muntin and lod == 0:
        parts.append(face.box(name + '_mv', u, zc, fz, 0.006, 0.008, wh - 2 * ft, FRAMEC()))
        parts.append(face.box(name + '_mh', u, zb + wh * 0.58, fz, ww - 2 * ft, 0.008, 0.006, FRAMEC()))
    # 窗台：挑出墙面
    parts.append(face.box(name + '_sill', u, zb - 0.008, 0.012, ww + 0.03, 0.03, 0.016, STONE() if style == 'brick' else TRIM()))
    # 过梁
    if style == 'brick':
        parts.append(face.box(name + '_lin', u, zb + wh + 0.014, 0.004, ww + 0.026, 0.012, 0.028, STONE()))
        if lod == 0:
            parts.append(face.box(name + '_key', u, zb + wh + 0.016, 0.008, 0.024, 0.016, 0.036, STONE(), taper=(1.3, 1)))
    else:
        parts.append(face.box(name + '_lin', u, zb + wh + 0.01, 0.006, ww + 0.02, 0.014, 0.016, TRIM(), bevel=0.003 if lod == 0 else 0, seg=1))

def ribbed(name, face, u, zb, w, h, out, material, pitch=0.018, amp=0.004):
    """卷帘门门板：一条条横向波纹（真起伏的几何，不是贴图）"""
    bm = bmesh.new()
    n = max(2, int(h / (pitch / 2)))
    rows = []
    for i in range(n + 1):
        z = zb + h * i / n
        o = out + (amp if i % 2 else 0)
        rows.append([bm.verts.new(face.p(u - w / 2, z, o)), bm.verts.new(face.p(u + w / 2, z, o))])
    for i in range(n):
        f = bm.faces.new((rows[i][0], rows[i][1], rows[i + 1][1], rows[i + 1][0]))
        f.normal_update()
        if f.normal.dot(face.n) < 0: f.normal_flip()
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(material)
    return ob

def storefront(face, name, rnd, style, sign, lod, parts, cut, awning_ok=True):
    """一层店面：1–2 个开间；每个开间要么是拉下来的卷帘门（以后喷涂鸦），要么是开着的店（玻璃橱窗 + 门 + 卷起来的卷帘箱），上面一条店招"""
    L = face.L
    nb = 1 if L < 0.62 else 2
    pil = 0.05
    bw = (L - 2 * pil - 0.05 * (nb - 1)) / nb
    oh = 0.215
    kinds = ['shutter', 'shop'] if nb == 2 else [rnd.choice(['shutter', 'shop'])]
    if nb == 2 and rnd.random() < 0.5: kinds.reverse()
    for i in range(nb):
        u = -L / 2 + pil + bw / 2 + i * (bw + 0.05)
        nm = f'{name}_bay{i}'
        cut.append(face.box(nm + '_cut', u, oh / 2, 0, bw, 0.08, oh, None))
        # 导轨 + 卷帘箱（不管开没开，卷帘箱都在门洞上方）
        for s in (-1, 1):
            parts.append(face.box(f'{nm}_rail{s}', u + s * (bw / 2 - 0.006), oh / 2, -0.03, 0.012, 0.018, oh, SHUTTER()))
        parts.append(face.box(nm + '_box', u, oh + 0.024, 0.018, bw + 0.02, 0.04, 0.05, SHUTTER(), bevel=0.012 if lod == 0 else 0, seg=2))
        if kinds[i] == 'shutter':
            parts.append(ribbed(nm + '_shutter', face, u, 0.0, bw - 0.02, oh, -0.032, SHUTTER()))
            if lod == 0: gslot('shutter', face, u, oh * 0.52, -0.0262, bw - 0.03, oh * 0.86)
            parts.append(face.box(nm + '_bar', u, 0.012, -0.024, bw - 0.02, 0.014, 0.022, METAL()))
            if lod == 0:
                parts.append(face.box(nm + '_lock', u, 0.03, -0.015, 0.026, 0.008, 0.014, IRON()))
        else:
            # 店：一扇门（偏一侧）+ 橱窗（下面有踢脚板）
            dw = 0.07; du = u - bw / 2 + 0.012 + dw / 2 if rnd.random() < 0.5 else u + bw / 2 - 0.012 - dw / 2
            g0 = (u - bw / 2 + 0.01, u + bw / 2 - 0.01)
            parts.append(face.box(nm + '_door', du, 0.09, -0.036, dw, 0.012, 0.18, DOORC()))
            dg = face.box(nm + '_doorglass', du, 0.12, -0.03, dw - 0.024, 0.004, 0.09, SHOPGLASS()); tag_window(dg, rnd.random()); parts.append(dg)
            parts.append(face.box(nm + '_handle', du + (dw / 2 - 0.012) * (1 if du < u else -1), 0.09, -0.026, 0.006, 0.01, 0.04, METAL()))
            # 橱窗：门以外的部分
            a, b = (du + dw / 2, g0[1]) if du < u else (g0[0], du - dw / 2)
            if b - a > 0.04:
                cu = (a + b) / 2
                parts.append(face.box(nm + '_kick', cu, 0.025, -0.034, b - a, 0.014, 0.05, TRIM() if style == 'stucco' else STONE()))
                sg = face.box(nm + '_glass', cu, 0.13, -0.036, b - a, 0.004, 0.16, SHOPGLASS()); tag_window(sg, rnd.random()); parts.append(sg)
                for k in range(1, 3 if (b - a) > 0.14 else 2):
                    parts.append(face.box(f'{nm}_mul{k}', a + (b - a) * k / (3 if (b - a) > 0.14 else 2), 0.13, -0.032, 0.008, 0.008, 0.16, IRON()))
                parts.append(face.box(nm + '_trans', cu, 0.052, -0.032, b - a, 0.008, 0.008, IRON()))
            parts.append(face.box(nm + '_doorframe', du, 0.182, -0.033, dw + 0.012, 0.012, 0.01, IRON()))
            if awning_ok and lod == 0 or awning_ok and lod == 1:
                awning(face, nm, u, oh + 0.055, bw + 0.02, parts, lod)
    # 店招：整条横带 + 中间一块彩色招牌
    zs = oh + 0.08
    parts.append(face.box(name + '_fascia', 0, zs, 0.01, L - 0.03, 0.02, 0.05, TRIM() if style == 'brick' else STONE()))
    parts.append(face.box(name + '_sign', 0, zs, 0.026, min(L * 0.55, 0.34), 0.012, 0.038, sign, bevel=0.006 if lod == 0 else 0, seg=2))

def awning(face, nm, u, z, w, parts, lod):
    """条纹雨棚：斜面布 + 前沿垂边 + 两侧三角布 + 支撑铁架"""
    am = MATS.get('Decal_awning') or tex_mat('Decal_awning', os.path.join(LIV, 'awning.png'), rough=0.7)
    proj, drop = 0.075, 0.05
    # 斜面布（一块薄板，从墙面往外往下斜）
    p0 = face.p(u, z, 0.0); p1 = face.p(u, z - drop, proj)
    mid = (p0 + p1) / 2; ln = (p1 - p0).length
    ang = math.atan2(drop, proj)
    rot = (ang if face.n.y < 0 else -ang, 0, 0) if abs(face.n.y) > 0.5 else (0, -ang if face.n.x > 0 else ang, 0)
    parts.append(rbox(nm + '_awn', face.size(w, ln, 0.004), tuple(mid), material=am, rot=rot))
    parts.append(face.box(nm + '_val', u, z - drop - 0.012, proj + 0.001, w, 0.004, 0.024, am))
    if lod == 0:
        for s in (-1, 1):
            parts.append(tube(f'{nm}_arm{s}', [tuple(face.p(u + s * (w / 2 - 0.006), z - 0.05, 0.002)), tuple(face.p(u + s * (w / 2 - 0.006), z - drop + 0.002, proj - 0.004))], 0.0025, IRON(), sides=6))

def ring4(name, face_w, face_d, z, h, out, inner, material, bevel=0.0):
    """沿外墙一圈的线脚（腰线、檐口、压顶）：四根方条，往外挑 out、往墙里压 inner（里面看不到），中间是空的"""
    w, d = face_w, face_d
    t = out + inner
    out_parts = []
    out_parts.append(rbox(name + '_f', (w + 2 * out, t, h), (0, -d / 2 - out + t / 2, z), bevel=bevel, seg=1, material=material))
    out_parts.append(rbox(name + '_b', (w + 2 * out, t, h), (0, d / 2 + out - t / 2, z), bevel=bevel, seg=1, material=material))
    out_parts.append(rbox(name + '_r', (t, d + 2 * out - 2 * t, h), (w / 2 + out - t / 2, 0, z), bevel=bevel, seg=1, material=material))
    out_parts.append(rbox(name + '_l', (t, d + 2 * out - 2 * t, h), (-w / 2 - out + t / 2, 0, z), bevel=bevel, seg=1, material=material))
    return out_parts

def water_tower(name, x, y, z, lod, parts):
    """屋顶水塔：两根垫木 → 4 根钢支腿 + 交叉斜撑 → 平台 → 木桶（桶板缝 + 3 道铁箍）→ 锥形顶 + 顶尖；侧面一架爬梯"""
    R, Ht, legH = 0.085, 0.14, 0.13
    for s in (-1, 1):
        parts.append(rbox(f'{name}_sleeper{s}', (0.24, 0.025, 0.02), (x, y + s * 0.06, z + 0.01), material=WOOD()))
    a = 0.065
    legs = [(x + i * a, y + j * a) for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    for k, (lx, ly) in enumerate(legs):
        parts.append(cyl(f'{name}_leg{k}', 0.0065, legH, (lx, ly, z + 0.02 + legH / 2), material=IRON(), verts=8))
    if lod == 0:
        for k in range(4):
            (ax, ay), (bx, by) = legs[k], legs[(k + 1) % 4]
            for (z0, z1) in ((0.03, legH), (legH, 0.03)):
                parts.append(tube(f'{name}_br{k}{int(z0 * 100)}', [(ax, ay, z + z0), (bx, by, z + z1)], 0.0025, IRON(), sides=5))
    zp = z + 0.02 + legH
    parts.append(rbox(f'{name}_plat', (2 * a + 0.04, 2 * a + 0.04, 0.012), (x, y, zp + 0.006), material=WOOD()))
    zt = zp + 0.012
    seg = 22 if lod == 0 else 12
    parts.append(cyl(f'{name}_tank', R, Ht, (x, y, zt + Ht / 2), material=WOOD(), verts=seg))
    if lod == 0:
        for k in range(16):           # 桶板缝
            ang = 2 * math.pi * k / 16
            parts.append(rbox(f'{name}_stave{k}', (0.003, 0.004, Ht - 0.006), (x + math.cos(ang) * (R + 0.0005), y + math.sin(ang) * (R + 0.0005), zt + Ht / 2), material=mat('C_WoodDark', hexc('#6e4226'), rough=0.85), rot=(0, 0, ang)))
    for k, hz in enumerate((0.02, Ht * 0.5, Ht - 0.02)):
        parts.append(torus(f'{name}_hoop{k}', R + 0.002, 0.0035, (x, y, zt + hz), material=IRON(), seg=seg, sides=4))
    parts.append(cone(f'{name}_roof', R + 0.012, 0.075, (x, y, zt + Ht + 0.0375), material=mat('C_TowerRoof', hexc('#5d4a6e'), rough=0.6), verts=seg))
    parts.append(sphere(f'{name}_finial', 0.01, (x, y, zt + Ht + 0.078), material=IRON(), seg=10, rings=6))
    if lod == 0:
        lx = x + R + 0.012
        for s in (-1, 1):
            parts.append(rbox(f'{name}_lad{s}', (0.004, 0.004, Ht + 0.03), (lx, y + s * 0.016, zt + Ht / 2 + 0.005), material=IRON()))
        for k in range(6):
            parts.append(rbox(f'{name}_rung{k}', (0.003, 0.032, 0.003), (lx, y, zt + 0.015 + k * 0.025), material=IRON()))

def ac_unit(name, x, y, z, lod, parts, rot90=False):
    """空调外机：机壳 + 顶面风扇（深色扇叶 + 镀铬护圈 + 格栅）+ 侧面百叶"""
    sx, sy = (0.11, 0.085) if not rot90 else (0.085, 0.11)
    parts.append(rbox(name, (sx, sy, 0.06), (x, y, z + 0.03), bevel=0.008 if lod == 0 else 0, seg=2, material=mat('C_ACUnit', hexc('#dcdcd6'), rough=0.5)))
    parts.append(cyl(name + '_fan', 0.03, 0.004, (x, y, z + 0.061), material=DARKC(), verts=16 if lod == 0 else 10))
    parts.append(torus(name + '_ring', 0.031, 0.003, (x, y, z + 0.062), material=METAL(), seg=16 if lod == 0 else 10, sides=4))
    if lod == 0:
        for k in (-1, 0, 1):
            parts.append(rbox(f'{name}_gr{k + 1}', (0.06, 0.003, 0.003), (x, y + k * 0.015, z + 0.064), material=METAL()))
        for k in range(3):
            parts.append(rbox(f'{name}_lv{k}', (sx * 0.7, 0.003, 0.004) if not rot90 else (0.003, sy * 0.7, 0.004), (x, y - sy / 2 - 0.001, z + 0.016 + k * 0.012) if not rot90 else (x - sx / 2 - 0.001, y, z + 0.016 + k * 0.012), material=DARKC()))

def fire_escape(face, name, floors, lod, parts):
    """纽约式消防梯（装在侧面）：每层一个平台（格栅 + 边框）→ 外沿栏杆 + 立杆 → 平台下三角撑 → 平台之间的斜梯（两根梯梁 + 踏步）→ 最下面一架吊梯"""
    L = face.L
    pw = min(0.34, L * 0.62); pd = 0.075
    uc = 0.0
    for f in range(2, floors + 1):
        z = G + (f - 2) * F
        nm = f'{name}_p{f}'
        parts.append(face.box(nm, uc, z + 0.004, pd / 2, pw, pd, 0.008, IRON()))
        if lod == 0:
            for k in range(1, 6):     # 格栅
                parts.append(face.box(f'{nm}_g{k}', uc - pw / 2 + pw * k / 6, z + 0.009, pd / 2, 0.004, pd - 0.01, 0.002, IRON()))
        # 栏杆：外沿 + 两端
        rz = z + 0.075
        corners = [face.p(uc - pw / 2, rz, 0.004), face.p(uc - pw / 2, rz, pd), face.p(uc + pw / 2, rz, pd), face.p(uc + pw / 2, rz, 0.004)]
        parts.append(tube(f'{nm}_rail', [tuple(c) for c in corners], 0.0028, IRON(), sides=5))
        if lod == 0:
            mid = [face.p(uc - pw / 2, z + 0.04, 0.004), face.p(uc - pw / 2, z + 0.04, pd), face.p(uc + pw / 2, z + 0.04, pd), face.p(uc + pw / 2, z + 0.04, 0.004)]
            parts.append(tube(f'{nm}_rail2', [tuple(c) for c in mid], 0.002, IRON(), sides=4))
            for k in range(7):
                uu = uc - pw / 2 + pw * k / 6
                parts.append(face.box(f'{nm}_post{k}', uu, z + 0.042, pd - 0.002, 0.004, 0.004, 0.068, IRON()))
            for s in (-1, 1):   # 三角撑
                parts.append(tube(f'{nm}_brk{s}', [tuple(face.p(uc + s * pw * 0.4, z - 0.07, 0.0)), tuple(face.p(uc + s * pw * 0.4, z - 0.002, pd - 0.006))], 0.0025, IRON(), sides=4))
        # 斜梯：从本层平台的一头爬到上一层平台的另一头
        if f < floors:
            z1 = z + F
            sgn = 1 if f % 2 else -1
            ua, ub = uc - sgn * pw * 0.42, uc + sgn * pw * 0.12
            for k, oo in enumerate((0.012, pd - 0.012)):
                parts.append(tube(f'{nm}_str{k}', [tuple(face.p(ua, z + 0.008, oo)), tuple(face.p(ub, z1 + 0.008, oo))], 0.003, IRON(), sides=4))
            if lod == 0:
                for k in range(1, 8):
                    t = k / 8
                    parts.append(face.box(f'{nm}_step{k}', ua + (ub - ua) * t, z + 0.008 + (z1 - z) * t, pd / 2, 0.016, pd - 0.026, 0.003, IRON()))
    # 吊梯（最下面一层平台下面，收起状态）
    z = G
    if lod == 0:
        for s in (-1, 1):
            parts.append(face.box(f'{name}_dl{s}', uc + pw * 0.3 + s * 0.016, z - 0.07, pd - 0.008, 0.004, 0.004, 0.14, IRON()))
        for k in range(5):
            parts.append(face.box(f'{name}_dlr{k}', uc + pw * 0.3, z - 0.13 + k * 0.028, pd - 0.008, 0.032, 0.003, 0.003, IRON()))

def drainpipe(name, x, y, H, lod, parts):
    parts.append(rbox(name + '_head', (0.03, 0.03, 0.03), (x, y, H - 0.09), material=METAL()))
    parts.append(tube(name, [(x, y, H - 0.1), (x, y, 0.03), (x + (0.012 if x > 0 else -0.012), y, 0.008)], 0.009, METAL(), sides=8))
    if lod == 0:
        for k in range(1, int(H / 0.3) + 1):
            parts.append(rbox(f'{name}_strap{k}', (0.026, 0.026, 0.006), (x, y, k * 0.3 - 0.05), material=IRON()))

# ---------------- 整栋楼 ----------------
def building(code, lod):
    lot, floors = code[1:3], int(code[3])
    W, D = LOTS[lot]
    w, d = W - 0.04, D - 0.04
    seed = sum(ord(c) * (i + 1) for i, c in enumerate(code))
    rnd = random.Random(seed)
    style = 'brick' if (floors >= 3 and seed % 3 != 0) or (floors < 3 and seed % 2) else 'stucco'
    sign = SIGNS[seed % len(SIGNS)]()
    H = G + (floors - 1) * F
    Ht = H + PAR
    wall = WALL_BRICK() if style == 'brick' else WALL_STUCCO()
    parts, cut = [], []
    body = rbox(f'{code}_body', (w, d, Ht), (0, 0, Ht / 2), bevel=0.01 if lod == 0 else 0, seg=2, material=wall)
    faces = {k: Face(k, w, d) for k in 'FBRL'}
    # 一层：正面店面；侧面高窗；背面一扇后门
    storefront(faces['F'], f'{code}_sf', rnd, style, sign, lod, parts, cut, awning_ok=floors <= 3 or rnd.random() < 0.5)
    # 两侧都是整面空墙（纽约街头画大壁画的防火墙）：Unity 里朝玩家那一侧画大壁画（11-24 用户：涂鸦要在玩家看得到的面上）
    # 正面留空墙画大幅涂鸦（11-25 用户：涂鸦要在楼的墙面上，不要都往屋顶喷）：
    #   宽楼（3 列窗以上）大多在一侧连着两列整层不开窗 → 一整块壁画墙（二楼到檐口）；
    #   两列窗的楼留一列 → 竖条；其余照常开窗。窗间横带只铺在还有窗的那一段。
    front_bays = bays(faces['F'].L, 0.1)
    nb = len(front_bays)
    blank = []
    if floors >= 2:
        if nb >= 3 and rnd.random() < 0.85:
            blank = [0, 1] if rnd.random() < 0.5 else [nb - 2, nb - 1]
        elif nb == 2 and rnd.random() < 0.65:
            blank = [0, 1]                           # 窄楼：整面正面（一楼店面以上）不开窗 → 一整幅壁画（单留一格竖条太窄，只能堆小块，像贴纸）
        elif nb >= 2:
            blank = [0 if rnd.random() < 0.5 else nb - 1]
    blank_bay = blank[0] if len(blank) == 1 else None
    parts.append(faces['B'].box(f'{code}_backdoor', 0.0, 0.1, 0.002, 0.08, 0.008, 0.2, DOORC()))
    # 上层窗
    for f in range(2, floors + 1):
        zb = G + (f - 2) * F + 0.07
        for k, fc in faces.items():
            ww = 0.1 if k in 'FB' else 0.09
            if k == 'R' and style == 'brick' and floors >= 3:
                window(fc, f'{code}_w{f}R', 0.0, zb, 0.09, 0.15, style, lod, rnd.random(), parts, cut)      # 消防梯后面那扇窗（消防梯要连着窗）
                continue
            if k in 'LR': continue
            for i, u in enumerate(bays(fc.L, ww)):
                if k == 'F' and i in blank: continue
                window(fc, f'{code}_w{f}{k}{i}', u, zb, ww, 0.15, style, lod, rnd.random(), parts, cut, simple=(k == 'B'))
    # 勒脚、腰线、檐口、压顶、转角壁柱
    parts += ring4(f'{code}_plinth', w, d, 0.0125, 0.025, 0.008, 0.01, PLINTH())
    if floors >= 2:
        parts += ring4(f'{code}_belt', w, d, G - 0.006, 0.026, 0.014, 0.01, STONE() if style == 'brick' else TRIM())
    parts += ring4(f'{code}_cornice', w, d, H + 0.012, 0.03, 0.024, 0.01, STONE() if style == 'brick' else TRIM(), bevel=0.004 if lod == 0 else 0)
    parts += ring4(f'{code}_coping', w, d, Ht + 0.006, 0.012, 0.01, 0.034, STONE() if style == 'brick' else TRIM())
    if lod == 0 and style == 'brick' and floors >= 2:
        for i in range(int(w / 0.04)):       # 檐口下的齿饰（正面）
            u = -w / 2 + 0.02 + i * 0.04
            parts.append(faces['F'].box(f'{code}_dent{i}', u, H - 0.012, 0.008, 0.016, 0.016, 0.016, STONE()))
    for sx in (-1, 1):
        for sy in (-1, 1):
            parts.append(rbox(f'{code}_pil{sx}{sy}', (0.04, 0.04, H - 0.03), (sx * (w / 2 - 0.016), sy * (d / 2 - 0.016), (H - 0.03) / 2 + 0.025),
                              material=STONE() if style == 'brick' else TRIM(), bevel=0.004 if lod == 0 else 0, seg=1))
    # 屋顶：挖出女儿墙内侧，底面是油毡
    cut_roof = rbox(f'{code}_roofcut', (w - 0.06, d - 0.06, PAR + 0.02), (0, 0, H + (PAR + 0.02) / 2), material=ROOF())
    allcut = merged_cutter(f'{code}_cuts', cut) if cut else None
    if allcut: boolean(body, allcut)
    boolean(body, cut_roof, transfer=True)
    uv_box(body, 0.48)
    fix_shading(body, angle=30)      # 布尔挖洞后大平面上有长条三角面：按角度标硬边 + 加权法线，平墙才是平的
    parts.insert(0, body)
    # 屋顶设施
    zr = H
    if floors >= 2:
        bx, by = -w / 2 + 0.03 + 0.09 + 0.02, d / 2 - 0.03 - 0.07 - 0.02
        parts.append(rbox(f'{code}_bulk', (0.18, 0.14, 0.15), (bx, by, zr + 0.075), material=wall, bevel=0.006 if lod == 0 else 0, seg=1))
        parts.append(rbox(f'{code}_bulkcap', (0.2, 0.16, 0.016), (bx, by, zr + 0.158), material=STONE() if style == 'brick' else TRIM()))
        parts.append(rbox(f'{code}_bulkdoor', (0.06, 0.006, 0.11), (bx + 0.03, by - 0.07 - 0.002, zr + 0.055), material=DOORC()))
    if floors >= 3 and w >= 0.55:        # 6 cm 宽的楼 w = 0.56（浮点误差，用 0.55）
        water_tower(f'{code}_wt', w / 2 - 0.03 - 0.12, -d / 2 + 0.03 + 0.12 if d > 0.6 else 0.02, zr, lod, parts)
    # 设备都靠后排（楼梯间在左后、空调在右后），屋顶前半块留给天台涂鸦（玩家从前上方看，屋顶是最大的一块面）
    n_ac = 1 if w < 0.6 else 2
    for i in range(n_ac):
        ac_unit(f'{code}_ac{i}', w / 2 - 0.1 - i * 0.14, d / 2 - 0.09, zr, lod, parts)
    if lod == 0:
        for i in range(2):
            px, py = (-w / 2 + 0.06, -0.02 + i * 0.05) if floors < 2 else (-w / 2 + 0.06, d / 2 - 0.2 - i * 0.05)
            parts.append(cyl(f'{code}_vent{i}', 0.008, 0.06, (px, py, zr + 0.03), material=METAL(), verts=8))
            parts.append(cyl(f'{code}_ventcap{i}', 0.012, 0.006, (px, py, zr + 0.063), material=METAL(), verts=8))
        x0r, x1r = -w / 2 + 0.1, (w / 2 - 0.28 if (floors >= 3 and w >= 0.55) else w / 2 - 0.05)
        y0r, y1r = -d / 2 + 0.05, d / 2 - 0.17
        if floors >= 3 and w >= 0.55: y0r = max(y0r, -d / 2 + 0.05)
        e = bpy.data.objects.new(f'gslot_rooftop_{int((x1r - x0r) * 1000)}x{int((y1r - y0r) * 1000)}_{len(SLOTS)}', None)
        e.location = ((x0r + x1r) / 2, (y0r + y1r) / 2, zr + 0.004); bpy.context.collection.objects.link(e); SLOTS.append(e)
    # 消防梯（砖楼 3 层以上，装在右侧）
    if style == 'brick' and floors >= 3:
        fire_escape(faces['R'], f'{code}_fe', floors, lod, parts)
    drainpipe(f'{code}_dp', w / 2 + 0.012, d / 2 - 0.05, Ht, lod, parts)        # 落水管在右后角（左侧整面墙留给壁画）
    if lod == 0:
        # 涂鸦位置离墙 0.4 mm（游戏尺寸），叠在一起的几块再各自分层；太贴墙在头显里会抢深度闪烁
        GO = 0.004
        for k in ('L', 'R'):
            # 侧墙壁画：避开消防梯（右侧 3 层以上的砖楼）
            if k == 'R' and style == 'brick' and floors >= 3:
                gslot('tag', faces[k], 0.0, 0.065, GO, faces[k].L - 0.1, 0.07)
            else:
                gslot('mural', faces[k], 0.0, 0.03 + (H - 0.06) / 2, GO, faces[k].L - 0.085, H - 0.06)
        for k in ('F', 'R', 'L'):                    # 天台签名：女儿墙外侧（檐口和压顶之间）
            gslot('roof', faces[k], 0.0, H + 0.027 + (PAR - 0.03) / 2, GO, faces[k].L - 0.1, PAR - 0.032)
        open_bays = [u for i, u in enumerate(front_bays) if i not in blank]
        if open_bays:
            bu0, bu1 = min(open_bays) - 0.07, max(open_bays) + 0.07
            for f in range(3, floors + 1):           # 正面窗间墙：上下两层窗户之间的横带（只在有窗的那一段）
                lo = G + (f - 3) * F + 0.255; hi = G + (f - 2) * F + 0.055
                gslot('band', faces['F'], (bu0 + bu1) / 2, (lo + hi) / 2, GO, bu1 - bu0, hi - lo)
        if len(blank) == 2:                          # 正面两列空墙：一整块壁画（整面都空时铺满整个宽度，留出转角壁柱）
            u0, u1 = front_bays[blank[0]], front_bays[blank[1]]
            mw = faces['F'].L - 0.085 if len(blank) == nb else abs(u1 - u0) + 0.1 + 0.05
            mh = H - G - 0.045
            gslot('mural', faces['F'], (u0 + u1) / 2, G + 0.012 + mh / 2, GO, mw, mh)
        if blank_bay is not None:                    # 正面留空的那一列：竖条
            u = front_bays[blank_bay]
            gslot('column', faces['F'], u, G + 0.01 + (H - G - 0.04) / 2, GO, 0.15, H - G - 0.04)
    return parts, dict(style=style, floors=floors, w=w, d=d, H=Ht)

def tri_count(ob): return sum(len(p.vertices) - 2 for p in ob.data.polygons)

CODES = [f'b{l}{f}' for l in LOTS for f in range(1, 6)]
results = {}
for code in CODES:
    if WANT != ['all'] and code not in WANT: continue
    objs = []
    for lod in (0, 1):
        SLOTS.clear()
        parts, info = building(code, lod)
        ob = join(parts, f'{code}_LOD{lod}')
        # 原点归到占地中心的地面上（合并后原点在楼体中心，Unity 里摆楼要以地面为基准）
        for o_ in bpy.context.selected_objects: o_.select_set(False)
        ob.select_set(True); bpy.context.view_layer.objects.active = ob
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        cleanup_cutters()
        bake_vertex_detail(ob, dist=0.06, rays=24)
        objs.append(ob)
        if lod == 0:
            slots_lod0 = list(SLOTS)
    print(f'[tris] {code} {info["style"]}: LOD0 {tri_count(objs[0])}  LOD1 {tri_count(objs[1])}', flush=True)
    export_fbx(objs + slots_lod0, os.path.join(OUT, f'bld_{code}.fbx'))     # 涂鸦标记作为独立空物体一起导出
    results[code] = (objs, info)

if WANT == ['all']: write_materials_json(os.path.join(OUT, 'materials.json'))

if PREVIEW and results:
    preview_setup(res=(1800, 1100)); preview_env()
    for m in bpy.data.materials:
        n = m.name
        if n.startswith('C_') and n not in ('C_WinGlass', 'C_ShopGlass'):
            detail_material(m, 'metal' if n in ('C_Metal', 'C_Shutter') else 'plain')
    names = list(results.keys())
    for k in names: results[k][0][1].hide_render = True
    x = 0
    for k in names:
        ob = results[k][0][0]; w = results[k][1]['w']
        ob.location = (x + w / 2, 0, 0); x += w + 0.15
    preview_camera((x / 2, 0, 0.4), x * 0.95 + 1.0, elev=24, azim=-60, lens=50)
    render(os.path.join(OUT, 'preview.png'))
    # 逐栋：斜前方（玩家视角）+ 正面
    for k in names:
        for kk in names: results[kk][0][0].hide_render = kk != k
        ob = results[k][0][0]; info = results[k][1]
        c = (ob.location.x, 0, info['H'] * 0.45)
        sz = max(info['w'], info['H']) * 2.6 + 0.4
        preview_camera(c, sz, elev=28, azim=-125, lens=50); render(os.path.join(OUT, f'{k}_q.png'))
        preview_camera(c, sz, elev=6, azim=-90, lens=50); render(os.path.join(OUT, f'{k}_f.png'))
