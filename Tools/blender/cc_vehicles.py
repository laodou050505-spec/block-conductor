# 真实结构版玩具车（第二版）：细分车壳放样 + 真实零件 + 车身涂装贴花 + 结构自检 + 两级精细度。
# 用法：Blender -b -P cc_vehicles.py -- <输出目录> <车型,车型|all> [preview]
import bpy, bmesh, sys, math, os
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0, os.path.dirname(__file__))
from cc_lib import *

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else '/tmp/cc_veh'
WANT = (args[1] if len(args) > 1 else 'all').split(',')
PREVIEW = 'preview' in args
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
LIV = os.path.join(ROOT, 'ArtSource', 'Livery')
os.makedirs(OUT, exist_ok=True)
reset()

RUBBER = lambda: mat('Rubber', hexc('#2b2733'), rough=0.9)
CHROME = lambda: mat('Chrome', hexc('#d9dde4'), rough=0.26, metal=1.0)
TRIM = lambda: mat('Trim', hexc('#34303d'), rough=0.6)
DARK = lambda: mat('Liner', hexc('#1c1a22'), rough=0.9)
GLASS = lambda: mat('Glass', hexc('#1f2c44'), rough=0.1, coat=0.6)
HEAD = lambda: mat('LightFront', hexc('#fff6d8'), rough=0.1, emit=hexc('#fff0b0'), emit_strength=0.8)
TAIL = lambda: mat('LightRear', hexc('#e8213f'), rough=0.15, emit=hexc('#ff3b5c'), emit_strength=0.5)
AMBER = lambda: mat('LightAmber', hexc('#ffb02e'), rough=0.15, emit=hexc('#ffb02e'), emit_strength=0.3)
PLATE = lambda: mat('Plate', hexc('#f4f0e2'), rough=0.5)
DISC = lambda: mat('Disc', hexc('#8a8f99'), rough=0.35, metal=0.8)
CALIPER = lambda: mat('Caliper', hexc('#ff3b5c'), rough=0.4)
def paint(kind, hx): return mat(f'Paint_{kind}', hexc(hx), rough=0.42, coat=0.35)

def decal_mat(name, path):
    key = f'Decal_{name}'
    if key in MATS: return MATS[key]
    m = bpy.data.materials.new(key); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes['Principled BSDF']
    tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = bpy.data.images.load(path)
    tx.extension = 'CLIP'      # 贴花网格比图大一圈：超出 0~1 的 UV 不能重复采样（Unity 里同样设 Clamp）
    nt.links.new(tx.outputs['Color'], b.inputs['Base Color']); nt.links.new(tx.outputs['Alpha'], b.inputs['Alpha'])
    b.inputs['Roughness'].default_value = 0.3
    m.blend_method = 'HASHED' if hasattr(m, 'blend_method') else None
    MATS[key] = m
    return m

# ---------------- 精细度 ----------------
class Q:
    def __init__(self, lod):
        self.lod = lod
        self.sub = 1 if lod == 0 else 0           # 车壳细分级数：近看版 1 级（规整四边形），光滑法线从 2 级副本传过来
        self.shell_tris = 3800
        self.tire_seg = 24 if lod == 0 else 14
        self.small = lod == 0                       # 门把手、雨刮、天线、刹车盘、卡钳、轮毂螺母
        self.bev = 1.0 if lod == 0 else 0.0         # 小零件倒角

# ---------------- 车壳 ----------------
def ring(x, zt, wr, wbelt, wt, zbelt, cabin=False, zb=0.047, zr=0.062, crown=0.005, wb=None):
    wb = wb if wb is not None else wr * 0.86
    if cabin:
        g1, g2 = (wbelt - 0.008, zbelt + 0.012), (wt, zt - 0.011)
    else:
        g1, g2 = (wbelt * 0.95, zbelt + (zt - zbelt) * 0.55), (wt, zt)
    half = [(0, zb), (wb * 0.7, zb), (wb, zb + 0.008), (wr, zr), (wbelt, zbelt), g1, g2, (wt * 0.5, zt + crown * 0.7), (0, zt + crown)]
    return [(x, y, z) for y, z in half] + [(x, -y, z) for y, z in reversed(half[1:-1])]

J_SIDE_R, J_SIDE_L = 5, 10
TOP_J = (6, 7, 8, 9)

def shell(kind, P, q, stations, side_glass=(), wind=(), rear=(), right_only=(), sunroof=()):
    rings = [ring(**s) for s in stations]
    def fm(i, j):
        if i in side_glass and j in (J_SIDE_R, J_SIDE_L): return 1
        if i in right_only and j == J_SIDE_R: return 1
        if (i in wind or i in rear) and j in TOP_J: return 1
        if i in sunroof and j in (7, 8): return 1
        return 0
    ob = loft_shell(f'{kind}_shell', rings, [P, GLASS()], fm, subsurf=q.sub)
    apply_all(ob)
    inset_material(ob, 1, thickness=0.0035, depth=-0.0025)
    return ob

def body_shell(kind, P, q, st, glass, cutters):
    """车壳：1 级细分的规整网格 → 挖洞 → 标硬边；近看版的光滑法线从 3 级细分的高精度副本传过来。
    高精度副本不挖轮拱（轮拱内侧有内衬挡着），所以轮拱附近的反光和没挖过一样顺；
    售卖窗、引擎盖开口这种真正的开口在副本上同样挖掉，开口内壁才不会被当成外表面打光。
    不自动减面（会留下细长三角面，顶点色 AO 沿着它们拖成条纹），也不用按面积加权法线（光滑曲面上会被大面拽偏）。"""
    body = shell(kind, P, q, st, **glass)
    cut(body, cutters)
    fix_shading(body, weighted=False)
    if q.lod == 0:
        hq = Q(0); hq.sub = 3
        hi = shell(kind + '_hi', P, hq, st, **glass)
        holes = [c for c in cutters if '_arch' not in c.name]
        if holes: cut(hi, holes)
        fix_shading(hi, weighted=False)
        dt = body.modifiers.new('nt', 'DATA_TRANSFER'); dt.object = hi
        dt.use_loop_data = True; dt.data_types_loops = {'CUSTOM_NORMAL'}; dt.loop_mapping = 'POLYINTERP_NEAREST'
        apply_all(body)
        bpy.data.objects.remove(hi, do_unlink=True)
    return body

def cut(ob, cutters):
    for c in cutters:
        md = ob.modifiers.new('cut', 'BOOLEAN'); md.operation = 'DIFFERENCE'; md.object = c; md.solver = 'EXACT'
        md.material_mode = 'TRANSFER'     # 切出来的面用切刀自己的材质（默认按序号映射，会落到车漆上）
        c.hide_render = True; c.hide_viewport = True
    apply_all(ob)
    # 布尔会把切刀（没有材质）的空槽带进来，切出来的内壁（轮拱隧道）用深色内衬材质
    for i, m in enumerate(ob.data.materials):
        if m is None: ob.data.materials[i] = DARK()

def bvh(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    return BVHTree.FromObject(ob, dg)

def surface_y(tree, x, z, side):
    """从车外沿 -y（或 +y）方向打一条射线，返回车身表面的 y"""
    hit = tree.ray_cast(Vector((x, side * 0.6, z)), Vector((0, -side, 0)))
    return None if hit[0] is None else hit[0].y

def hit(tree, origin, direction):
    h = tree.ray_cast(Vector(origin), Vector(direction).normalized())
    return h[0]

def front_x(tree, y, z, front=True):
    """车头（或车尾）表面在 (y, z) 处的 x"""
    h = hit(tree, (0.8 if front else -0.8, y, z), (-1 if front else 1, 0, 0))
    return None if h is None else h.x

def under_z(tree, x, y=0.0):
    h = hit(tree, (x, y, -0.2), (0, 0, 1))
    return None if h is None else h.z

def liner(name, x, r, W, z, segs, zmin=0.064, ys=None):
    """轮拱内衬：只有内壁、法线朝里的一段圆弧，只保留车身底边（zmin）以上，不会从车底垂出来"""
    lim = math.asin(max(-1, min(1, (zmin - z) / r)))
    a0, a1 = lim, math.pi - lim
    bm = bmesh.new()
    rows = []
    for i in range(segs + 1):
        a = a0 + (a1 - a0) * i / segs
        rows.append([bm.verts.new((x + math.cos(a) * r, yy, z + math.sin(a) * r)) for yy in (ys or (-W * 0.44, W * 0.44))])
    for i in range(segs):
        f = bm.faces.new((rows[i][0], rows[i][1], rows[i + 1][1], rows[i + 1][0]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        c = f.calc_center_median()
        if (c - Vector((x, c.y, z))).dot(f.normal) > 0: f.normal_flip()   # 朝向圆心
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(DARK())
    return ob

def arch_lip(name, tree, x, R, zc, side, P, segs=16):
    """轮拱卷边：沿切口外沿一圈，逐点射线贴到车身表面，再扫一根圆管"""
    pts = []
    for i in range(segs + 1):
        a = math.radians(-8 + 196 * i / segs)
        px, pz = x + math.cos(a) * (R + 0.003), zc + math.sin(a) * (R + 0.003)
        if pz < 0.045: continue
        y = surface_y(tree, px, pz, side)
        if y is not None: pts.append((px, y + side * 0.0012, pz))
    if len(pts) < 4: return None
    return tube(name, pts, 0.0034, P, sides=6)

def flatten_seams(grid, axis, miss):
    """贴花网格里打进门缝 / 刻线的点（比同一行的中位深度深 1.5 mm 以上），拉回到中位深度"""
    for j, row in enumerate(grid):
        ds = sorted(abs(t[0].co[axis]) for i, t in enumerate(row) if (i, j) not in miss)
        if not ds: continue
        med = ds[len(ds) // 2]
        for i, t in enumerate(row):
            if (i, j) in miss: continue
            c = t[0].co
            if abs(c[axis]) < med - 0.0015:
                c[axis] = med if c[axis] > 0 else -med

def surface_line(name, tree, pts, direction, width=0.0026, material=None):
    """沿车身表面画一条细缝线：pts 是车外的起点序列，沿 direction 打到车身上，连成贴着表面的细带（不切车壳）"""
    d = Vector(direction).normalized()
    runs, cur_run = [], []
    for p in pts:
        h = tree.ray_cast(Vector(p), d)
        ok = h[0] is not None and (not cur_run or (h[0] - cur_run[-1][0]).length < 0.06)
        if ok: cur_run.append((h[0] + h[1] * 0.0009, h[1]))
        else:
            if len(cur_run) >= 2: runs.append(cur_run)
            cur_run = [(h[0] + h[1] * 0.0009, h[1])] if h[0] is not None else []
    if len(cur_run) >= 2: runs.append(cur_run)
    if not runs: return None
    bm = bmesh.new()
    for hits in runs:                       # 每一段单独连，遇到轮拱的洞就断开
      prev = []; prev_side = None
      for i, (p, n) in enumerate(hits):
        t = (hits[min(i + 1, len(hits) - 1)][0] - hits[max(i - 1, 0)][0]).normalized()
        side = n.cross(t).normalized() * width / 2
        if prev_side is not None and side.dot(prev_side) < 0: side = -side     # 过棱时法线翻转，侧向量跟着反了会拧成蝴蝶结
        prev_side = side
        cur = [bm.verts.new(p - side), bm.verts.new(p + side)]
        if prev:
            f = bm.faces.new((prev[0], prev[1], cur[1], cur[0]))
            f.normal_update()        # 新建的面法线是零向量，不更新的话下面的“朝外”判断永远不生效
            if f.normal.dot(n) < 0: f.normal_flip()
        prev = cur
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(material or mat('Seam', hexc('#2b2140'), rough=0.7))
    return ob

def seam_side(name, tree, x, z0, z1, side, n=10):
    return surface_line(name, tree, [(x, side * 0.6, z0 + (z1 - z0) * k / n) for k in range(n + 1)], (0, -side, 0))

def seam_top(name, tree, pts2d, n=12):
    """车顶 / 引擎盖上的缝：pts2d 是 (x, y) 折线，从上往下投"""
    path = []
    for (a, b) in zip(pts2d[:-1], pts2d[1:]):
        for k in range(n):
            t = k / n; path.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, 1.0))
    path.append((pts2d[-1][0], pts2d[-1][1], 1.0))
    return surface_line(name, tree, path, (0, 0, -1))

def img_aspect(path):
    im = bpy.data.images.load(path, check_existing=True)
    return im.size[0] / im.size[1]

def decal_proj(name, tree, axis, sign, ca, cb, width, path, nu=24, nv=8):
    """不拉伸的贴花：
    axis='y' 贴在侧面（sign=+1 右侧 / -1 左侧），axis='x' 贴在车头（+1）/ 车尾（-1）；(ca, cb) = 贴花中心（侧面是 x,z；车头尾是 y,z）。
    宽度 width 是沿车身表面量的真实宽度，高度 = width / 贴图宽高比。
    做法：平面网格逐点射线投到车身 → 门缝处深度拉平 → 按“沿表面的真实距离”重算 UV（弯的地方不会被压扁）。"""
    aspect = img_aspect(path); height = width / aspect
    # 观看者“向右”的方向（在投影平面内）
    if axis == 'y':
        right = Vector((-sign, 0, 0)); dirv = Vector((0, -sign, 0))
        base = lambda h, v: Vector((ca + right.x * h, sign * 0.8, cb + v))
    elif axis == 'z':        # 从上往下：u 朝车头（+x），v 朝车的左侧（+y）
        dirv = Vector((0, 0, -1))
        base = lambda h, v: Vector((ca + h, cb + v, 0.8))
    else:
        right = Vector((0, sign, 0)); dirv = Vector((-sign, 0, 0))
        base = lambda h, v: Vector((sign * 0.8, ca + right.y * h, cb + v))
    hw, hh = width / 2 * 1.2, height / 2 * 1.2           # 曲面会让投影变短：网格铺大一点
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    grid, miss = [], set()
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            h = -hw + 2 * hw * i / nu; v = hh - 2 * hh * j / nv
            o = base(h, v)
            hit = tree.ray_cast(o, dirv)
            ax = {'y': 1, 'x': 0, 'z': 2}[axis]
            if hit[0] is None or abs(hit[1][ax]) < 0.25:
                p = o.copy(); p[ax] = 0; miss.add((i, j))
            else:
                p = hit[0] + hit[1] * 0.0011
            row.append([bm.verts.new(p), 0.0, 0.0])
        grid.append(row)
    flatten_seams(grid, {'y': 1, 'x': 0, 'z': 2}[axis], miss)
    # 沿表面的真实距离 → UV
    ic, jc = nu // 2, nv // 2
    du, dv = 2 * hw / nu, 2 * hh / nv           # 网格本身的间距：跨过没打中车身的点时用它
    def seg(a, b, ia, ib, plain):
        if ia in miss or ib in miss: return plain
        return (grid[a[0]][a[1]][0].co - grid[b[0]][b[1]][0].co).length
    for j in range(nv + 1):
        acc = {ic: 0.0}
        for i in range(ic + 1, nu + 1): acc[i] = acc[i - 1] + seg((j, i), (j, i - 1), (i, j), (i - 1, j), du)
        for i in range(ic - 1, -1, -1): acc[i] = acc[i + 1] - seg((j, i), (j, i + 1), (i, j), (i + 1, j), du)
        for i in range(nu + 1): grid[j][i][1] = 0.5 + acc[i] / width
    for i in range(nu + 1):
        acc = {jc: 0.0}
        for j in range(jc - 1, -1, -1): acc[j] = acc[j + 1] + seg((j, i), (j + 1, i), (i, j), (i, j + 1), dv)
        for j in range(jc + 1, nv + 1): acc[j] = acc[j - 1] - seg((j, i), (j - 1, i), (i, j), (i, j - 1), dv)
        for j in range(nv + 1): grid[j][i][2] = 0.5 + acc[j] / height
    for j in range(nv):
        for i in range(nu):
            if {(i, j), (i + 1, j), (i, j + 1), (i + 1, j + 1)} & miss: continue
            vs = [grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]]
            us = [t[1] for t in vs]; ws = [t[2] for t in vs]
            if max(us) < 0 or min(us) > 1 or max(ws) < 0 or min(ws) > 1: continue   # 整个面都在图外
            f = bm.faces.new([t[0] for t in vs])
            f.normal_update()        # 新建的面法线是零向量，不更新的话下面的“朝外”判断永远不生效
            if f.normal.dot(-dirv) < 0: f.normal_flip()                          # 朝外
            for loop in f.loops:
                t = next(t for t in vs if t[0] is loop.vert); loop[uvl].uv = (t[1], t[2])
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(decal_mat(os.path.splitext(os.path.basename(path))[0], path))
    ob['aspect'] = aspect; ob['width'] = width
    for p in ob.data.polygons: p.use_smooth = True
    return ob

def quad_decal(name, corners, path, out, nu=8, nv=4):
    """平面四边形贴花（灯牌、招牌、厢板这类平面）：corners = 观看者看到的 左上、右上、右下、左下；out = 朝外法线。
    做成 nu×nv 网格而不是一个四边形：顶点色 AO 只有 4 个角的话会沿三角面对角线插值出折痕"""
    C = [Vector(c) + Vector(out) * 0.0008 for c in corners]
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    grid = []
    for j in range(nv + 1):
        v = j / nv
        left = C[0].lerp(C[3], v); right = C[1].lerp(C[2], v)
        grid.append([(bm.verts.new(left.lerp(right, i / nu)), (i / nu, 1 - v)) for i in range(nu + 1)])
    for j in range(nv):
        for i in range(nu):
            vs = [grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]]
            f = bm.faces.new([t[0] for t in vs])
            f.normal_update()
            if f.normal.dot(Vector(out)) < 0: f.normal_flip()
            for loop in f.loops: loop[uvl].uv = next(t[1] for t in vs if t[0] is loop.vert)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(decal_mat(os.path.splitext(os.path.basename(path))[0], path))
    ob['aspect'] = img_aspect(path); ob['width'] = (Vector(corners[1]) - Vector(corners[0])).length
    return ob

def roof_z(tree, x, y=0.0):
    h = hit(tree, (x, y, 1.0), (0, 0, -1))
    return None if h is None else h.z

def taillight(kind, i, tree, y, z, w, h, rear_x=None):
    """尾灯：深色灯框 + 红色灯罩（上） + 白色倒车灯（下），都嵌在车尾表面"""
    fx = rear_x if rear_x is not None else (front_x(tree, y, z, front=False) or -0.28)
    out = [(rbox(f'{kind}_tlframe{i}', (0.008, w + 0.006, h + 0.006), (fx + 0.001, y, z), material=TRIM()), 'light')]
    out.append((rbox(f'{kind}_tlred{i}', (0.01, w, h * 0.64), (fx - 0.001, y, z + h * 0.18), material=TAIL()), 'light'))
    out.append((rbox(f'{kind}_tlrev{i}', (0.01, w, h * 0.3), (fx - 0.001, y, z - h * 0.33), material=mat('LightReverse', hexc('#f4f1ea'), rough=0.2, emit=hexc('#ffffff'), emit_strength=0.15)), 'light'))
    return out

def decal(name, tree, side, x0, x1, z0, z1, path, nu=40, nv=14):
    """贴花：网格逐点从车外射线投到车身表面；没打到车身（轮拱洞）的面删掉。u 从观看者的左到右。"""
    bm = bmesh.new(); uv = bm.loops.layers.uv.new('UVMap')
    grid, miss = [], set()
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            u, v = i / nu, j / nv
            x = (x1 - u * (x1 - x0)) if side > 0 else (x0 + u * (x1 - x0))
            z = z1 - v * (z1 - z0)
            hit = tree.ray_cast(Vector((x, side * 0.6, z)), Vector((0, -side, 0)))
            if hit[0] is None or abs(hit[1].y) < 0.5:
                p = Vector((x, 0, z)); miss.add((i, j))
            else:
                p = hit[0] + hit[1] * 0.0011
            row.append((bm.verts.new(p), u, 1 - v))
        grid.append(row)
    flatten_seams(grid, 1, miss)
    for j in range(nv):
        for i in range(nu):
            if {(i, j), (i + 1, j), (i, j + 1), (i + 1, j + 1)} & miss: continue
            vs = [grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]]
            order = list(reversed(vs)) if side > 0 else vs
            f = bm.faces.new([a[0] for a in order])
            f.normal_update()        # 新建的面法线是零向量，不更新的话下面的“朝外”判断永远不生效
            if (f.normal.y > 0) != (side > 0):      # 保证朝外（Unity 会剔除背面）
                f.normal_flip()
            for loop in f.loops:
                a = next(t for t in vs if t[0] is loop.vert)
                loop[uv].uv = (a[1], a[2])
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(decal_mat(os.path.splitext(os.path.basename(path))[0], path))
    for p in ob.data.polygons: p.use_smooth = True
    return ob

# ---------------- 轮子 ----------------
def wheel(name, q, x, y, r, w, spokes=5, wire=False):
    side = 1 if y > 0 else -1
    k = r / 0.064; hw = w / 2
    prof = [(0.041, -hw * 0.9), (0.055, -hw), (0.0625, -hw * 0.8), (0.0642, -hw * 0.45), (0.0632, 0), (0.0642, hw * 0.45), (0.0625, hw * 0.8), (0.055, hw), (0.041, hw * 0.9)]
    if q.lod: prof = [prof[0], prof[1], prof[3], prof[5], prof[7], prof[8]]
    parts = [lathe_y(name + '_tire', [(a * k, b) for a, b in prof], q.tire_seg, RUBBER(), (x, y, r), side)]
    lip = [(0.04 * k, hw * 0.86), (0.0425 * k, hw * 0.93), (0.039 * k, hw * 0.97), (0.035 * k, hw * 0.6)]
    parts.append(lathe_y(name + '_lip', lip, q.tire_seg, CHROME(), (x, y, r), side))
    parts.append(cyl(name + '_face', 0.036 * k, 0.004, (x, y + side * hw * 0.55, r), (math.pi / 2, 0, 0), material=DARK(), verts=q.tire_seg))
    if q.small:
        parts.append(cyl(name + '_disc', 0.03 * k, 0.005, (x, y + side * hw * 0.3, r), (math.pi / 2, 0, 0), material=DISC(), verts=q.tire_seg))
        parts.append(rbox(name + '_cal', (0.018 * k, 0.01, 0.014 * k), (x - 0.016 * k, y + side * hw * 0.38, r + 0.016 * k), material=CALIPER(), rot=(0, math.radians(40), 0)))
    rim = CHROME()
    parts.append(cyl(name + '_hub', 0.011 * k, 0.01, (x, y + side * hw * 0.72, r), (math.pi / 2, 0, 0), material=rim, verts=10))
    if wire:
        parts.append(torus(name + '_ww', 0.052 * k, 0.0045 * k, (x, y + side * hw * 0.92, r), (math.pi / 2, 0, 0), material=mat('Whitewall', hexc('#f4efe6'), rough=0.6), seg=q.tire_seg, sides=6))
    for i in range(spokes if not wire else 12):
        a = 2 * math.pi * i / (spokes if not wire else 12) + 0.3
        rr = 0.023 * k
        th = 0.008 * k if not wire else 0.002 * k
        parts.append(rbox(f'{name}_sp{i}', (0.025 * k, 0.005, th), (x + math.cos(a) * rr, y + side * hw * 0.68, r + math.sin(a) * rr), material=rim, rot=(0, -a, 0)))
    return parts

def place_wheels(kind, q, tree, axles, W, w, parts_out, wire=False):
    """轮子收进翼子板：轮胎外侧比车身表面往里 0.006"""
    for i, (x, r) in enumerate(axles):
        for s in (-1, 1):
            ys = [surface_y(tree, x + dx, r + r * 0.95, s) for dx in (-0.03, 0, 0.03)]
            ys = [abs(v) for v in ys if v is not None]
            outer = (min(ys) if ys else W / 2) - 0.006
            yc = s * (outer - w / 2)
            parts_out += [(p, 'wheel' if '_tire' in p.name else 'wheelpart') for p in wheel(f'{kind}_w{i}{s}', q, x, yc, r, w, wire=wire)]

# ---------------- 通用：车灯 / 保险杠 / 车牌 / 后视镜 / 门把手 ----------------
def front_lights(kind, q, L, W, y, z, r=0.018):
    out = []
    for s in (-1, 1):
        out.append(torus(f'{kind}_bezel{s}', r * 1.1, 0.0034, (L / 2 - 0.007, s * y, z), (0, math.pi / 2, 0), material=CHROME(), seg=12 if q.lod == 0 else 8, sides=4))
        out.append(sphere(f'{kind}_lens{s}', r, (L / 2 - 0.009, s * y, z), material=HEAD(), scale=(0.45, 1, 1), seg=12 if q.lod == 0 else 8, rings=6 if q.lod == 0 else 4))
    return out

def mirror(kind, q, tree, s, x, z, P, mat_=None):
    """后视镜：镜杆从车身表面伸出 → 楔形镜壳（前圆后平）→ 朝后的镜面"""
    ys = abs(surface_y(tree, x, z, s) or 0.15)
    out = [(rbox(f'{kind}_mirarm{s}', (0.007, 0.016, 0.005), (x, s * (ys + 0.006), z), material=TRIM()), 'mount')]
    hy = ys + 0.02
    out.append((rbox(f'{kind}_mir{s}', (0.016, 0.024, 0.016), (x - 0.002, s * hy, z + 0.004), bevel=0.0045 * q.bev, seg=2, material=mat_ or P, taper=(0.75, 0.92), shift_top=(0.002, 0)), 'mount'))
    if q.small:
        out.append((rbox(f'{kind}_mirglass{s}', (0.002, 0.019, 0.011), (x - 0.0095, s * hy, z + 0.004), material=CHROME()), 'mount'))
    return out

def front_lights_mounted(kind, q, tree, y, z, r=0.018):
    """大灯总成：深色灯座（背面嵌进车身）+ 镀铬灯圈 + 灯罩，整体装在车头表面上，不在车壳上挖洞"""
    out = []
    for s in (-1, 1):
        fx = front_x(tree, s * y, z) or 0.27
        seg = 14 if q.lod == 0 else 8
        out.append(cyl(f'{kind}_lampbase{s}', r * 1.18, 0.01, (fx - 0.002, s * y, z), (0, math.pi / 2, 0), material=TRIM(), verts=seg))
        out.append(torus(f'{kind}_bezel{s}', r * 1.08, 0.0034, (fx + 0.004, s * y, z), (0, math.pi / 2, 0), material=CHROME(), seg=seg, sides=4 if q.lod else 6))
        out.append(sphere(f'{kind}_lens{s}', r, (fx + 0.003, s * y, z), material=HEAD(), scale=(0.42, 1, 1), seg=seg, rings=6 if q.lod == 0 else 4))
    return out

def grille_mounted(kind, q, tree, w, h, z):
    """格栅总成：镀铬外框 + 深色网底 + 横条，装在车头表面上"""
    fx = front_x(tree, 0, z) or 0.27
    out = [(rbox(f'{kind}_grilleback', (0.008, w, h), (fx - 0.001, 0, z), material=TRIM()), 'detail')]
    corners = [(fx + 0.0035, -w / 2, z - h / 2), (fx + 0.0035, w / 2, z - h / 2), (fx + 0.0035, w / 2, z + h / 2), (fx + 0.0035, -w / 2, z + h / 2)]
    out.append((tube(f'{kind}_grilleframe', corners, 0.0022, CHROME(), sides=6, closed=True), 'detail'))
    for i in range(3 if q.lod == 0 else 1):
        zz = z - h / 2 + h * (i + 1) / 4 if q.lod == 0 else z
        out.append((rbox(f'{kind}_slat{i}', (0.005, w - 0.008, 0.0035), (fx + 0.002, 0, zz), material=CHROME()), 'detail'))
    return out

def bumper(kind, L, W, z, front=True, mat_=None, h=0.026, t=0.016, wheel_edge=None):
    """包角保险杠：正面直段 + 两个圆弧拐角 + 侧面直段收进车身，路径平滑（急转会让截面折叠出尖刺）。
    两端必须在轮拱前面结束（wheel_edge = 轮拱外沿离车身中心的 x 距离）。"""
    sx = 1 if front else -1
    hw = W / 2 - 0.012
    xf = L / 2 + 0.006                      # 正面
    rc = 0.03                               # 拐角半径
    xe = L / 2 - 0.045 if wheel_edge is None else max(L / 2 - 0.045, wheel_edge + 0.006)
    xe = min(xe, xf - rc - 0.004)
    pts = [(xe, -hw)]
    for k in range(6):                      # 左拐角：从侧面转到正面
        a = -math.pi / 2 + (math.pi / 2) * k / 5
        pts.append((xf - rc + rc * math.cos(a), -hw + rc + rc * math.sin(a)))
    for k in range(6):                      # 右拐角
        a = (math.pi / 2) * k / 5
        pts.append((xf - rc + rc * math.cos(a), hw - rc + rc * math.sin(a)))
    pts.append((xe, hw))
    path = [(sx * x, y, z) for x, y in pts]
    if not front: path = list(reversed(path))
    return sweep(f'{kind}_bumper{"F" if front else "R"}', path, t, h, mat_ or CHROME(), bevel=0.005, seg=1)

# ---------------- 车型 ----------------
def S(x, zt, wr, wbelt, wt, zbelt, **kw): return dict(x=x, zt=zt, wr=wr, wbelt=wbelt, wt=wt, zbelt=zbelt, **kw)

def car(kind, q, P, c):
    """通用小汽车：截面放样车壳 → 挖轮拱 → 光照修正 → 减面传法线 → 内衬 / 卷边 / 缝线 / 灯 / 格栅 / 保险杠 / 车牌 / 后视镜 / 门把手 / 雨刮 / 排气 / 底盘 / 轮子。
    c = 车型参数（见 sedan_cfg）。返回 (parts, tree)"""
    L, W = c['L'], c['W']
    cutters = [cyl(f'{kind}_arch{i}', r * 1.12, W * 1.7, (x, 0, r), (math.pi / 2, 0, 0), verts=32 if q.lod == 0 else 16) for i, (x, r, w) in enumerate(c['axles'])]
    if c.get('cuts'): cutters += c['cuts'](q)
    body = body_shell(kind, P, q, c['st'], c['glass'], cutters)
    tree = bvh(body)
    parts = [(body, 'shell')]
    for i, (x, r, w) in enumerate(c['axles']):
        parts.append((liner(f'{kind}_liner{i}', x, r * 1.11, W, r, 24 if q.lod == 0 else 12, zmin=c.get('liner_zmin', 0.064)), 'liner'))
        if q.lod == 0:
            for s in (-1, 1):
                lp = arch_lip(f'{kind}_lip{i}{s}', tree, x, r * 1.12, r, s, P)
                if lp: parts.append((lp, 'lip'))
    if q.lod == 0:
        z0, z1 = c['door_z']
        for i, x in enumerate(c['doors']):
            for sd in (-1, 1):
                ln = seam_side(f'{kind}_door{i}{sd}', tree, x, z0, z1, sd)
                if ln: parts.append((ln, 'seam'))
        for nm, pl in c.get('top_seams', []):
            ln = seam_top(f'{kind}_{nm}', tree, pl)
            if ln: parts.append((ln, 'seam'))
    ly, lz, lr = c['lamp']
    parts += [(p, 'light') for p in front_lights_mounted(kind, q, tree, ly, lz, lr)]
    for s in (-1, 1):
        iy, iz = c['ind']
        fx = front_x(tree, s * iy, iz) or L / 2
        parts.append((rbox(f'{kind}_ind{s}', (0.008, 0.022, 0.01), (fx - 0.002, s * iy, iz), material=AMBER()), 'light'))
        ty, tz, tw, th = c['tail']
        parts += taillight(kind, s, tree, s * ty, tz, tw, th)
    gw, gh, gz = c['grille']
    parts += grille_mounted(kind, q, tree, gw, gh, gz)
    bz, bm_, bh, bt = c['bumper']
    fr = max(x + r * 1.12 for x, r, w in c['axles']); rr = max(-x + r * 1.12 for x, r, w in c['axles'])
    parts.append((bumper(kind, L, W, bz, True, bm_, bh, bt, wheel_edge=fr), 'bumper'))
    parts.append((bumper(kind, L, W, bz, False, bm_, bh, bt, wheel_edge=rr), 'bumper'))
    for x, nm in ((L / 2 + 0.013, 'F'), (-L / 2 - 0.013, 'R')):
        parts.append((rbox(f'{kind}_plate{nm}', (0.004, 0.062, 0.02), (x, 0, c['plate_z']), material=PLATE()), 'mount'))
    mx, mz = c['mirror']
    for s in (-1, 1):
        parts += mirror(kind, q, tree, s, mx, mz, P)
        if q.small:
            hz = c['handle_z']
            for hi, x in enumerate(c['handles']):
                yy = abs(surface_y(tree, x, hz, s) or W / 2)
                parts.append((rbox(f'{kind}_handle{hi}{s}', (0.02, 0.005, 0.005), (x, s * (yy + 0.0005), hz), bevel=0.0018, seg=1, material=CHROME()), 'mount'))
    if q.small:
        wxp, wzp = c['wiper']
        for s in (-1, 1):
            pa, pb = (wxp, s * 0.07 - 0.04), (wxp - 0.003, s * 0.07 + 0.03)
            za, zb = roof_z(tree, *pa) or wzp, roof_z(tree, *pb) or wzp + 0.004
            parts.append((sweep(f'{kind}_wiper{s}', [(pa[0], pa[1], za + 0.0014), (pb[0], pb[1], zb + 0.0014)], 0.003, 0.003, TRIM()), 'mount'))
        if c.get('exhaust', True):
            parts.append((cyl(f'{kind}_exhaust', 0.007, 0.04, (-L / 2 + 0.005, -0.08, 0.05), (0, math.pi / 2, 0), material=CHROME(), verts=10), 'mount'))
    for i, (x, r, w) in enumerate(c['axles']):
        place_wheels(f'{kind}{i}', q, tree, [(x, r)], W, w, parts, wire=c.get('wire', False))
    return parts, tree

def sedan_cfg(roof=0.234, boxy=False):
    wt = 0.124 if boxy else 0.119
    st = [
        S(-0.277, 0.122, 0.10, 0.10, 0.07, 0.112, zb=0.062, zr=0.072, crown=0.002),
        S(-0.268, 0.138, 0.134, 0.136, 0.108, 0.126, zb=0.05),
        S(-0.24, 0.146, 0.146, 0.147, 0.12, 0.134),
        S(-0.2, 0.151, 0.153, 0.153, 0.124, 0.138),
        S(-0.17, 0.153, 0.157, 0.156, 0.125, 0.14),
        S(-0.14, 0.155, 0.153, 0.153, 0.124, 0.143),
        S(-0.112, roof - (0.012 if boxy else 0.022), 0.149, 0.149, wt - 0.006, 0.146, cabin=True, crown=0.006),
        S(-0.066, roof, 0.147, 0.148, wt, 0.147, cabin=True, crown=0.005 if boxy else 0.007),
        S(-0.052, roof, 0.147, 0.148, wt, 0.147, cabin=True, crown=0.005 if boxy else 0.007),
        S(0.0, roof, 0.147, 0.148, wt, 0.147, cabin=True, crown=0.005 if boxy else 0.007),
        S(0.034, roof - 0.004, 0.148, 0.149, wt - 0.002, 0.147, cabin=True, crown=0.006),
        S(0.066, 0.19 + (0.01 if boxy else 0), 0.15, 0.151, 0.118, 0.146, cabin=True, crown=0.004),
        S(0.098, 0.152, 0.152, 0.152, 0.122, 0.142),
        S(0.14, 0.147, 0.154, 0.154, 0.124, 0.138),
        S(0.17, 0.143, 0.158, 0.157, 0.125, 0.134),
        S(0.21, 0.137, 0.153, 0.153, 0.122, 0.128),
        S(0.245, 0.128, 0.146, 0.146, 0.115, 0.118),
        S(0.267, 0.114, 0.133, 0.134, 0.1, 0.104, zb=0.052),
        S(0.277, 0.098, 0.1, 0.1, 0.07, 0.092, zb=0.064, zr=0.072, crown=0.002),
    ]
    return dict(L=0.55, W=0.30, st=st, glass=dict(side_glass={6, 8, 9}, wind={10, 11}, rear={5}),
                axles=[(0.17, 0.064, 0.056), (-0.17, 0.064, 0.056)], doors=(0.092, -0.056, -0.136), door_z=(0.066, 0.146),
                top_seams=[('hood', [(0.1, -0.11), (0.1, 0.11)]), ('hoodL', [(0.1, -0.115), (0.262, -0.105)]), ('hoodR', [(0.1, 0.115), (0.262, 0.105)]),
                           ('trunk', [(-0.137, -0.11), (-0.137, 0.11)]), ('trunkL', [(-0.137, -0.115), (-0.262, -0.105)]), ('trunkR', [(-0.137, 0.115), (-0.262, 0.105)])],
                lamp=(0.094, 0.104, 0.018), ind=(0.128, 0.084), tail=(0.1, 0.116, 0.042, 0.02), grille=(0.11, 0.03, 0.088),
                bumper=(0.064, None, 0.026, 0.016), plate_z=0.066, mirror=(0.072, 0.156), handles=(0.04, -0.098), handle_z=0.133, wiper=(0.093, 0.158))

def sedan(q):
    """家用轿车：通用小汽车 + 车顶天窗（玻璃嵌在车顶中段）+ 车顶后部鲨鱼鳍天线"""
    cfg = sedan_cfg(); cfg['glass'] = dict(cfg['glass'], sunroof={8})
    parts, tree = car('sedan', q, paint('sedan', '#3e8ef7'), cfg)
    xa = -0.088; za = roof_z(tree, xa) or 0.22
    parts.append((rbox('sedan_fin', (0.034, 0.011, 0.014), (xa, 0, za + 0.006), bevel=0.004 * q.bev, seg=2, material=TRIM(), taper=(0.35, 0.55), shift_top=(-0.008, 0)), 'mount'))
    return parts

def taxi(q):
    parts, tree = car('taxi', q, paint('taxi', '#ffcc1a'), sedan_cfg(roof=0.244, boxy=True))
    for s, side in (('R', 1), ('L', -1)):
        parts.append((decal_proj(f'taxi_dec{s}', tree, 'y', side, -0.01, 0.11, 0.28, os.path.join(LIV, f'taxi_{s}.png'), nu=24 if q.lod == 0 else 12, nv=8 if q.lod == 0 else 4), 'decal'))
    parts += taxi_roof_sign(tree, q)
    return parts

def lowrider(q):
    """低底盘改装车：又长又低，长引擎盖、长后备箱、短小车舱；钢丝轮 + 白边胎；镀铬保险杠；车身火焰纹 + 金色细线"""
    roof = 0.176
    st = [
        S(-0.312, 0.098, 0.1, 0.1, 0.075, 0.088, zb=0.04, zr=0.05, crown=0.002),
        S(-0.302, 0.112, 0.138, 0.14, 0.11, 0.104, zb=0.032, zr=0.044),
        S(-0.27, 0.118, 0.15, 0.151, 0.124, 0.11, zb=0.03, zr=0.042),
        S(-0.2, 0.121, 0.156, 0.156, 0.128, 0.112, zb=0.03, zr=0.042),
        S(-0.15, 0.122, 0.153, 0.153, 0.127, 0.114, zb=0.03, zr=0.042),
        S(-0.115, 0.124, 0.151, 0.151, 0.125, 0.116, zb=0.03, zr=0.042),
        S(-0.095, roof - 0.016, 0.149, 0.149, 0.118, 0.117, cabin=True, crown=0.003, zb=0.03, zr=0.042),
        S(-0.055, roof, 0.148, 0.148, 0.124, 0.118, cabin=True, crown=0.003, zb=0.03, zr=0.042),
        S(-0.041, roof, 0.148, 0.148, 0.124, 0.118, cabin=True, crown=0.003, zb=0.03, zr=0.042),
        S(0.01, roof, 0.148, 0.148, 0.124, 0.118, cabin=True, crown=0.003, zb=0.03, zr=0.042),
        S(0.042, roof - 0.003, 0.149, 0.149, 0.122, 0.118, cabin=True, crown=0.003, zb=0.03, zr=0.042),
        S(0.075, 0.15, 0.15, 0.15, 0.124, 0.118, cabin=True, crown=0.002, zb=0.03, zr=0.042),
        S(0.105, 0.124, 0.152, 0.152, 0.126, 0.116, zb=0.03, zr=0.042),
        S(0.16, 0.122, 0.154, 0.154, 0.128, 0.113, zb=0.03, zr=0.042),
        S(0.2, 0.12, 0.157, 0.157, 0.128, 0.11, zb=0.03, zr=0.042),
        S(0.25, 0.116, 0.153, 0.153, 0.124, 0.106, zb=0.03, zr=0.042),
        S(0.29, 0.108, 0.144, 0.145, 0.114, 0.098, zb=0.032, zr=0.044),
        S(0.305, 0.098, 0.13, 0.13, 0.1, 0.09, zb=0.036, zr=0.046),
        S(0.312, 0.086, 0.098, 0.098, 0.07, 0.08, zb=0.044, zr=0.052, crown=0.002),
    ]
    cfg = dict(L=0.624, W=0.30, st=st, glass=dict(side_glass={6, 8, 9}, wind={10, 11}, rear={5}),
               axles=[(0.2, 0.05, 0.05), (-0.2, 0.05, 0.05)], wire=True, liner_zmin=0.046, doors=(0.1, -0.04), door_z=(0.045, 0.116),
               top_seams=[('hood', [(0.106, -0.11), (0.106, 0.11)]), ('trunk', [(-0.116, -0.11), (-0.116, 0.11)])],
               lamp=(0.098, 0.08, 0.017), ind=(0.13, 0.062), tail=(0.105, 0.09, 0.05, 0.016), grille=(0.15, 0.026, 0.066),
               bumper=(0.05, None, 0.022, 0.016), plate_z=0.052, mirror=(0.07, 0.126), handles=(0.05, -0.065), handle_z=0.108, wiper=(0.104, 0.124))
    P = paint('lowrider', '#7b3fe4')
    parts, tree = car('lowrider', q, P, cfg)
    for s, side in (('R', 1), ('L', -1)):
        parts.append((decal_proj(f'lr_dec{s}', tree, 'y', side, 0.0, 0.082, 0.46, os.path.join(LIV, f'lowrider_{s}.png'), nu=36 if q.lod == 0 else 14, nv=16 if q.lod == 0 else 6), 'decal'))
    # 车顶 / 后备箱 / 引擎盖：金色手绘装饰线（俯视贴花）
    for nm, xc, w in (('roof', -0.006, 0.09), ('trunk', -0.205, 0.14), ('hood', 0.2, 0.15)):
        parts.append((decal_proj(f'lr_{nm}', tree, 'z', 1, xc, 0.0, w, os.path.join(LIV, 'lowrider_roof.png'), nu=20 if q.lod == 0 else 8, nv=10 if q.lod == 0 else 4), 'decal'))
    # 车身两侧的镀铬饰条（腰线下方）
    for sd in (-1, 1):
        ln = surface_line(f'lr_chrome{sd}', tree, [(-0.28 + 0.56 * k / 20, sd * 0.6, 0.06) for k in range(21)], (0, -sd, 0), width=0.004, material=CHROME())
        if ln: parts.append((ln, 'mount'))
    return parts

def rr_half(w, h, r, n=3):
    """圆角矩形截面的右半边（y, z）：从底边中点开始，经右下角、右边、右上角，到顶边中点（和 ring() 同样的点序，loft_shell 端盖要靠这个对称）"""
    pts = [(0, -h / 2), (w / 2 - r, -h / 2)]
    for k in range(1, n): a = -math.pi / 2 + math.pi / 2 * k / n; pts.append((w / 2 - r + r * math.cos(a), -h / 2 + r + r * math.sin(a)))
    pts += [(w / 2, -h / 2 + r), (w / 2, h / 2 - r)]
    for k in range(1, n): a = math.pi / 2 * k / n; pts.append((w / 2 - r + r * math.cos(a), h / 2 - r + r * math.sin(a)))
    pts += [(w / 2 - r, h / 2), (0, h / 2)]
    return pts

def rr_loft(name, q, L, w, h, r, material, loc, rot=(0, 0, 0), dome=0.0, ends=((0.0, 0.62), (0.0025, 0.9), (0.007, 1.0)), sub=1):
    """沿 x 放样的圆角长条（气门室盖、增压器壳体、进气歧管）：两头按 ends 逐步收小成圆头；dome = 顶面中间额外拱起的高度"""
    half = rr_half(w, h, r)
    half = [(y, z + (dome * (1 - (y / (w / 2)) ** 2) if z > 0 else 0)) for y, z in half]
    sec = half + [(-y, z) for y, z in reversed(half[1:-1])]
    st = [(-L / 2 + d, k) for d, k in ends] + [(L / 2 - d, k) for d, k in reversed(ends)]
    rings = [[(x, y * k, z * k) for y, z in sec] for x, k in st]
    ob = loft_shell(name, rings, [material], None, subsurf=sub if q.lod == 0 else 0)
    apply_all(ob)
    ob.location = loc; ob.rotation_euler = rot
    return ob

def pulley(name, q, x, z, r, w, material):
    """皮带轮：轮毂 + 两侧挡边（比轮槽大一圈，皮带夹在中间）+ 中心螺栓，轴向沿车长（x）"""
    seg = 20 if q.lod == 0 else 12
    out = [cyl(name + '_hub', r, w, (x, 0, z), (0, math.pi / 2, 0), material=material, verts=seg)]
    for k, dx in enumerate((-w / 2, w / 2)):
        out.append(cyl(f'{name}_fl{k}', r + 0.0035, 0.0018, (x + dx, 0, z), (0, math.pi / 2, 0), material=material, verts=seg, bevel=0.0006 * q.bev, seg=1))
    out.append(cyl(name + '_bolt', r * 0.32, 0.004, (x + w / 2 + 0.002, 0, z), (0, math.pi / 2, 0), material=CHROME(), verts=6))
    if q.small:
        for k in range(5):          # 减重孔（深色圆片嵌在轮面上）
            a = 2 * math.pi * k / 5 + 0.3
            out.append(cyl(f'{name}_hole{k}', r * 0.17, 0.0012, (x + w / 2 + 0.0004, math.cos(a) * r * 0.62, z + math.sin(a) * r * 0.62), (0, math.pi / 2, 0), material=DARK(), verts=8))
    return out

def engine_v8(q, x, zf, P):
    """改装车增压 V8（从引擎盖开口露出来的部分，zf = 开口底板高度）：
    两侧镀铬圆顶气门室盖（散热筋 + 螺栓）→ 中间进气歧管 → 6-71 式增压器（圆角壳体 + 粗横筋 + 前后端板）
    → 顶上两个化油器 + 圆形空滤（底盘 + 褶皱滤芯 + 顶盖 + 蝶形螺母）→ 前端增压器皮带轮 / 曲轴皮带轮 + 宽齿形皮带
    → 后端分电器 + 8 根红色高压线接到两侧火花塞"""
    out = []
    blk = mat('EngineBlock', hexc('#4a4553'), rough=0.45, metal=0.6)
    alu = mat('Blower', hexc('#cfd3da'), rough=0.24, metal=0.9)
    wire = mat('PlugWire', hexc('#e8382e'), rough=0.5)
    filt = mat('Filter', hexc('#d63a3a'), rough=0.7)
    E = lambda o: out.append((o, 'engine'))
    L = 0.1
    # 气门室盖：沿两排气缸向外倾 28°，底边贴着开口底板
    for sd in (-1, 1):
        ang = sd * math.radians(28)
        cy, cz = sd * 0.037, zf + 0.007
        E(rr_loft(f'hr_vc{sd}', q, L, 0.024, 0.014, 0.004, CHROME(), (x, cy, cz), (ang, 0, 0), dome=0.004))
        if q.small:
            up = Vector((0, -math.sin(ang), math.cos(ang))); side = Vector((0, math.cos(ang), math.sin(ang)))
            for k in (-1, 0, 1):        # 顶面三道纵向散热筋
                c = Vector((x, cy, cz)) + up * (0.0095 + 0.0035 * (1 - abs(k))) + side * k * 0.006
                E(rbox(f'hr_vcfin{sd}{k + 1}', (L * 0.72, 0.0022, 0.003), tuple(c), material=CHROME(), rot=(ang, 0, 0)))
            for k in range(4):         # 外沿压条螺栓
                c = Vector((x - L * 0.36 + L * 0.24 * k, cy, cz)) + side * 0.0125 + up * 0.001
                E(cyl(f'hr_vcbolt{sd}{k}', 0.0017, 0.004, tuple(c), (ang, 0, 0), material=CHROME(), verts=6))
            # 呼吸器：气门室盖前端一个小圆罐
            c = Vector((x + L * 0.32, cy, cz)) + up * 0.011
            E(cyl(f'hr_breather{sd}', 0.0055, 0.008, tuple(c), (ang, 0, 0), material=CHROME(), verts=12, bevel=0.0012 * q.bev, seg=1))
    # 进气歧管（两排之间的深色铸件）
    E(rr_loft('hr_intake', q, L * 0.9, 0.04, 0.018, 0.005, blk, (x, 0, zf + 0.008), sub=0))
    # 增压器
    bl, bw, bh = 0.084, 0.05, 0.032
    bz = zf + 0.016 + bh / 2
    E(rr_loft('hr_blower', q, bl, bw, bh, 0.009, alu, (x - 0.004, 0, bz)))
    for sd in (-1, 1):
        for k in range(3):         # 侧面粗横筋（壳体铸造筋，远处也看得出一棱一棱）
            E(rbox(f'hr_brib{sd}{k}', (bl - 0.016, 0.004, 0.0035), (x - 0.004, sd * (bw / 2 + 0.0012), bz - 0.009 + k * 0.009), bevel=0.001 * q.bev, seg=1, material=alu))
    for k, dx in enumerate((-bl / 2, bl / 2)):     # 前后端板
        E(rr_loft(f'hr_bplate{k}', q, 0.006, bw + 0.006, bh + 0.006, 0.01, blk, (x - 0.004 + dx, 0, bz), ends=((0, 0.95), (0.0015, 1.0)), sub=0))
        if q.small:
            for j, (yy, zz) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):
                E(cyl(f'hr_bpbolt{k}{j}', 0.0016, 0.003, (x - 0.004 + dx + (0.003 if dx > 0 else -0.003), yy * (bw / 2 - 0.002), bz + zz * (bh / 2 - 0.002)), (0, math.pi / 2, 0), material=CHROME(), verts=6))
    # 化油器 + 空滤（顶上两个，前后排）
    for k, ax in enumerate((x - 0.026, x + 0.018)):
        zt = bz + bh / 2
        E(rbox(f'hr_carb{k}', (0.026, 0.026, 0.009), (ax, 0, zt + 0.0045), bevel=0.002 * q.bev, seg=1, material=blk))
        z0 = zt + 0.009
        seg = 28 if q.lod == 0 else 14
        E(cyl(f'hr_acpan{k}', 0.021, 0.003, (ax, 0, z0 + 0.0015), material=CHROME(), verts=seg, bevel=0.0012 * q.bev, seg=1))
        E(cyl(f'hr_acfilter{k}', 0.0185, 0.008, (ax, 0, z0 + 0.007), material=filt, verts=seg))
        if q.small:
            for j in range(16):       # 滤芯褶
                a = 2 * math.pi * j / 16
                E(rbox(f'hr_pleat{k}{j}', (0.0022, 0.0022, 0.0078), (ax + math.cos(a) * 0.0188, math.sin(a) * 0.0188, z0 + 0.007), material=filt, rot=(0, 0, a)))
        E(cyl(f'hr_aclid{k}', 0.021, 0.003, (ax, 0, z0 + 0.0125), material=CHROME(), verts=seg, bevel=0.0012 * q.bev, seg=1))
        E(sphere(f'hr_acdome{k}', 0.014, (ax, 0, z0 + 0.0135), material=CHROME(), scale=(1, 1, 0.22), seg=seg, rings=6 if q.lod == 0 else 4))
        if q.small:
            E(cyl(f'hr_wnut{k}', 0.0026, 0.006, (ax, 0, z0 + 0.018), material=CHROME(), verts=8))
            E(rbox(f'hr_wing{k}', (0.011, 0.0018, 0.004), (ax, 0, z0 + 0.0195), bevel=0.0007, seg=1, material=CHROME(), taper=(1.25, 1)))
    # 前端：增压器皮带轮（鼻端）+ 曲轴皮带轮（在车身里）+ 宽齿形皮带
    xp = x - 0.004 + bl / 2 + 0.013
    z1, r1 = bz + 0.002, 0.014
    z2, r2 = zf - 0.03, 0.016
    E(cyl('hr_snout', 0.008, 0.012, (xp - 0.0075, 0, z1), (0, math.pi / 2, 0), material=alu, verts=14))
    for o in pulley('hr_bpul', q, xp, z1, r1, 0.012, alu) + pulley('hr_cpul', q, xp, z2, r2, 0.012, alu): E(o)
    bt = 0.0026
    path = [(xp, (r1 + bt / 2) * math.cos(a), z1 + (r1 + bt / 2) * math.sin(a)) for a in (math.pi * k / 10 for k in range(11))]
    path += [(xp, (r2 + bt / 2) * math.cos(a), z2 + (r2 + bt / 2) * math.sin(a)) for a in (math.pi + math.pi * k / 10 for k in range(11))]
    E(sweep('hr_belt', path, bt, 0.0105, RUBBER(), closed=True, up=(1, 0, 0)))
    if q.small:
        # 分电器（增压器后面）+ 8 根高压线：从分电器盖绕到两侧火花塞（气门室盖外下沿）
        dx_, dz_ = x - 0.004 - bl / 2 - 0.012, zf + 0.012
        E(cyl('hr_dist', 0.0065, 0.016, (dx_, 0, zf + 0.008), material=blk, verts=12))
        E(cyl('hr_distcap', 0.0095, 0.007, (dx_, 0, dz_ + 0.006), material=DARK(), verts=14, bevel=0.0015 * q.bev, seg=1))
        for sd in (-1, 1):
            ang = sd * math.radians(28)
            side = Vector((0, math.cos(ang), math.sin(ang))); up = Vector((0, -math.sin(ang), math.cos(ang)))
            for k in range(4):
                px = x - L * 0.33 + L * 0.22 * k
                plug = Vector((px, sd * 0.037, zf + 0.007)) + side * 0.0135 - up * 0.004
                a0 = Vector((dx_ + 0.004 * math.cos(k), sd * 0.006, dz_ + 0.009))
                mid = Vector(((a0.x + px) / 2 - 0.004, sd * (0.03 + 0.003 * k), zf + 0.024 - 0.002 * k))
                E(tube(f'hr_wire{sd}{k}', [tuple(a0), tuple(a0 + Vector((0, sd * 0.004, 0.004))), tuple(mid), tuple(plug + side * 0.004 + up * 0.003), tuple(plug)], 0.0015, wire, sides=4))
                E(cyl(f'hr_boot{sd}{k}', 0.0026, 0.006, tuple(plug), (ang, 0, 0), material=wire, verts=8))
    return out

def hotrod(q):
    """改装小钢炮：前低后高（车尾抬高把大后轮包住），引擎盖开口露出 V8，前轮后方出侧排气，前翼子板火焰纹"""
    roof = 0.226
    st = [
        S(-0.252, 0.15, 0.11, 0.11, 0.08, 0.14, zb=0.074, zr=0.084, crown=0.002),
        S(-0.244, 0.17, 0.138, 0.139, 0.11, 0.156, zb=0.066, zr=0.078),
        S(-0.215, 0.18, 0.152, 0.153, 0.124, 0.164, zb=0.064, zr=0.076),
        S(-0.15, 0.188, 0.162, 0.161, 0.128, 0.168, zb=0.062, zr=0.074),        # 大后轮的高翼子板
        S(-0.105, 0.184, 0.155, 0.155, 0.125, 0.164, zb=0.058, zr=0.07),
        S(-0.082, roof - 0.016, 0.151, 0.151, 0.112, 0.16, cabin=True, crown=0.004, zb=0.056, zr=0.068),
        S(-0.05, roof, 0.149, 0.149, 0.114, 0.156, cabin=True, crown=0.005),
        S(-0.038, roof, 0.149, 0.149, 0.114, 0.154, cabin=True, crown=0.005),
        S(0.0, roof - 0.004, 0.148, 0.148, 0.113, 0.15, cabin=True, crown=0.005),
        S(0.02, roof - 0.01, 0.147, 0.147, 0.111, 0.147, cabin=True, crown=0.004),
        S(0.046, 0.176, 0.145, 0.145, 0.11, 0.142, cabin=True, crown=0.003),
        S(0.07, 0.142, 0.14, 0.14, 0.11, 0.134),
        S(0.12, 0.134, 0.136, 0.136, 0.104, 0.126),
        S(0.165, 0.128, 0.142, 0.142, 0.1, 0.118),                              # 前轮
        S(0.21, 0.12, 0.13, 0.13, 0.094, 0.11),
        S(0.24, 0.11, 0.118, 0.118, 0.086, 0.1, zb=0.052),
        S(0.252, 0.098, 0.09, 0.09, 0.065, 0.09, zb=0.062, zr=0.07, crown=0.002),
    ]
    hood_cut = lambda q_: [rbox('hr_hoodcut', (0.112, 0.124, 0.08), (0.14, 0, 0.158), material=mat('EngineBay', hexc('#2a2630'), rough=0.75))]   # 开口底板在 0.118（比引擎盖低 1 cm），发动机多露出来
    cfg = dict(L=0.504, W=0.30, st=st, glass=dict(side_glass={5, 7, 8}, wind={9, 10}, rear={4}), cuts=hood_cut,
               axles=[(0.165, 0.052, 0.05), (-0.15, 0.076, 0.072)], doors=(0.06, -0.08), door_z=(0.08, 0.14),
               top_seams=[('trunk', [(-0.108, -0.11), (-0.108, 0.11)])],
               lamp=(0.08, 0.098, 0.016), ind=(0.11, 0.078), tail=(0.09, 0.14, 0.036, 0.018), grille=(0.09, 0.03, 0.084),
               bumper=(0.062, None, 0.022, 0.014), plate_z=0.064, mirror=(0.055, 0.15), handles=(0.0,), handle_z=0.132, wiper=(0.07, 0.142), exhaust=False)
    P = paint('hotrod', '#2f55d4')
    parts, tree = car('hotrod', q, P, cfg)
    parts += engine_v8(q, 0.14, 0.118, P)
    # 侧排气：前轮后方、门前，3 根歧管从翼子板侧面出来，汇进一根沿门槛往后、在后轮拱前结束的排气管
    for sd in (-1, 1):
        ys = abs(surface_y(tree, 0.085, 0.1, sd) or 0.14)
        for k, x in enumerate((0.072, 0.086, 0.1)):
            parts.append((tube(f'hr_hdr{sd}{k}', [(x, sd * (ys - 0.004), 0.104), (x, sd * (ys + 0.012), 0.096), (x - 0.01, sd * (ys + 0.016), 0.07)], 0.0042, CHROME(), sides=6), 'mount'))
        parts.append((tube(f'hr_pipe{sd}', [(0.082, sd * (ys + 0.016), 0.068), (-0.04, sd * (ys + 0.012), 0.072)], 0.0075, CHROME(), sides=8), 'mount'))
        parts.append((cyl(f'hr_tip{sd}', 0.0085, 0.01, (-0.043, sd * (ys + 0.012), 0.072), (0, math.pi / 2, 0), material=DARK(), verts=10), 'mount'))
    STRIPE = mat('StripeWhite', hexc('#f6f3ea'), rough=0.38, coat=0.35)
    for nm, (xa, xb) in (('trunk', (-0.246, -0.11)), ('roof', (-0.078, 0.016)), ('nose', (0.2, 0.246))):
        for k, yy in enumerate((-0.017, 0.017)):
            ln = surface_line(f'hr_stripe{nm}{k}', tree, [(xa + (xb - xa) * t / 16, yy, 1.0) for t in range(17)], (0, 0, -1), width=0.02, material=STRIPE)
            if ln: parts.append((ln, 'mount'))
    for s_, side in (('R', 1), ('L', -1)):
        parts.append((decal_proj(f'hr_dec{s_}', tree, 'y', side, -0.012, 0.106, 0.16, os.path.join(LIV, f'hotrod_{s_}.png'), nu=14 if q.lod == 0 else 6, nv=8 if q.lod == 0 else 3), 'decal'))
    return parts

# ---------------- 厢式车（冰淇淋车 / 救护车共用车身） ----------------
RED_LAMP = lambda: mat('LightRed', hexc('#ff3b4f'), rough=0.15, emit=hexc('#ff2d45'), emit_strength=0.6)
BLUE_LAMP = lambda: mat('LightBlue', hexc('#3e7bff'), rough=0.15, emit=hexc('#3e7bff'), emit_strength=0.6)
CLEAR_LAMP = lambda: mat('LightClear', hexc('#f2f6ff'), rough=0.12, emit=hexc('#ffffff'), emit_strength=0.4)
STEEL = lambda: mat('Steel', hexc('#b9bdc4'), rough=0.35, metal=0.8)
FRAME = lambda: mat('Frame', hexc('#2e2a35'), rough=0.6, metal=0.3)
ALU = lambda: mat('Alu', hexc('#c3c7ce'), rough=0.33, metal=0.85)
PANEL = lambda: mat('BoxPanel', hexc('#eeeae2'), rough=0.68)   # 喷涂厢板：比车漆粗糙，不像镜子一样反出地平线

def van_base(kind, q, P, sx=1.0, extra_cuts=()):
    """厢式车：截面放样车壳（驾驶室 + 方车厢）→ 挖轮拱（+ extra_cuts）→ 内衬 / 卷边 / 门缝 / 大灯 / 尾灯 / 后门车窗和把手 / 车牌 / 格栅 / 保险杠 / 后视镜 / 轮子。
    sx = 车长缩放（1.0 = 0.60 长的冰淇淋车）。返回 (parts, tree, axles)"""
    W = 0.32; L = 0.60 * sx
    st = [
        S(-0.302, 0.27, 0.12, 0.12, 0.1, 0.16, cabin=True, zb=0.062, zr=0.072, crown=0.002),
        S(-0.294, 0.287, 0.152, 0.152, 0.14, 0.165, cabin=True, zb=0.05),
        S(-0.26, 0.292, 0.158, 0.158, 0.147, 0.165, cabin=True),
        S(-0.17, 0.292, 0.162, 0.16, 0.148, 0.165, cabin=True),
        S(-0.06, 0.292, 0.158, 0.158, 0.148, 0.165, cabin=True),
        S(0.03, 0.292, 0.158, 0.158, 0.148, 0.165, cabin=True),     # 5 车厢 / 驾驶室分界（B 柱 5–6）
        S(0.045, 0.292, 0.158, 0.158, 0.148, 0.165, cabin=True),
        S(0.115, 0.29, 0.158, 0.158, 0.146, 0.165, cabin=True),
        S(0.13, 0.285, 0.158, 0.158, 0.145, 0.165, cabin=True),      # A 柱 8
        S(0.17, 0.235, 0.158, 0.158, 0.138, 0.163, cabin=True, crown=0.004),
        S(0.2, 0.172, 0.158, 0.158, 0.132, 0.158),                   # 前围
        S(0.235, 0.165, 0.162, 0.16, 0.132, 0.15),
        S(0.27, 0.152, 0.152, 0.152, 0.124, 0.138),
        S(0.293, 0.134, 0.136, 0.136, 0.104, 0.12, zb=0.052),
        S(0.302, 0.114, 0.1, 0.1, 0.07, 0.1, zb=0.064, zr=0.072, crown=0.002),
    ]
    for d in st: d['x'] *= sx
    axles = [(0.2 * sx, 0.064), (-0.18 * sx, 0.064)]
    cutters = [cyl(f'{kind}_arch{i}', r * 1.12, W * 1.7, (x, 0, r), (math.pi / 2, 0, 0), verts=32 if q.lod == 0 else 16) for i, (x, r) in enumerate(axles)]
    for f in extra_cuts: cutters += f()
    body = body_shell(kind, P, q, st, dict(side_glass={6}, wind={8, 9}), cutters)
    tree = bvh(body)
    parts = [(body, 'shell')]
    parts += [(liner(f'{kind}_liner{i}', x, r * 1.11, W, r, 24 if q.lod == 0 else 12), 'liner') for i, (x, r) in enumerate(axles)]
    if q.lod == 0:
        for i, (x, r) in enumerate(axles):
            for s in (-1, 1):
                lp = arch_lip(f'{kind}_lip{i}{s}', tree, x, r * 1.12, r, s, P)
                if lp: parts.append((lp, 'lip'))
    parts += [(p, 'light') for p in front_lights_mounted(kind, q, tree, 0.1, 0.118, 0.02)]
    if q.lod == 0:
        for sd in (-1, 1):
            ln = seam_side(f'{kind}_door{sd}', tree, 0.034 * sx, 0.07, 0.285, sd, n=14)
            if ln: parts.append((ln, 'seam'))
        ln = surface_line(f'{kind}_reardoor', tree, [(-0.8, 0, 0.07 + 0.215 * k / 14) for k in range(15)], (1, 0, 0))
        if ln: parts.append((ln, 'seam'))
        ln = seam_top(f'{kind}_hood', tree, [(0.2 * sx, -0.12), (0.2 * sx, 0.12)])
        if ln: parts.append((ln, 'seam'))
    for s in (-1, 1):
        parts += taillight(kind, s, tree, s * 0.125, 0.15, 0.024, 0.05)
        rx = front_x(tree, s * 0.06, 0.235, front=False) or -L / 2
        parts.append((rbox(f'{kind}_rearwin{s}', (0.008, 0.075, 0.05), (rx + 0.0025, s * 0.062, 0.235), bevel=0.004 * q.bev, seg=1, material=GLASS()), 'mount'))
        if q.small:
            rx2 = front_x(tree, s * 0.012, 0.16, front=False) or -L / 2
            parts.append((rbox(f'{kind}_rearhandle{s}', (0.005, 0.016, 0.005), (rx2 - 0.0015, s * 0.014, 0.16), bevel=0.0015, seg=1, material=CHROME()), 'mount'))
    fxp = front_x(tree, 0, 0.068) or L / 2
    parts.append((rbox(f'{kind}_plateF', (0.004, 0.062, 0.02), (fxp + 0.012, 0, 0.068), material=PLATE()), 'mount'))
    rxp = front_x(tree, 0, 0.1, front=False) or -L / 2
    parts.append((rbox(f'{kind}_plateR', (0.004, 0.062, 0.02), (rxp - 0.0015, 0, 0.1), material=PLATE()), 'mount'))
    parts += grille_mounted(kind, q, tree, 0.14, 0.03, 0.095)
    parts.append((bumper(kind, L, W, 0.066, True, TRIM(), 0.03, 0.018, wheel_edge=axles[0][0] + axles[0][1] * 1.12), 'bumper'))
    parts.append((bumper(kind, L, W, 0.066, False, TRIM(), 0.03, 0.018, wheel_edge=-axles[1][0] + axles[1][1] * 1.12), 'bumper'))
    for s in (-1, 1):
        parts += mirror(kind, q, tree, s, 0.17 * sx, 0.205, P, TRIM())
    place_wheels(kind, q, tree, axles, W, 0.058, parts)
    return parts, tree, axles

def icecream(q):
    """冰淇淋车：厢式车身 + 右侧售卖窗（窗洞、玻璃、镀铬窗框、窗台托架、条纹雨棚、撑杆）+ 车身滴流涂装 + 车顶行李架上的甜筒招牌"""
    kind = 'icecream'
    P = paint(kind, '#ffe3ef')
    WIN = (-0.055, 0.025, 0.19, 0.25)   # 售卖窗：x0, x1, z0, z1（右侧）
    wincut = lambda: [rbox(f'{kind}_wincut', (WIN[1] - WIN[0], 0.05, WIN[3] - WIN[2]), ((WIN[0] + WIN[1]) / 2, 0.149 + 0.025, (WIN[2] + WIN[3]) / 2))]
    parts, tree, axles = van_base(kind, q, P, 1.0, (wincut,))
    parts.append((decal_proj(f'{kind}_decB', tree, 'x', -1, 0.0, 0.185, 0.2, os.path.join(LIV, 'icecream_back.png'), nu=12 if q.lod == 0 else 4, nv=6 if q.lod == 0 else 2), 'decal'))
    x0, x1, z0, z1 = WIN
    xm, zm = (x0 + x1) / 2, (z0 + z1) / 2
    yw = surface_y(tree, xm, zm, 1) or 0.15          # 窗洞底（玻璃所在的面）
    parts.append((rbox(f'{kind}_serveglass', (x1 - x0 - 0.002, 0.003, z1 - z0 - 0.002), (xm, yw - 0.0005, zm), material=GLASS()), 'mount'))
    corners = []
    for (cx, cz) in ((x0, z0), (x1, z0), (x1, z1), (x0, z1)):
        yy = surface_y(tree, cx + (-0.003 if cx == x0 else 0.003), cz + (-0.003 if cz == z0 else 0.003), 1) or yw + 0.004
        corners.append((cx + (-0.002 if cx == x0 else 0.002), yy + 0.0008, cz + (-0.002 if cz == z0 else 0.002)))
    parts.append((sweep(f'{kind}_winframe', corners, 0.004, 0.004, CHROME(), closed=True, up=(0, 1, 0)), 'mount'))
    ys = surface_y(tree, xm, z0 - 0.006, 1) or yw
    parts.append((rbox(f'{kind}_sill', (x1 - x0 + 0.02, 0.03, 0.006), (xm, ys + 0.013, z0 - 0.004), bevel=0.002 * q.bev, seg=1, material=mat('Counter', hexc('#ffffff'), rough=0.4)), 'mount'))
    for bi, x in enumerate((x0 + 0.01, x1 - 0.01)):
        parts.append((rbox(f'{kind}_brk{bi}', (0.006, 0.024, 0.016), (x, ys + 0.01, z0 - 0.015), material=CHROME(), taper=(1, 0.3)), 'mount'))
    za = z1 + 0.014
    yt = surface_y(tree, xm, za, 1) or yw
    awm = decal_mat('awning', os.path.join(LIV, 'awning.png'))
    parts.append((rbox(f'{kind}_awning', (x1 - x0 + 0.03, 0.05, 0.004), (xm, yt + 0.023, za - 0.004), material=awm, rot=(math.radians(-14), 0, 0)), 'mount'))
    for si, x in enumerate((x0 - 0.01, x1 + 0.01)):
        yb = surface_y(tree, x, z1 - 0.025, 1) or yw
        parts.append((tube(f'{kind}_strut{si}', [(x, yb - 0.001, z1 - 0.025), (x, yt + 0.044, za - 0.011)], 0.0014, CHROME(), sides=6), 'mount'))
    for s, side in (('R', 1), ('L', -1)):
        parts.append((decal_proj(f'ic_dec{s}', tree, 'y', side, -0.13, 0.2, 0.3, os.path.join(LIV, f'icecream_{s}.png'), nu=20 if q.lod == 0 else 10, nv=12 if q.lod == 0 else 6), 'decal'))
    parts += icecream_roof_sign(tree, q, P)
    return parts

def ambulance(q):
    """救护车：厢式车身加长到 0.65；驾驶室顶警灯条（橡胶脚垫 → 底座 → 红红白蓝蓝五段灯罩 → 镀铬端盖），车厢后上角红色警示灯，
    后保险杠下的防滑踏板；白车身 + 红腰线 + AMBULANCE + 心电图标（不用红十字）"""
    kind = 'ambulance'; sx = 0.65 / 0.60; L = 0.60 * sx
    P = paint(kind, '#eceae3')
    parts, tree, axles = van_base(kind, q, P, sx)
    for s, side in (('R', 1), ('L', -1)):
        parts.append((decal_proj(f'am_dec{s}', tree, 'y', side, -0.152, 0.2, 0.29, os.path.join(LIV, f'ambulance_{s}.png'), nu=24 if q.lod == 0 else 10, nv=10 if q.lod == 0 else 4), 'decal'))
    parts.append((decal_proj('am_decB', tree, 'x', -1, 0.0, 0.175, 0.2, os.path.join(LIV, 'ambulance_back.png'), nu=12 if q.lod == 0 else 4, nv=6 if q.lod == 0 else 2), 'decal'))
    # 车顶：识别编号（俯视贴花）+ 车厢后部的车顶空调机（外壳 + 风扇罩 + 两侧百叶）
    parts.append((decal_proj('am_roof', tree, 'z', 1, -0.115, 0.0, 0.22, os.path.join(LIV, 'ambulance_roof.png'), nu=20 if q.lod == 0 else 8, nv=10 if q.lod == 0 else 4), 'decal'))
    xa = -0.272; za = min(roof_z(tree, xa + dx, dy) or 0.29 for dx in (-0.03, 0.03) for dy in (-0.055, 0.055))
    acm = mat('ACUnit', hexc('#d9d9d3'), rough=0.5)
    parts.append((rbox('am_ac', (0.06, 0.11, 0.026), (xa, 0, za + 0.012), bevel=0.006 * q.bev, seg=2, material=acm, taper=(0.92, 0.95)), 'mount'))
    parts.append((cyl('am_acfan', 0.021, 0.004, (xa, 0, za + 0.0255), material=DARK(), verts=20 if q.lod == 0 else 10), 'mount'))
    parts.append((torus('am_acring', 0.022, 0.0018, (xa, 0, za + 0.0275), material=CHROME(), seg=20 if q.lod == 0 else 10, sides=4), 'mount'))
    if q.small:
        for s in (-1, 1):
            for k in range(3):
                parts.append((rbox(f'am_aclouver{s}{k}', (0.044, 0.002, 0.003), (xa, s * 0.0535, za + 0.006 + k * 0.006), material=DARK()), 'mount'))
    # 警灯条
    xl = 0.09 * sx
    zr = roof_z(tree, xl) or 0.29
    for i, yy in enumerate((-0.075, 0.075)):
        zp = roof_z(tree, xl, yy) or zr
        parts.append((rbox(f'am_foot{i}', (0.03, 0.016, 0.008), (xl, yy, zp + 0.002), material=RUBBER()), 'mount'))
    zb = zr + 0.007
    parts.append((rbox('am_barbase', (0.036, 0.226, 0.008), (xl, 0, zb + 0.004), bevel=0.002 * q.bev, seg=1, material=TRIM()), 'mount'))
    segs = [(RED_LAMP, 0.04), (RED_LAMP, 0.04), (CLEAR_LAMP, 0.05), (BLUE_LAMP, 0.04), (BLUE_LAMP, 0.04)]
    tot = sum(w for _, w in segs) + 0.002 * (len(segs) - 1)
    y = -tot / 2
    for i, (m_, w) in enumerate(segs):
        parts.append((rbox(f'am_dome{i}', (0.03, w, 0.018), (xl, y + w / 2, zb + 0.017), bevel=0.006 * q.bev, seg=3, material=m_(), taper=(0.8, 0.94)), 'light'))
        y += w + 0.002
    for s in (-1, 1):
        parts.append((rbox(f'am_cap{s}', (0.034, 0.006, 0.02), (xl, s * (tot / 2 + 0.003), zb + 0.018), bevel=0.003 * q.bev, seg=2, material=CHROME()), 'mount'))
    # 车厢后上角警示灯
    for s in (-1, 1):
        rx = front_x(tree, s * 0.115, 0.268, front=False) or -L / 2
        parts.append((rbox(f'am_rcframe{s}', (0.008, 0.03, 0.022), (rx + 0.002, s * 0.115, 0.268), material=TRIM()), 'light'))
        parts.append((rbox(f'am_rclens{s}', (0.008, 0.024, 0.016), (rx - 0.001, s * 0.115, 0.268), bevel=0.003 * q.bev, seg=2, material=RED_LAMP()), 'light'))
    # 后踏板：顶面贴着后保险杠底面，后半截露出来的部分有防滑条
    rxb = -L / 2
    parts.append((rbox('am_step', (0.04, 0.2, 0.006), (rxb - 0.012, 0, 0.048), bevel=0.0015 * q.bev, seg=1, material=STEEL()), 'mount'))
    if q.small:
        for k in range(2):
            parts.append((rbox(f'am_tread{k}', (0.004, 0.19, 0.0025), (rxb - 0.029 + k * 0.007, 0, 0.0515), material=TRIM()), 'mount'))
    return parts

def truck(q):
    """平头厢式货车（三轴，长 1.0）：
    驾驶室截面放样（陡挡风、侧窗、门缝、上车踏板、扶手、大后视镜、顶部示廓灯、方形大灯、钢保险杠）
    + 车架纵梁 / 横梁 / 板簧 / 车桥 / 传动轴 + 油箱（带绑带）/ 电瓶箱 + 排气烟囱（隔热罩、防雨帽）
    + 厢体（铝包角立柱、上下边梁、立筋、铆钉、后门带锁杆和铰链、侧示廓灯）+ 后横梁尾灯 + 防钻撞护栏 + 挡泥板；厢体两侧涂鸦"""
    kind, L, W = 'truck', 1.0, 0.34
    P = paint('truck', '#ff5fa2')
    st = [
        S(0.262, 0.37, 0.15, 0.15, 0.13, 0.25, cabin=True, zb=0.11, zr=0.12, crown=0.002),
        S(0.27, 0.388, 0.165, 0.165, 0.15, 0.25, cabin=True, zb=0.104, zr=0.116),
        S(0.3, 0.394, 0.17, 0.17, 0.156, 0.25, cabin=True, zb=0.104, zr=0.116),
        S(0.355, 0.396, 0.17, 0.17, 0.157, 0.25, cabin=True, zb=0.104, zr=0.116),
        S(0.38, 0.396, 0.17, 0.17, 0.157, 0.25, cabin=True, zb=0.104, zr=0.116),      # 4 侧窗 4–5
        S(0.452, 0.394, 0.17, 0.17, 0.156, 0.25, cabin=True, zb=0.104, zr=0.116),
        S(0.474, 0.386, 0.168, 0.168, 0.152, 0.248, cabin=True, crown=0.004, zb=0.104, zr=0.116),   # 6 挡风 6–7
        S(0.494, 0.264, 0.166, 0.166, 0.15, 0.236, cabin=True, crown=0.003, zb=0.104, zr=0.116),
        S(0.503, 0.24, 0.162, 0.162, 0.14, 0.215, zb=0.106, zr=0.118),
        S(0.508, 0.215, 0.15, 0.15, 0.12, 0.19, zb=0.112, zr=0.122, crown=0.002),
    ]
    FX, R0 = 0.405, 0.068
    body = body_shell(kind, P, q, st, dict(side_glass={4}, wind={6}), [cyl('truck_arch0', R0 * 1.12, W * 1.7, (FX, 0, R0), (math.pi / 2, 0, 0), verts=32 if q.lod == 0 else 16)])
    tree = bvh(body)
    parts = [(body, 'shell')]
    # 前轮拱：内衬分左右两片（中间让出车架纵梁），卷边
    for s in (-1, 1):
        parts.append((liner(f'truck_liner{s}', FX, R0 * 1.11, W, R0, 24 if q.lod == 0 else 12, zmin=0.106, ys=(s * 0.074, s * 0.168)), 'liner'))
        if q.lod == 0:
            lp = arch_lip(f'truck_lip{s}', tree, FX, R0 * 1.12, R0, s, P)
            if lp: parts.append((lp, 'lip'))
    # 车门：前后竖缝 + 下缘横缝，门把手；驾驶室后角扶手；门下上车踏板
    for sd in (-1, 1):
        if q.lod == 0:
            for i, x in enumerate((0.332, 0.468)):
                ln = seam_side(f'truck_door{i}{sd}', tree, x, 0.152, 0.386, sd, n=14)
                if ln: parts.append((ln, 'seam'))
            ln = surface_line(f'truck_doorlow{sd}', tree, [(0.332 + 0.136 * k / 12, sd * 0.6, 0.152) for k in range(13)], (0, -sd, 0))
            if ln: parts.append((ln, 'seam'))
        if q.small:
            yy = abs(surface_y(tree, 0.35, 0.255, sd) or 0.17)
            parts.append((rbox(f'truck_handle{sd}', (0.022, 0.005, 0.006), (0.35, sd * (yy + 0.0005), 0.255), bevel=0.0018, seg=1, material=CHROME()), 'mount'))
            gx = 0.28
            g = []
            for k, z in enumerate((0.19, 0.33)):
                yg = abs(surface_y(tree, gx, z, sd) or 0.165)
                parts.append((rbox(f'truck_grabbr{sd}{k}', (0.006, 0.012, 0.006), (gx, sd * (yg + 0.004), z), material=STEEL()), 'mount'))
                g.append(yg)
            yt = max(g) + 0.009
            parts.append((tube(f'truck_grab{sd}', [(gx, sd * yt, 0.185), (gx, sd * yt, 0.335)], 0.0028, STEEL(), sides=8), 'mount'))
        parts.append((rbox(f'truck_stepplate{sd}', (0.05, 0.004, 0.052), (0.3, sd * 0.15, 0.092), material=FRAME()), 'mount'))
        parts.append((rbox(f'truck_step{sd}', (0.05, 0.03, 0.005), (0.3, sd * 0.165, 0.072), bevel=0.0015 * q.bev, seg=1, material=STEEL()), 'mount'))
        if q.small:
            for k in range(3):
                parts.append((rbox(f'truck_grip{sd}{k}', (0.044, 0.003, 0.002), (0.3, sd * (0.156 + 0.009 * k), 0.0755), material=TRIM()), 'mount'))
    # 车头：格栅、方形大灯、转向灯、钢保险杠、车牌
    parts += grille_mounted(kind, q, tree, 0.17, 0.04, 0.17)
    for s in (-1, 1):
        fx = front_x(tree, s * 0.12, 0.14) or 0.508
        parts.append((rbox(f'truck_hlbez{s}', (0.01, 0.052, 0.03), (fx - 0.002, s * 0.12, 0.14), bevel=0.003 * q.bev, seg=1, material=TRIM()), 'light'))
        parts.append((rbox(f'truck_hl{s}', (0.008, 0.044, 0.022), (fx + 0.002, s * 0.12, 0.14), bevel=0.003 * q.bev, seg=2, material=HEAD()), 'light'))
        fi = front_x(tree, s * 0.12, 0.175) or 0.508
        parts.append((rbox(f'truck_ind{s}', (0.008, 0.03, 0.012), (fi - 0.001, s * 0.12, 0.175), bevel=0.002 * q.bev, seg=1, material=AMBER()), 'light'))
    parts.append((bumper(kind, L, W, 0.1, True, STEEL(), 0.036, 0.02, wheel_edge=FX + R0 * 1.12), 'bumper'))
    parts.append((rbox('truck_plateF', (0.004, 0.062, 0.02), (0.518, 0, 0.1), material=PLATE()), 'mount'))
    # 雨刮（挡风玻璃下沿）、顶部示廓灯
    if q.small:
        for k, (y0, y1) in enumerate(((-0.13, -0.025), (0.005, 0.11))):
            f0 = front_x(tree, y0, 0.286) or 0.49; f1 = front_x(tree, y1, 0.286) or 0.49
            parts.append((tube(f'truck_wiper{k}', [(f0 + 0.002, y0, 0.286), (f1 + 0.002, y1, 0.286)], 0.0016, TRIM(), sides=6), 'mount'))
    for k, yy in enumerate((-0.06, -0.03, 0.0, 0.03, 0.06)):
        zr = roof_z(tree, 0.463, yy) or 0.39
        parts.append((rbox(f'truck_marker{k}', (0.012, 0.016, 0.007), (0.463, yy, zr + 0.002), bevel=0.003 * q.bev, seg=2, material=AMBER()), 'light'))
    # 大后视镜：上下两根支臂从车门伸出，高镜壳 + 镜面
    for s in (-1, 1):
        xm = 0.47
        y1 = abs(surface_y(tree, xm, 0.33, s) or 0.16); y2 = abs(surface_y(tree, xm, 0.22, s) or 0.165)
        parts.append((tube(f'truck_mirarm{s}0', [(xm, s * (y1 - 0.002), 0.33), (xm, s * (y1 + 0.03), 0.335), (xm - 0.004, s * 0.206, 0.33)], 0.0025, STEEL(), sides=6), 'mount'))
        parts.append((tube(f'truck_mirarm{s}1', [(xm, s * (y2 - 0.002), 0.22), (xm - 0.004, s * 0.206, 0.235)], 0.0025, STEEL(), sides=6), 'mount'))
        parts.append((rbox(f'truck_mir{s}', (0.012, 0.026, 0.11), (xm - 0.006, s * 0.212, 0.282), bevel=0.004 * q.bev, seg=2, material=TRIM()), 'mount'))
        parts.append((rbox(f'truck_mirglass{s}', (0.002, 0.02, 0.1), (xm - 0.0125, s * 0.212, 0.282), material=CHROME()), 'mount'))
    # 车架：两根纵梁 + 横梁 + 板簧 + 车桥 + 传动轴
    for s in (-1, 1):
        parts.append((rbox(f'truck_rail{s}', (0.985, 0.014, 0.03), (0.0075, s * 0.06, 0.1), bevel=0.0015 * q.bev, seg=1, material=FRAME()), 'chassis'))
    for k, x in enumerate((0.45, 0.2, -0.05, -0.28, -0.46)):
        parts.append((rbox(f'truck_xm{k}', (0.012, 0.106, 0.022), (x, 0, 0.1), material=FRAME()), 'chassis'))
    REAR = (-0.2, -0.355)
    for i, x in enumerate((FX,) + REAR):
        for s in (-1, 1):
            parts.append((rbox(f'truck_leaf{i}{s}', (0.13, 0.012, 0.008), (x, s * 0.06, 0.081), material=FRAME()), 'chassis'))
            if q.small:
                for e in (-1, 1):
                    parts.append((rbox(f'truck_hanger{i}{s}{e}', (0.008, 0.01, 0.012), (x + e * 0.062, s * 0.06, 0.086), material=FRAME()), 'chassis'))
        yc = 0.104 if i == 0 else 0.121
        parts.append((cyl(f'truck_axle{i}', 0.008, 2 * yc, (x, 0, R0), (math.pi / 2, 0, 0), material=FRAME(), verts=10), 'wheelpart'))
        if i > 0:
            parts.append((sphere(f'truck_diff{i}', 0.022, (x, 0, R0), material=FRAME(), scale=(1.2, 1, 1), seg=14 if q.lod == 0 else 8, rings=8 if q.lod == 0 else 5), 'wheelpart'))
    parts.append((cyl('truck_shaft0', 0.006, 0.5, (0.05, 0, 0.078), (0, math.pi / 2, 0), material=FRAME(), verts=8), 'wheelpart'))
    parts.append((cyl('truck_shaft1', 0.006, 0.155, (-0.2775, 0, 0.074), (0, math.pi / 2, 0), material=FRAME(), verts=8), 'wheelpart'))
    # 油箱（左）：两道绑带 + 支架挂在纵梁外侧；电瓶箱（右）
    parts.append((cyl('truck_tank', 0.032, 0.15, (0.14, -0.132, 0.1), (0, math.pi / 2, 0), material=ALU(), verts=20 if q.lod == 0 else 10, bevel=0.006 * q.bev, seg=2), 'chassis'))
    for k, x in enumerate((0.09, 0.19)):
        parts.append((torus(f'truck_strap{k}', 0.0325, 0.0018, (x, -0.132, 0.1), (0, math.pi / 2, 0), material=TRIM(), seg=20 if q.lod == 0 else 10, sides=4), 'chassis'))
        parts.append((rbox(f'truck_tankbr{k}', (0.01, 0.036, 0.008), (x, -0.085, 0.1), material=FRAME()), 'chassis'))
        parts.append((rbox(f'truck_battbr{k}', (0.01, 0.034, 0.008), (x, 0.084, 0.1), material=FRAME()), 'chassis'))
    parts.append((cyl('truck_tankcap', 0.008, 0.006, (0.18, -0.132, 0.1335), material=CHROME(), verts=12), 'chassis'))
    parts.append((rbox('truck_batt', (0.09, 0.045, 0.045), (0.14, 0.123, 0.1), bevel=0.003 * q.bev, seg=1, material=TRIM()), 'chassis'))
    parts.append((rbox('truck_battlid', (0.094, 0.049, 0.006), (0.14, 0.123, 0.1245), bevel=0.002 * q.bev, seg=1, material=ALU()), 'chassis'))
    # 排气烟囱（右后，驾驶室和厢体之间）
    sx_, sy_ = 0.2505, 0.14
    parts.append((tube('truck_stack', [(sx_, 0.07, 0.1), (sx_, sy_, 0.125), (sx_, sy_, 0.44)], 0.0085, CHROME(), sides=10 if q.lod == 0 else 6), 'mount'))
    parts.append((cyl('truck_shield', 0.011, 0.09, (sx_, sy_, 0.31), material=TRIM(), verts=12 if q.lod == 0 else 8), 'mount'))
    parts.append((cyl('truck_raincap', 0.0095, 0.003, (sx_ + 0.002, sy_, 0.4415), (0, math.radians(25), 0), material=FRAME(), verts=12 if q.lod == 0 else 8), 'mount'))
    parts.append((rbox('truck_stackbr', (0.014, 0.01, 0.008), (0.258, sy_, 0.25), material=STEEL()), 'mount'))
    # 厢体
    x0, x1, z0, z1, hy = -0.49, 0.236, 0.16, 0.425, 0.165
    xc, lx, lz, zm = (x0 + x1) / 2, x1 - x0, z1 - z0, (z0 + z1) / 2
    box = rbox('truck_box', (lx, 2 * hy, lz), (xc, 0, zm), bevel=0.004 * q.bev, seg=2, material=PANEL())
    sd = box.modifiers.new('grid', 'SUBSURF'); sd.subdivision_type = 'SIMPLE'; sd.levels = 2 if q.lod == 0 else 1   # 大平板只有 4 个角顶点时，AO 沿三角面对角线插值会出折痕
    box.modifiers.move(len(box.modifiers) - 1, 0)       # 细分放最前：先切网格再倒角、再算加权法线（放后面会冲掉自定义法线，平板被倒角边拽弯）
    parts.append((box, 'body'))
    for s in (-1, 1):
        parts.append((rbox(f'truck_sill{s}', (lx, 0.016, 0.045), (xc, s * 0.06, 0.1375), material=FRAME()), 'chassis'))
        parts.append((rbox(f'truck_botrail{s}', (lx + 0.004, 0.008, 0.02), (xc, s * (hy + 0.002), z0 + 0.01), bevel=0.002 * q.bev, seg=1, material=ALU()), 'mount'))
        parts.append((rbox(f'truck_toprail{s}', (lx + 0.004, 0.008, 0.014), (xc, s * (hy + 0.002), z1 - 0.007), bevel=0.002 * q.bev, seg=1, material=ALU()), 'mount'))
        for k, x in enumerate((x0, x1)):
            parts.append((rbox(f'truck_post{s}{k}', (0.016, 0.016, lz + 0.002), (x, s * hy, zm), bevel=0.003 * q.bev, seg=2, material=ALU()), 'mount'))
        for k, x in enumerate((0.195, -0.45)):
            parts.append((rbox(f'truck_rib{s}{k}', (0.012, 0.006, lz - 0.03), (x, s * (hy + 0.002), zm), bevel=0.0015 * q.bev, seg=1, material=ALU()), 'mount'))
        if q.small:
            for k in range(15):
                x = x0 + 0.03 + (lx - 0.06) * k / 14
                parts.append((cyl(f'truck_rivet{s}{k}', 0.0018, 0.002, (x, s * (hy + 0.0065), z0 + 0.01), (math.pi / 2, 0, 0), material=ALU(), verts=6), 'mount'))
            parts.append((rbox(f'truck_sidemkF{s}', (0.012, 0.004, 0.008), (x1 - 0.03, s * (hy + 0.007), z0 + 0.01), material=AMBER()), 'light'))
            parts.append((rbox(f'truck_sidemkR{s}', (0.012, 0.004, 0.008), (x0 + 0.03, s * (hy + 0.007), z0 + 0.01), material=TAIL()), 'light'))
    for k, x in enumerate((x0 - 0.002, x1 + 0.002)):
        parts.append((rbox(f'truck_endtop{k}', (0.008, 2 * hy, 0.014), (x, 0, z1 - 0.007), bevel=0.002 * q.bev, seg=1, material=ALU()), 'mount'))
        parts.append((rbox(f'truck_endbot{k}', (0.008, 2 * hy, 0.02), (x, 0, z0 + 0.01), bevel=0.002 * q.bev, seg=1, material=ALU()), 'mount'))
    # 厢顶：横向加强筋 + 前部通风口 + 涂鸦签名（玩家从上往下看，厢顶是整辆车最显眼的面）
    rx_, rw = -0.2, 0.3
    for k in range(7):
        x = x0 + 0.06 + (lx - 0.12) * k / 6
        if abs(x - rx_) < rw / 2 + 0.008: continue          # 涂鸦盖住的那几根不做（像是喷在上面）
        parts.append((rbox(f'truck_roofrib{k}', (0.005, 2 * hy - 0.012, 0.0016), (x, 0, z1 + 0.0008), material=ALU()), 'mount'))
    parts.append((rbox('truck_ventbase', (0.062, 0.082, 0.002), (0.16, 0, z1 + 0.001), material=ALU()), 'mount'))
    parts.append((rbox('truck_vent', (0.05, 0.07, 0.014), (0.16, 0, z1 + 0.009), bevel=0.004 * q.bev, seg=2, material=ALU(), taper=(0.7, 0.8)), 'mount'))
    if q.small:
        for k in range(3):
            parts.append((rbox(f'truck_ventslot{k}', (0.026, 0.0035, 0.002), (0.16, (k - 1) * 0.014, z1 + 0.0162), material=DARK()), 'mount'))
    rp = os.path.join(LIV, 'truck_roof.png'); rh = rw / img_aspect(rp); zt = z1
    parts.append((quad_decal('truck_rooftag', [(rx_ - rw / 2, rh / 2, zt), (rx_ + rw / 2, rh / 2, zt), (rx_ + rw / 2, -rh / 2, zt), (rx_ - rw / 2, -rh / 2, zt)], rp, (0, 0, 1)), 'decal'))
    for k, yy in enumerate((-0.12, 0.0, 0.12)):
        parts.append((rbox(f'truck_frontmk{k}', (0.004, 0.016, 0.007), (x1 + 0.007, yy, 0.418), material=AMBER()), 'light'))
    # 后门：两扇门板 + 锁杆（上下支座、中间把手）+ 铰链
    for s in (-1, 1):
        parts.append((rbox(f'truck_door{s}', (0.004, hy - 0.004, lz - 0.04), (x0 - 0.002, s * (hy / 2 + 0.0005), zm), material=PANEL()), 'mount'))
        for k, yy in enumerate((0.04, 0.125)):
            parts.append((tube(f'truck_lockbar{s}{k}', [(x0 - 0.008, s * yy, 0.185), (x0 - 0.008, s * yy, 0.4)], 0.0028, STEEL(), sides=8 if q.lod == 0 else 5), 'mount'))
            for j, z in enumerate((0.19, 0.395)):
                parts.append((rbox(f'truck_lockbr{s}{k}{j}', (0.008, 0.012, 0.006), (x0 - 0.006, s * yy, z), material=STEEL()), 'mount'))
            parts.append((rbox(f'truck_lockh{s}{k}', (0.004, 0.03, 0.006), (x0 - 0.011, s * (yy - 0.013), 0.27), bevel=0.0015 * q.bev, seg=1, material=STEEL()), 'mount'))
        for j, z in enumerate((0.21, 0.29, 0.37)):
            parts.append((rbox(f'truck_hinge{s}{j}', (0.008, 0.024, 0.012), (x0 - 0.006, s * (hy - 0.008), z), material=STEEL()), 'mount'))
    # 后横梁（尾灯、车牌）+ 防钻撞护栏 + 挡泥板
    parts.append((rbox('truck_rearsill', (0.016, 2 * hy, 0.03), (x0 + 0.006, 0, 0.145), material=FRAME()), 'chassis'))
    for s in (-1, 1):
        parts += taillight(kind, s, tree, s * 0.125, 0.145, 0.036, 0.022, rear_x=x0 - 0.002)
    parts.append((rbox('truck_plateR', (0.004, 0.062, 0.02), (x0 - 0.004, 0, 0.145), material=PLATE()), 'mount'))
    parts.append((rbox('truck_guard', (0.02, 0.3, 0.024), (x0 + 0.008, 0, 0.065), bevel=0.003 * q.bev, seg=1, material=STEEL()), 'mount'))
    for s in (-1, 1):
        parts.append((rbox(f'truck_guardpost{s}', (0.014, 0.014, 0.05), (x0 + 0.01, s * 0.06, 0.095), material=FRAME()), 'chassis'))
        parts.append((rbox(f'truck_flap{s}', (0.004, 0.06, 0.09), (-0.438, s * 0.121, 0.115), material=RUBBER()), 'mount'))
    # 厢体两侧涂鸦（平面，按贴图比例，不拉伸；两侧都从左往右读）
    path = os.path.join(LIV, 'truck_side.png'); asp = img_aspect(path)
    w = 0.56; h = w / asp; xd, zd = -0.125, 0.29
    for s in (-1, 1):
        r = -s          # 观看者的“右手”方向（x 分量）
        c = [(xd - r * w / 2, s * hy, zd + h / 2), (xd + r * w / 2, s * hy, zd + h / 2), (xd + r * w / 2, s * hy, zd - h / 2), (xd - r * w / 2, s * hy, zd - h / 2)]
        parts.append((quad_decal(f'truck_graffiti{s}', c, path, (0, s, 0)), 'decal'))
    # 轮子：前轮收进翼子板；后双桥在厢体下面（外侧比厢体收进 9 mm）
    place_wheels('truck0', q, tree, [(FX, R0)], W, 0.06, parts)
    for i, x in enumerate(REAR):
        for s in (-1, 1):
            parts += [(p, 'wheel' if '_tire' in p.name else 'wheelpart') for p in wheel(f'truck{i + 1}_w{s}', q, x, s * (0.156 - 0.035), R0, 0.07, spokes=8)]
    return parts

def taxi_roof_sign(tree, q):
    """出租车顶灯：两条带软垫的支脚 → 黑色底座 → 梯形灯箱（暖白发光）→ 前后两面 TAXI"""
    x = -0.035
    zr = roof_z(tree, x) or 0.24
    out = []
    for i, yy in enumerate((-0.045, 0.045)):
        zp = roof_z(tree, x, yy) or zr
        out.append((rbox(f'tx_foot{i}', (0.05, 0.016, 0.008), (x, yy, zp + 0.002), material=RUBBER()), 'mount'))
    zb = zr + 0.007
    out.append((rbox('tx_signbase', (0.046, 0.13, 0.008), (x, 0, zb + 0.004), material=TRIM()), 'mount'))
    z0, z1 = zb + 0.008, zb + 0.008 + 0.036
    pts = [(x - 0.019, z0), (x + 0.019, z0), (x + 0.014, z1), (x - 0.014, z1)]
    box = profile_solid('tx_signbox', pts, 0.12, mat('SignBox', hexc('#fff3c4'), rough=0.35, emit=hexc('#ffe7a0'), emit_strength=0.35), bevel=0.004 * q.bev, seg=2)
    out.append((box, 'mount'))
    path = os.path.join(LIV, 'taxi_sign.png'); asp = img_aspect(path)
    w = 0.104; h = w / asp
    for sx in (1, -1):        # 车头方向一面、车尾方向一面
        # 灯箱斜面：从 (x±0.019, z0) 到 (x±0.014, z1)，文字居中贴在斜面上
        a = Vector((x + sx * 0.019, 0, z0)); b = Vector((x + sx * 0.014, 0, z1))
        up = (b - a).normalized(); mid = (a + b) / 2
        nrm = Vector((sx * (b - a).z, 0, -sx * (b - a).x)).normalized() if False else Vector((sx * up.z, 0, -sx * up.x)).normalized()
        if nrm.x * sx < 0: nrm = -nrm
        rightv = Vector((0, 1, 0)) if sx > 0 else Vector((0, -1, 0))     # 从车头往后看，右手是 +y；从车尾看是 -y
        tl = mid + up * h / 2 - rightv * w / 2; tr = mid + up * h / 2 + rightv * w / 2
        br = mid - up * h / 2 + rightv * w / 2; bl = mid - up * h / 2 - rightv * w / 2
        out.append((quad_decal(f'tx_signtext{sx}', [tl, tr, br, bl], path, nrm), 'decal'))
    return out

def icecream_roof_sign(tree, q, P):
    """冰淇淋车顶：行李架（两根纵杆 + 4 个支脚 + 两根横杆）→ 两根立柱 → 甜筒形镂空招牌（外形和贴图共用一组形状参数，两面都有图案）"""
    import json
    S = json.load(open(os.path.join(LIV, 'icecream_sign.json')))
    out = []
    xs = (-0.2, 0.05)
    rail_z = (roof_z(tree, -0.07, 0.1) or 0.29) + 0.014
    for s in (-1, 1):
        yy = s * 0.1
        out.append((cyl(f'ic_rail{s}', 0.004, 0.3, (-0.075, yy, rail_z), (0, math.pi / 2, 0), material=CHROME(), verts=10), 'mount'))
        for k, x in enumerate((xs[0] - 0.02, xs[1] + 0.02)):
            zr = roof_z(tree, x, yy) or 0.29
            out.append((rbox(f'ic_foot{s}{k}', (0.016, 0.01, rail_z - zr + 0.002), (x, yy, (rail_z + zr) / 2), material=TRIM()), 'mount'))
    for k, x in enumerate(xs):
        out.append((cyl(f'ic_cross{k}', 0.004, 0.21, (x, 0, rail_z + 0.002), (math.pi / 2, 0, 0), material=CHROME(), verts=10), 'mount'))
    # 招牌：宽 0.16，高按贴图比例
    sw = 0.16; sh = sw * S['H'] / S['W']; thick = 0.008
    z_base = rail_z + 0.03
    cx = -0.075
    X = lambda px: cx + (px - S['W'] / 2) / S['W'] * sw
    Z = lambda py: z_base + (S['H'] - py) / S['H'] * sh
    shapes = []
    for (x, y, r, _c) in S['scoops']:
        shapes.append(cyl(f'ic_sg_sc{len(shapes)}', r / S['W'] * sw, thick, (X(x), 0, Z(y)), (math.pi / 2, 0, 0), verts=32 if q.lod == 0 else 16))
    x, y, r = S['cherry']; shapes.append(cyl('ic_sg_ch', r / S['W'] * sw, thick, (X(x), 0, Z(y)), (math.pi / 2, 0, 0), verts=16))
    shapes.append(profile_solid('ic_sg_cone', [(X(px), Z(py)) for px, py in S['cone']], thick, None, bevel=0))
    b = S['banner']
    shapes.append(rbox('ic_sg_ban', (X(b[2]) - X(b[0]), thick, Z(b[1]) - Z(b[3])), ((X(b[0]) + X(b[2])) / 2, 0, (Z(b[1]) + Z(b[3])) / 2)))
    sign = shapes[0]
    for o in shapes[1:]:
        md = sign.modifiers.new('u', 'BOOLEAN'); md.operation = 'UNION'; md.object = o; md.solver = 'EXACT'
    for m in list(sign.modifiers):
        if m.type != 'BOOLEAN': sign.modifiers.remove(m)
    apply_all(sign)
    for o in shapes[1:]: bpy.data.objects.remove(o, do_unlink=True)
    sign.name = 'ic_sign'
    # 先把变换应用掉：合并的起点是旋转过的圆柱，局部坐标的“上下”其实是世界的厚度方向
    for o in bpy.context.selected_objects: o.select_set(False)
    sign.select_set(True); bpy.context.view_layer.objects.active = sign
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # 正反两面贴图（反面 u 镜像，所以从车另一侧看也是正的），侧边白色
    face_m = decal_mat('icecream_sign', os.path.join(LIV, 'icecream_sign.png'))
    edge_m = mat('SignEdge', hexc('#ffffff'), rough=0.45)
    sign.data.materials.clear(); sign.data.materials.append(face_m); sign.data.materials.append(edge_m)
    bm = bmesh.new(); bm.from_mesh(sign.data); uvl = bm.loops.layers.uv.new('UVMap')
    for f in bm.faces:
        if abs(f.normal.y) > 0.7:
            f.material_index = 0
            for loop in f.loops:
                c = loop.vert.co; u = (c.x - cx) / sw + 0.5; v = (c.z - z_base) / sh
                loop[uvl].uv = (u if f.normal.y < 0 else 1 - u, v)
        else:
            f.material_index = 1
            for loop in f.loops: loop[uvl].uv = (0.0, 0.0)
    bm.to_mesh(sign.data); bm.free()
    for p in sign.data.polygons: p.use_smooth = False
    sign['aspect'] = S['W'] / S['H']; sign['width'] = sw
    out.append((sign, 'sign'))
    # 两根立柱：从横杆到招牌底边（招牌最低处是甜筒尖，立柱接在横幅底下）
    zb_ban = Z(b[3])
    for k, dx in enumerate((-0.05, 0.05)):
        out.append((rbox(f'ic_post{k}', (0.006, 0.006, zb_ban - rail_z + 0.004), (cx + dx, 0, (zb_ban + rail_z) / 2), material=CHROME()), 'mount'))
    return out

BUILDERS = {'sedan': sedan, 'taxi': taxi, 'icecream': icecream, 'lowrider': lowrider, 'hotrod': hotrod, 'ambulance': ambulance, 'truck': truck}

# ---------------- 结构自检 ----------------
def world_tree(ob):
    """世界坐标下的 BVH（BVHTree.FromObject 是物体局部坐标，零件有位置偏移时会误判）"""
    dg = bpy.context.evaluated_depsgraph_get()
    bm = bmesh.new(); bm.from_object(ob, dg); bm.transform(ob.matrix_world)
    t = BVHTree.FromBMesh(bm); bm.free()
    return t

def world_center_of_tri(ob, idx):
    dg = bpy.context.evaluated_depsgraph_get()
    bm = bmesh.new(); bm.from_object(ob, dg); bm.transform(ob.matrix_world)
    tris = bm.calc_loop_triangles()
    c = sum((l.vert.co for l in tris[idx]), Vector()) / 3 if idx < len(tris) else Vector()
    bm.free(); return c

def audit(kind, parts):
    """轮胎不能和车身 / 卷边 / 保险杠 / 贴花穿插；所有零件必须挨着别的零件（不能悬空）"""
    trees = {p.name: world_tree(p) for p, _ in parts}
    role = {p.name: r for p, r in parts}
    issues = []
    tires = [p for p, r in parts if r == 'wheel']
    for t in tires:
        for p, r in parts:
            if r not in ('wheel', 'wheelpart', 'liner') and not p.name.startswith(t.name.rsplit('_tire', 1)[0]):
                ov = trees[t.name].overlap(trees[p.name])
                if ov:
                    c = world_center_of_tri(p, ov[0][1])
                    where = f' 位置 x={c.x:.3f} y={c.y:.3f} z={c.z:.3f}'
                    issues.append(f'穿插：{t.name} × {p.name}（{len(ov)} 处）{where}')
    # 悬空：零件每个顶点到其他零件的最近距离的最小值 > 1 mm（游戏里 0.1 mm）就算悬空
    for p, r in parts:
        if r in ('shell', 'wheel', 'wheelpart', 'liner'): continue
        mw = p.matrix_world
        best = 9
        if any(q_ is not p and trees[p.name].overlap(trees[q_.name]) for q_, _ in parts):
            continue
        for q_, r2 in parts:
            if q_ is p: continue
            tr = trees[q_.name]
            for v in list(p.data.vertices)[::max(1, len(p.data.vertices) // 60)]:
                hit = tr.find_nearest(mw @ v.co)
                if hit[0] is not None: best = min(best, hit[3])
            if best < 0.0015: break
        if best >= 0.0015: issues.append(f'悬空：{p.name}（离最近零件 {best * 100:.2f} mm·游戏尺寸）')
    # 文字 / 图案不许被拉伸：每个面上“沿 u 的真实长度 / Δu”与“沿 v 的真实长度 / Δv”之比应等于贴图宽高比
    for p, r in parts:
        if r not in ('decal', 'sign') or 'aspect' not in p: continue
        me = p.data; uvd = me.uv_layers.get('UVMap')
        if not uvd: continue
        ratios = []
        me.calc_loop_triangles()
        for tri in me.loop_triangles:
            if r == 'sign' and abs(tri.normal.y) < 0.7: continue
            ls = list(tri.loops)
            def wv(i): return p.matrix_world @ me.vertices[me.loops[ls[i]].vertex_index].co
            def uv(i): return uvd.data[ls[i]].uv
            e1w, e2w = wv(1) - wv(0), wv(2) - wv(0)
            e1u, e2u = uv(1) - uv(0), uv(2) - uv(0)
            if e1w.cross(e2w).length < 1e-10: continue
            det = e1u.x * e2u.y - e1u.y * e2u.x
            if abs(det) < 1e-9: continue
            # 求世界空间里 ∂P/∂u、∂P/∂v
            dPdu = (e1w * e2u.y - e2w * e1u.y) / det
            dPdv = (e2w * e1u.x - e1w * e2u.x) / det
            if dPdv.length < 1e-9: continue
            ratios.append((dPdu.length / dPdv.length) / p['aspect'])
        if ratios:
            ratios.sort(); worst = max(abs(ratios[0] - 1), abs(ratios[-1] - 1))
            med = ratios[len(ratios) // 2]
            tag = f'{p.name} 拉伸：中位 {med:.3f}，最差偏差 {worst * 100:.1f}%'
            print('    [stretch]', tag)
            if worst > 0.08: issues.append('文字/图案拉伸超过 8%：' + tag)
    print(f'[audit] {kind}: ' + ('通过' if not issues else f'{len(issues)} 个问题'))
    by = {}
    for p, r in parts: by[r] = by.get(r, 0) + sum(len(f.vertices) - 2 for f in p.data.polygons)
    print('   面数分布：' + '  '.join(f'{k} {v}' for k, v in sorted(by.items(), key=lambda x: -x[1])))
    for s in issues: print('   ', s)
    return issues

def tri_count(ob): return sum(len(p.vertices) - 2 for p in ob.data.polygons)

results = {}
for k, fn in BUILDERS.items():
    if WANT != ['all'] and k not in WANT: continue
    objs = []
    for lod in (0, 1):
        parts = fn(Q(lod))
        print('  stage built', k, lod, flush=True)
        if lod == 0: audit(k, parts)
        ob = join([p for p, _ in parts], f'{k}_LOD{lod}')
        print('  stage joined', k, lod, flush=True)
        if lod == 1:
            # 远看版车壳没细分会有棱面：把近看版的光滑法线传过来（面数不变，看起来是平滑的）
            md = ob.modifiers.new('nt', 'DATA_TRANSFER'); md.object = objs[0]
            md.use_loop_data = True; md.data_types_loops = {'CUSTOM_NORMAL'}; md.loop_mapping = 'POLYINTERP_NEAREST'
            apply_all(ob)
        bake_vertex_detail(ob)
        objs.append(ob)
    cleanup_cutters()
    print(f'[tris] {k}: LOD0 {tri_count(objs[0])}  LOD1 {tri_count(objs[1])}')
    # 带贴图的材质在 Unity 里会被自动改名成 “Lit”，按名字重映射就失败了：导出时先关掉贴花材质的节点（贴图由 Unity 导入脚本按清单挂）
    saved = [(nd, nd.image) for m in bpy.data.materials if m.name.startswith('Decal_') and m.node_tree for nd in m.node_tree.nodes if nd.type == 'TEX_IMAGE']
    for nd, _ in saved: nd.image = None          # Blender 5 里 use_nodes 已无效，只能临时摘掉图片
    export_fbx(objs, os.path.join(OUT, f'car_{k}.fbx'))
    for nd, im in saved: nd.image = im
    results[k] = objs

# 材质清单：Unity 导入脚本按它建材质（颜色是 sRGB，和 Blender 里看到的一致）
import json
def _srgb(c): return [round((12.92 * v if v <= 0.0031308 else 1.055 * v ** (1 / 2.4) - 0.055), 4) for v in c[:3]]
mats_out = {}
for m in bpy.data.materials:
    if m.node_tree is None: continue
    b = m.node_tree.nodes.get('Principled BSDF')
    if b is None: continue
    tex = [n.image.filepath for n in m.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image]
    mats_out[m.name] = dict(color=_srgb(b.inputs['Base Color'].default_value), rough=round(b.inputs['Roughness'].default_value, 3),
        metal=round(b.inputs['Metallic'].default_value, 3), coat=round(b.inputs['Coat Weight'].default_value, 3) if 'Coat Weight' in b.inputs else 0,
        emit=_srgb(b.inputs['Emission Color'].default_value), emit_strength=round(b.inputs['Emission Strength'].default_value, 3),
        texture=os.path.basename(tex[0]) if tex else '')
json.dump(dict(items=[dict(name=k, **v) for k, v in mats_out.items()]), open(os.path.join(OUT, 'materials.json'), 'w'), ensure_ascii=False, indent=1)   # 列表格式，Unity JsonUtility 能直接读
print('[materials]', len(mats_out))

if PREVIEW:
    preview_setup(res=(1800, 1000))
    preview_env()
    for m in bpy.data.materials:
        n = m.name
        kind = 'metal' if n in ('Chrome', 'Disc', 'EngineBlock', 'Alu', 'Steel', 'Blower') else 'rubber' if n in ('Rubber', 'Liner') else 'paint' if n.startswith('Paint') else None
        if kind and not n.startswith('Decal'): detail_material(m, kind)
        elif n in ('Trim', 'Plate', 'Counter', 'SignEdge', 'Frame', 'BoxPanel', 'ACUnit', 'PlugWire', 'Filter', 'EngineBay'): detail_material(m, 'plain')
        elif n == 'StripeWhite': detail_material(m, 'paint')
    names = list(results.keys())
    for i, k in enumerate(names):
        results[k][0].location = (0, -i * 0.7, 0); results[k][0].rotation_euler = (0, 0, math.radians(-30))
        results[k][1].location = (0.9, -i * 0.7, 0); results[k][1].rotation_euler = (0, 0, math.radians(-30))
    preview_camera((0.45, -0.7 * (len(names) - 1) / 2, 0.08), 2.6, elev=30, azim=-80, lens=50)
    render(os.path.join(OUT, 'lods.png'))
    for k in names: results[k][1].hide_render = True
    for i, k in enumerate(names):
        results[k][0].location = (i * 0.75, 0, 0); results[k][0].rotation_euler = (0, 0, math.radians(150 if k == 'icecream' else -25))
    preview_camera((0.75 * (len(names) - 1) / 2, 0, 0.1), 2.0, elev=20, azim=-75, lens=50)
    render(os.path.join(OUT, 'side.png'))
    # 轮拱近景（用户指出的问题位置）
    for k in names: results[k][0].hide_render = k != 'sedan'
    results['sedan'][0].location = (0, 0, 0); results['sedan'][0].rotation_euler = (0, 0, 0)
    preview_camera((-0.17, -0.15, 0.06), 0.42, elev=8, azim=-70, lens=60)
    render(os.path.join(OUT, 'arch.png'))
