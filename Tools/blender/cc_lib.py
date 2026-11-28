# 路口指挥官：Blender 程序建模小库（搪胶玩具风：大圆角倒角 + 加权法线 + 按部件拼）
# 约定：Blender Z 向上，车头朝 +X，原点在地面中心。尺寸 = 游戏里的 10 倍（Unity 导入缩放 0.1）。
import bpy, bmesh, math
from mathutils import Vector, Matrix

MATS = {}

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    MATS.clear()

def mat(name, color=(1, 1, 1), rough=0.45, metal=0.0, emit=None, emit_strength=0.0, coat=0.0):
    if name in MATS:
        return MATS[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get('Principled BSDF')
    b.inputs['Base Color'].default_value = (*color, 1)
    b.inputs['Roughness'].default_value = rough
    b.inputs['Metallic'].default_value = metal
    if coat and 'Coat Weight' in b.inputs:
        b.inputs['Coat Weight'].default_value = coat
        b.inputs['Coat Roughness'].default_value = 0.08
    if emit:
        b.inputs['Emission Color'].default_value = (*emit, 1)
        b.inputs['Emission Strength'].default_value = emit_strength
    MATS[name] = m
    return m

def hexc(h):
    h = h.lstrip('#')
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple((x / 12.92) if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)  # sRGB → 线性

def _obj(name, bm, material):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    if material:
        ob.data.materials.append(material)
    return ob

def _finish(ob, bevel, seg, angle=40):
    if bevel > 0:
        md = ob.modifiers.new('bevel', 'BEVEL')
        md.width = bevel; md.segments = seg; md.limit_method = 'ANGLE'
        md.angle_limit = math.radians(angle); md.harden_normals = False
        md.profile = 0.5; md.use_clamp_overlap = False
    wn = ob.modifiers.new('wn', 'WEIGHTED_NORMAL'); wn.keep_sharp = True
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob

def rbox(name, size, loc, bevel=0.0, seg=4, material=None, taper=(1.0, 1.0), shift_top=(0.0, 0.0), rot=None):
    """圆角方块。taper：顶面在 x / y 方向的缩放（做梯形车舱）；shift_top：顶面整体平移。"""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co.x *= size[0]; v.co.y *= size[1]; v.co.z *= size[2]
        if v.co.z > 0:
            v.co.x = v.co.x * taper[0] + shift_top[0]
            v.co.y = v.co.y * taper[1] + shift_top[1]
    ob = _obj(name, bm, material)
    ob.location = loc
    if rot:
        ob.rotation_euler = rot
    return _finish(ob, bevel, seg)

def cyl(name, r, depth, loc, rot=(0, 0, 0), bevel=0.0, seg=4, material=None, verts=32, r_top=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=verts, radius1=r, radius2=r if r_top is None else r_top, depth=depth)
    ob = _obj(name, bm, material)
    ob.location = loc; ob.rotation_euler = rot
    return _finish(ob, bevel, seg, angle=50)

def sphere(name, r, loc, material=None, scale=(1, 1, 1), seg=24, rings=14):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=r)
    ob = _obj(name, bm, material)
    ob.location = loc; ob.scale = scale
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob

def torus(name, R, r, loc, rot=(0, 0, 0), material=None, seg=32, sides=12):
    bm = bmesh.new()
    for i in range(seg):
        a = 2 * math.pi * i / seg
        for j in range(sides):
            b = 2 * math.pi * j / sides
            bm.verts.new(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b)))
    bm.verts.ensure_lookup_table()
    for i in range(seg):
        for j in range(sides):
            a = i * sides + j; b = ((i + 1) % seg) * sides + j
            c = ((i + 1) % seg) * sides + (j + 1) % sides; d = i * sides + (j + 1) % sides
            bm.faces.new((bm.verts[a], bm.verts[b], bm.verts[c], bm.verts[d]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)   # 闭合圆环：统一朝外（Unity 会剔除背面）
    ob = _obj(name, bm, material)
    ob.location = loc; ob.rotation_euler = rot
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob

def cone(name, r, depth, loc, rot=(0, 0, 0), material=None, verts=24):
    return cyl(name, r, depth, loc, rot, 0.0, 1, material, verts, r_top=0.0)

def boolean_diff(ob, cutters):
    for c in cutters:
        md = ob.modifiers.new('cut', 'BOOLEAN'); md.operation = 'DIFFERENCE'; md.object = c; md.solver = 'EXACT'
        # 先倒角、再挖：布尔切出的短边会触发倒角的防重叠限制，把整个车身的圆角压没
        ob.modifiers.move(len(ob.modifiers) - 1, 1)
        c.hide_render = True; c.hide_viewport = True

def apply_all(ob):
    bpy.context.view_layer.objects.active = ob
    for o in bpy.context.selected_objects:
        o.select_set(False)
    ob.select_set(True)
    for md in list(ob.modifiers):
        try:
            bpy.ops.object.modifier_apply(modifier=md.name)
        except Exception as e:
            print('modifier apply fail', ob.name, md.name, e)

def join(objs, name):
    objs = [o for o in objs if o and o.name in bpy.data.objects and not o.hide_render]
    for o in objs:
        apply_all(o)
        # 合并时 Blender 只保留第一个物体的 UV 层：每个零件都要有同名的 UVMap，贴花的 UV 才不会丢
        if 'UVMap' not in o.data.uv_layers:
            for l in list(o.data.uv_layers):
                if l.name != 'UVMap': pass
            o.data.uv_layers.new(name='UVMap')
        # 没有材质（或空槽）的零件，到 Unity 里会显示成洋红色：报出来并补一个
        if len(o.data.materials) == 0 or any(m is None for m in o.data.materials):
            print('[join] 零件缺材质：', o.name)
            if len(o.data.materials) == 0: o.data.materials.append(mat('Trim', hexc('#34303d'), rough=0.6))
            else:
                for i, m in enumerate(o.data.materials):
                    if m is None: o.data.materials[i] = mat('Trim', hexc('#34303d'), rough=0.6)
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return ob

def cleanup_cutters():
    for o in list(bpy.data.objects):
        if o.hide_render:
            bpy.data.objects.remove(o, do_unlink=True)

def export_fbx(objs, path):
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    # 带贴图的材质在 Unity 里会被自动改名成 “Lit”，按名字重映射就失败了：导出时临时摘掉所有贴图（贴图由 Unity 导入脚本按材质清单挂）
    saved = [(nd, nd.image) for m in bpy.data.materials if m.node_tree for nd in m.node_tree.nodes if nd.type == 'TEX_IMAGE' and nd.image]
    for nd, _ in saved: nd.image = None
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_unit_scale=True, use_mesh_modifiers=True,
                             mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False, axis_forward='-Z', axis_up='Y',
                             colors_type='LINEAR')   # 顶点色是 AO / 凸起程度这类数据，按线性原值导出，Unity 着色器直接读
    for nd, im in saved: nd.image = im

# ---------------- 预览渲染 ----------------
def preview_setup(res=(1600, 900), bg=(0.55, 0.47, 0.42)):
    sc = bpy.context.scene
    for eng in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE'):
        try:
            sc.render.engine = eng; break
        except Exception:
            pass
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.film_transparent = False
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (*bg, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.35
    sc.view_settings.view_transform = 'Standard'
    # 地面
    bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=20)
    g = _obj('ground', bm, mat('ground', bg, rough=0.9))
    # 灯光：主光 + 补光 + 轮廓光
    def light(name, kind, loc, energy, size=2.0, color=(1, 0.95, 0.88)):
        L = bpy.data.lights.new(name, kind); L.energy = energy; L.color = color
        if kind == 'AREA':
            L.size = size
        o = bpy.data.objects.new(name, L); bpy.context.collection.objects.link(o); o.location = loc
        o.rotation_euler = (Vector((0, 0, 0)) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        return o
    light('key', 'AREA', (2.5, -3.0, 3.5), 260, 3)
    light('fill', 'AREA', (-3.5, -1.5, 2.0), 70, 4, (0.85, 0.9, 1.0))
    light('rim', 'AREA', (-1.0, 3.5, 2.5), 140, 2.5)

def preview_camera(target, dist, elev=25, azim=-35, lens=60):
    cam = bpy.data.cameras.new('cam'); cam.lens = lens
    o = bpy.data.objects.new('cam', cam); bpy.context.collection.objects.link(o)
    a, e = math.radians(azim), math.radians(elev)
    o.location = Vector(target) + Vector((math.cos(e) * math.cos(a), math.cos(e) * math.sin(a), math.sin(e))) * dist
    o.rotation_euler = (Vector(target) - o.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.camera = o
    return o

def render(path):
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)

def profile_solid(name, pts_xz, width, material=None, bevel=0.02, seg=4, tumble=None, angle=35, bevel2=0.0):
    """侧面轮廓挤出：pts_xz 是按顺序的 (x, z) 轮廓点（逆时针或顺时针都行），沿 y 挤出 width。
    tumble=(z_belt, k)：腰线以上的顶点在 y 方向收窄到 k（车舱内倾）。"""
    bm = bmesh.new()
    h = width / 2
    vf = [bm.verts.new((x, -h, z)) for x, z in pts_xz]
    vb = [bm.verts.new((x, h, z)) for x, z in pts_xz]
    n = len(pts_xz)
    bm.faces.new(vf)
    bm.faces.new(list(reversed(vb)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((vf[i], vf[j], vb[j], vb[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if tumble:
        zb, k = tumble[0], tumble[1]
        top = tumble[2] if len(tumble) > 2 else max(z for _, z in pts_xz)
        for v in bm.verts:
            if v.co.z > zb:
                t = min(1.0, (v.co.z - zb) / max(1e-6, top - zb))
                v.co.y *= 1 - (1 - k) * t
    ob = _obj(name, bm, material)
    _finish(ob, bevel, seg, angle)
    return ob

def add_second_bevel(ob, width=0.006, seg=2, angle=50):
    """布尔挖完之后再给切口边一个小圆角（放在加权法线之前）"""
    md = ob.modifiers.new('bevel2', 'BEVEL'); md.width = width; md.segments = seg
    md.limit_method = 'ANGLE'; md.angle_limit = math.radians(angle); md.use_clamp_overlap = True
    wn = [m for m in ob.modifiers if m.type == 'WEIGHTED_NORMAL']
    if wn:
        ob.modifiers.move(len(ob.modifiers) - 1, list(ob.modifiers).index(wn[0]))

def slope_plate(name, p0, p1, width, thick, material, out=0.004, inset=0.012, bevel=0.008):
    """沿轮廓上一段斜边贴一块板（挡风玻璃 / 后窗）。p0、p1 是 (x, z)，板向轮廓外侧鼓出 out。"""
    dx, dz = p1[0] - p0[0], p1[1] - p0[1]
    L = math.hypot(dx, dz)
    ux, uz = dx / L, dz / L
    nx, nz = uz, -ux  # 法线（指向轮廓外侧时由调用方保证点的顺序）
    a = (p0[0] + ux * inset, p0[1] + uz * inset); b = (p1[0] - ux * inset, p1[1] - uz * inset)
    cx, cz = (a[0] + b[0]) / 2 + nx * out, (a[1] + b[1]) / 2 + nz * out
    ang = math.atan2(dz, dx)
    return rbox(name, (L - 2 * inset, width, thick), (cx, 0, cz), bevel=bevel, seg=3, material=material, rot=(0, -ang, 0))

# ======================= 真实结构用的工具 =======================

def loft_shell(name, rings, materials, face_mat=None, subsurf=2, cap=True):
    """截面放样车壳：rings 是按 x 从后到前排列的截面，每个截面是 [(x, y, z), ...]（点数相同，环绕一圈）。
    face_mat(i_station, j_seg) -> 材质下标（i 是两个截面之间的段号，j 是环上的段号）。
    细分曲面平滑后得到整体车壳；两端用缩小的截面收口。"""
    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in ring] for ring in rings]
    n = len(rings[0])
    for i in range(len(rings) - 1):
        for j in range(n):
            k = (j + 1) % n
            f = bm.faces.new((vr[i][j], vr[i][k], vr[i + 1][k], vr[i + 1][j]))
            f.material_index = face_mat(i, j) if face_mat else 0
    if cap:
        # 端盖不用一整块 n 边形（细分后中心是一个 n 价极点，会出放射状褶皱）：
        # 截面左右对称（第 j 点和第 n-j 点互为镜像），两两连成横条四边形，上下两端各一个三角形
        for ring_v in (vr[0], vr[-1]):
            if n % 2 == 0 and n >= 6:
                h = n // 2
                bm.faces.new((ring_v[n - 1], ring_v[0], ring_v[1]))
                for j in range(1, h - 1):
                    bm.faces.new((ring_v[j], ring_v[j + 1], ring_v[n - j - 1], ring_v[n - j]))
                bm.faces.new((ring_v[h - 1], ring_v[h], ring_v[h + 1]))
            else:
                bm.faces.new(ring_v)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    for m in materials:
        ob.data.materials.append(m)
    for p in ob.data.polygons:
        p.use_smooth = True
    if subsurf:
        md = ob.modifiers.new('sub', 'SUBSURF'); md.levels = subsurf; md.render_levels = subsurf
    return ob

def inset_material(ob, mat_index, thickness=0.004, depth=-0.003):
    """把某个材质的面整体内缩一圈并往里压：玻璃凹进去，外圈留一道窗框。需要先应用细分。"""
    bm = bmesh.new(); bm.from_mesh(ob.data)
    faces = [f for f in bm.faces if f.material_index == mat_index]
    if faces:
        res = bmesh.ops.inset_region(bm, faces=faces, thickness=thickness, depth=depth, use_even_offset=True)
        # inset 产生的边框面换成车身材质，玻璃只留在中间
        for f in res.get('faces', []):
            f.material_index = 0
    bm.to_mesh(ob.data); bm.free()

def groove(name, size, loc, rot=(0, 0, 0)):
    """刻缝用的薄片（布尔用，不渲染）"""
    c = rbox(name, size, loc, rot=rot)
    return c

def sweep(name, path, w, h, material=None, closed=False, bevel=0.0, seg=3, up=(0, 0, 1)):
    """沿路径 path [(x,y,z)...] 扫一个 w×h 的矩形截面（宽 w 沿路径侧向，高 h 沿 up）。做保险杠、饰条、雨刮。"""
    bm = bmesh.new()
    upv = Vector(up)
    pts = [Vector(p) for p in path]
    rings = []
    prev_side = None
    for i, p in enumerate(pts):
        if closed:
            t = (pts[(i + 1) % len(pts)] - pts[(i - 1) % len(pts)]).normalized()
        else:
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        side = t.cross(upv)
        if side.length < 1e-6: side = prev_side or Vector((1, 0, 0))
        side.normalize()
        if prev_side is not None and side.dot(prev_side) < 0: side = -side   # 截面不许翻转（否则倒角会挤出尖刺）
        prev_side = side
        u = side.cross(t).normalized()
        if u.dot(upv) < 0: u = -u
        rings.append([bm.verts.new(p + side * sx * w / 2 + u * sz * h / 2) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    m = len(rings)
    for i in range(m - (0 if closed else 1)):
        a, b = rings[i], rings[(i + 1) % m]
        for j in range(4):
            bm.faces.new((a[j], a[(j + 1) % 4], b[(j + 1) % 4], b[j]))
    if not closed:
        bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = _obj(name, bm, material)
    return _finish(ob, bevel, seg, angle=40)

def lathe_y(name, profile, seg=24, material=None, loc=(0, 0, 0), side=1):
    """绕 y 轴旋转成型（轮胎、轮辋）。profile = [(r, y), ...]，y 朝车外为正（side=-1 时镜像）。"""
    bm = bmesh.new()
    rings = []
    for r, yy in profile:
        ring = []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            ring.append(bm.verts.new((r * math.cos(a), yy * side, r * math.sin(a))))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for j in range(seg):
            k = (j + 1) % seg
            bm.faces.new((rings[i][j], rings[i][k], rings[i + 1][k], rings[i + 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = _obj(name, bm, material)
    ob.location = loc
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob

def fix_shading(ob, angle=38, weighted=True):
    """布尔切过的曲面：按角度标记硬边，再用加权法线（按面积）重算，消掉切口附近的褶皱阴影"""
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for e in bm.edges:
        if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(angle):
            e.smooth = False
    bm.to_mesh(ob.data); bm.free()
    for p in ob.data.polygons:
        p.use_smooth = True
    if weighted:
        wn = ob.modifiers.new('wn', 'WEIGHTED_NORMAL'); wn.keep_sharp = True; wn.mode = 'FACE_AREA'; wn.weight = 50
    apply_all(ob)

# ======================= 质感：顶点色积灰 / 凸边 + 预览材质 =======================
def bake_vertex_detail(ob, dist=0.045, rays=32, skip=('Decal_', 'Seam', 'StripeWhite'), smooth=2):
    """顶点色 'Col'：R = 环境遮蔽（1 = 敞开，凹处变暗：门缝、轮拱、灯座、格栅），G = 凸起程度（0.5 中性，凸边 > 0.5）。
    直接用射线算，不依赖渲染器；Unity 着色器读同一份顶点色。"""
    from mathutils.bvhtree import BVHTree
    import random
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.transform(ob.matrix_world)
    bm.verts.ensure_lookup_table(); bm.normal_update()
    # 遮挡物里去掉贴面层（贴花、缝线、赛车纹离车身只有 1 mm，算进去的话车身在它们下面全被当成凹处，大面上拖出暗斑）
    occ = bm.copy()
    names = [m.name if m else '' for m in me.materials]
    bmesh.ops.delete(occ, geom=[f for f in occ.faces if f.material_index < len(names) and names[f.material_index].startswith(skip)], context='FACES')
    tree = BVHTree.FromBMesh(occ); occ.free()
    rnd = random.Random(7)
    dirs = []
    for k in range(rays):                       # 半球方向（余弦分布）
        u, v = (k + 0.5) / rays, rnd.random()
        r = math.sqrt(u); a = 2 * math.pi * v
        dirs.append((r * math.cos(a), r * math.sin(a), math.sqrt(max(0, 1 - u))))
    ao, cv = [], []
    for v in bm.verts:
        n = v.normal
        if n.length < 1e-6: ao.append(1); cv.append(0.5); continue
        t = n.orthogonal().normalized(); b = n.cross(t)
        o = v.co + n * 0.0006
        occ = 0
        for dx, dy, dz in dirs:
            d = (t * dx + b * dy + n * dz).normalized()
            h = tree.ray_cast(o, d, dist)
            if h[0] is not None: occ += 1 - (h[3] / dist) * 0.6
        ao.append(1 - occ / rays)
        nb = [e.other_vert(v).co - v.co for e in v.link_edges]
        c = sum(n.dot(w.normalized()) for w in nb if w.length > 1e-9) / max(1, len(nb))
        cv.append(min(1, max(0, 0.5 - c * 2.2)))
    # 邻点平滑：射线条数有限，相邻顶点的 AO 会忽明忽暗，大平面上的反光被调制成台阶状
    bm.verts.ensure_lookup_table()
    for _ in range(smooth):
        ao = [0.5 * ao[v.index] + 0.5 * (sum(ao[e.other_vert(v).index] for e in v.link_edges) / max(1, len(v.link_edges))) for v in bm.verts]
    bm.free()
    keep_b = None
    if 'Col' in me.color_attributes:      # 蓝通道留给别的用途（楼房窗户的随机数），烘焙时保留
        old = me.color_attributes['Col']
        keep_b = [old.data[l.index].color[2] for l in me.loops] if old.domain == 'CORNER' else None
    if 'Col' not in me.color_attributes:
        me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    col = me.color_attributes['Col']
    for loop in me.loops:
        i = loop.vertex_index
        col.data[loop.index].color = (ao[i], cv[i], keep_b[loop.index] if keep_b else 0.0, 1.0)

def detail_material(m, kind='paint'):
    """预览材质：顶点色积灰（压暗）+ 凸边提亮（干扫）+ 细颗粒法线 + 粗糙度起伏。kind: paint / metal / rubber / plain"""
    if m is None or not m.use_nodes or m.get('detailed'): return
    nt = m.node_tree; b = nt.nodes.get('Principled BSDF')
    if b is None: return
    m['detailed'] = True
    base_link = [l for l in nt.links if l.to_socket == b.inputs['Base Color']]
    attr = nt.nodes.new('ShaderNodeVertexColor'); attr.layer_name = 'Col'
    sep = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(attr.outputs['Color'], sep.inputs['Color'])
    # 颜色：base × (0.62 + 0.38·AO)，凸边 lerp 向浅色
    if base_link:
        src = base_link[0].from_socket
    else:
        rgb = nt.nodes.new('ShaderNodeRGB'); rgb.outputs[0].default_value = b.inputs['Base Color'].default_value; src = rgb.outputs[0]
    aom = nt.nodes.new('ShaderNodeMath'); aom.operation = 'MULTIPLY_ADD'
    nt.links.new(sep.outputs['Red'], aom.inputs[0]); aom.inputs[1].default_value = 0.38; aom.inputs[2].default_value = 0.62
    mul = nt.nodes.new('ShaderNodeMixRGB'); mul.blend_type = 'MULTIPLY'; mul.inputs['Fac'].default_value = 1
    nt.links.new(src, mul.inputs['Color1']); nt.links.new(aom.outputs[0], mul.inputs['Color2'])
    edge = nt.nodes.new('ShaderNodeMath'); edge.operation = 'MULTIPLY_ADD'
    nt.links.new(sep.outputs['Green'], edge.inputs[0]); edge.inputs[1].default_value = 1.2; edge.inputs[2].default_value = -0.86   # G>0.72 才开始提亮
    edgec = nt.nodes.new('ShaderNodeClamp'); nt.links.new(edge.outputs[0], edgec.inputs[0])
    lift = nt.nodes.new('ShaderNodeMixRGB'); lift.blend_type = 'SCREEN'
    nt.links.new(edgec.outputs[0], lift.inputs['Fac']); nt.links.new(mul.outputs[0], lift.inputs['Color1'])
    lift.inputs['Color2'].default_value = (0.55, 0.53, 0.5, 1)
    nt.links.new(lift.outputs[0], b.inputs['Base Color'])
    # 细颗粒：物体坐标噪声 → 凹凸 + 粗糙度起伏（车漆像搪胶 / 喷漆，不是镜面）
    tc = nt.nodes.new('ShaderNodeTexCoord')
    nz = nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = {'paint': 900, 'metal': 1400, 'rubber': 600, 'plain': 700}[kind]
    nz.inputs['Detail'].default_value = 4
    nt.links.new(tc.outputs['Object'], nz.inputs['Vector'])
    bump = nt.nodes.new('ShaderNodeBump'); bump.inputs['Strength'].default_value = {'paint': 0.12, 'metal': 0.06, 'rubber': 0.35, 'plain': 0.15}[kind]
    bump.inputs['Distance'].default_value = 0.0004
    nt.links.new(nz.outputs['Fac'], bump.inputs['Height']); nt.links.new(bump.outputs['Normal'], b.inputs['Normal'])
    r0 = b.inputs['Roughness'].default_value
    rr = nt.nodes.new('ShaderNodeMapRange'); rr.inputs['To Min'].default_value = r0 - 0.06; rr.inputs['To Max'].default_value = r0 + 0.08
    nt.links.new(nz.outputs['Fac'], rr.inputs['Value'])
    # 凹处更粗糙（积了灰）
    rmix = nt.nodes.new('ShaderNodeMath'); rmix.operation = 'MULTIPLY_ADD'
    inv = nt.nodes.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1; nt.links.new(sep.outputs['Red'], inv.inputs[1])
    nt.links.new(inv.outputs[0], rmix.inputs[0]); rmix.inputs[1].default_value = 0.25; nt.links.new(rr.outputs[0], rmix.inputs[2])
    nt.links.new(rmix.outputs[0], b.inputs['Roughness'])

def preview_env(sc=None):
    """预览用的柔光棚环境：天顶亮、地平线暖、地面暗，让镀铬和车漆有真实的反射变化（不是一整块平色）"""
    sc = sc or bpy.context.scene
    w = sc.world; nt = w.node_tree
    bg = nt.nodes['Background']
    tc = nt.nodes.new('ShaderNodeTexCoord'); sepz = nt.nodes.new('ShaderNodeSeparateXYZ')
    nt.links.new(tc.outputs['Generated'], sepz.inputs['Vector'])
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements[0].position = 0.35; ramp.color_ramp.elements[0].color = (0.16, 0.13, 0.12, 1)
    ramp.color_ramp.elements[1].position = 0.95; ramp.color_ramp.elements[1].color = (1.0, 0.96, 0.9, 1)
    e = ramp.color_ramp.elements.new(0.52); e.color = (0.85, 0.7, 0.55, 1)
    nt.links.new(sepz.outputs['Z'], ramp.inputs['Fac']); nt.links.new(ramp.outputs['Color'], bg.inputs['Color'])
    bg.inputs['Strength'].default_value = 0.8

def tube(name, path, r, material=None, sides=8, closed=False):
    """沿路径扫一根圆管（卷边、撑杆、行李架）"""
    bm = bmesh.new()
    pts = [Vector(p) for p in path]
    rings, prev = [], None
    for i, p in enumerate(pts):
        t = ((pts[(i + 1) % len(pts)] - pts[(i - 1) % len(pts)]) if closed else (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)])).normalized()
        a = t.orthogonal().normalized() if prev is None else (prev - t * prev.dot(t)).normalized()
        prev = a; b = t.cross(a)
        rings.append([bm.verts.new(p + (a * math.cos(2 * math.pi * k / sides) + b * math.sin(2 * math.pi * k / sides)) * r) for k in range(sides)])
    m = len(rings)
    for i in range(m - (0 if closed else 1)):
        A, B = rings[i], rings[(i + 1) % m]
        for k in range(sides):
            bm.faces.new((A[k], A[(k + 1) % sides], B[(k + 1) % sides], B[k]))
    if not closed:
        bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = _obj(name, bm, material)
    for p_ in ob.data.polygons: p_.use_smooth = True
    return ob

def reduce_with_normals(ob, target_tris):
    """高精度车壳 → 自动减面到预算 → 把高精度版的光滑法线传回来（面数不变，反光和高精度版一样顺）"""
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if tris <= target_tris: return ob
    hi = ob.copy(); hi.data = ob.data.copy(); bpy.context.collection.objects.link(hi)
    md = ob.modifiers.new('dec', 'DECIMATE'); md.decimate_type = 'COLLAPSE'; md.ratio = target_tris / tris; md.use_collapse_triangulate = False
    apply_all(ob)
    dt = ob.modifiers.new('nt', 'DATA_TRANSFER'); dt.object = hi
    dt.use_loop_data = True; dt.data_types_loops = {'CUSTOM_NORMAL'}; dt.loop_mapping = 'POLYINTERP_NEAREST'
    apply_all(ob)
    bpy.data.objects.remove(hi, do_unlink=True)
    return ob


def write_materials_json(path, prefixes=None):
    """材质清单（Unity 导入时按它建 ToyPaint 材质）：颜色 sRGB、粗糙度、金属度、清漆、自发光、贴图文件名"""
    import json, os
    def srgb(c): return [round((12.92 * v if v <= 0.0031308 else 1.055 * v ** (1 / 2.4) - 0.055), 4) for v in c[:3]]
    items = []
    for m in bpy.data.materials:
        if m.node_tree is None: continue
        if prefixes and not m.name.startswith(prefixes): continue
        b = m.node_tree.nodes.get('Principled BSDF')
        if b is None: continue
        tex = [n.image.filepath for n in m.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image]
        items.append(dict(name=m.name, color=srgb(b.inputs['Base Color'].default_value), rough=round(b.inputs['Roughness'].default_value, 3),
            metal=round(b.inputs['Metallic'].default_value, 3), coat=round(b.inputs['Coat Weight'].default_value, 3) if 'Coat Weight' in b.inputs else 0,
            emit=srgb(b.inputs['Emission Color'].default_value), emit_strength=round(b.inputs['Emission Strength'].default_value, 3),
            texture=os.path.basename(tex[0]) if tex else ''))
    json.dump(dict(items=items), open(path, 'w'), ensure_ascii=False, indent=1)
    print('[materials]', len(items), path)
