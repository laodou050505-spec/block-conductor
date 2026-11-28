// 按关卡路网搭出桌上的城市（原型 src/render/city.js 的布局逻辑，换成真实模型）：
//   底板（紫色侧面 + 柏油顶面）→ 人行道（非马路的格子铺高 1.8 mm 的方砖，带路缘）→ 标线（黄色中心虚线、白色停车线、斑马线、喷漆箭头）
//   → 楼房（在空地块里按 8×8 / 8×6 / 6×8 / 6×6 / 5×5 cm 塞，前排矮、中排 2 层、后排 3–5 层；正面朝玩家；墙面逐栋染色）
//   → 篮球场（前排挑一块 8×8）→ 红绿灯（每个路口离玩家近的右侧街角）→ 路灯 / 消防栓 / 音箱 / 油漆桶。
// 坐标：规则平面 (x, z)（z 朝玩家）→ 城市根节点局部 (x, y, -z)。单位：米（游戏尺寸）。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace CrossingChief
{
    public class CityView : MonoBehaviour
    {
        public class LightHead { public string node; public Dictionary<string, List<Renderer>> lamps = new Dictionary<string, List<Renderer>>(); public List<Renderer> ring = new List<Renderer>(); public Transform root; }
        public class Arrow { public string node, arm; public Renderer r; }
        public Dictionary<string, LightHead> lights = new Dictionary<string, LightHead>();   // 路口 id → 灯头；lamps 的 key = "<arm>_<R|Y|G>"
        public List<Arrow> arrows = new List<Arrow>();
        public List<Renderer> globes = new List<Renderer>();
        public List<Renderer> buildings = new List<Renderer>();
        public float boardW, boardD;
    }

    public static class CityBuilder
    {
        public const float Y0 = 0.014f;          // 底板（柏油面）高度
        public const float Curb = 0.0018f;       // 人行道比路面高
        public const float LightScale = 1.5f;    // 红绿灯放大倍数
        public const float Walk = 0.032f;
        public static readonly Vector3 PlayerEyeLocal = new Vector3(0, 0.8f, -0.55f);    // 玩家眼睛在城市里的大概位置（桌前、站着）        // 人行道宽（路沿到楼）
        public const float TreeScale = 0.7f;     // 行道树缩放：树冠半径 1.2 cm、树冠底 3 cm 高（在店铺雨棚以上），离路沿 1.35 cm 种 → 不伸到路面
        static Vector3 L(float x, float z, float y = 0) => new Vector3(x, y, -z);

        struct Rect { public float x0, x1, z0, z1; }

        // 掉帧巡检用（11-27）：Profile = true 时记录每段耗时
        public static bool Profile; public static readonly System.Text.StringBuilder ProfLog = new System.Text.StringBuilder();
        static readonly System.Diagnostics.Stopwatch profSw = new System.Diagnostics.Stopwatch();
        static readonly System.Diagnostics.Stopwatch profSub = new System.Diagnostics.Stopwatch();
        static void Prof(string label) { if (!Profile) return; ProfLog.Append(label).Append(' ').Append(profSw.Elapsed.TotalMilliseconds.ToString("0")).Append(" ms；"); profSw.Restart(); }

        /// 分帧搭城市（11-27 掉帧巡检：第 12 关一次搭完要 140–170 ms，头显上约半秒，画面会冻住）。
        /// 每帧调 Step()：最多干 budgetMs 毫秒就停，下一帧接着干；地块规划（纯数学）放到后台线程。
        /// 搭的过程中城市根节点是隐藏的，搭完才显示（然后 CityGrow 让它一栋栋长出来）。
        public class BuildJob
        {
            public CityView view; public bool Done; public readonly bool async; public float budgetMs = 4f;
            internal IEnumerator<int> steps; readonly System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();
            public int frames;                                         // 用了几帧（自查用）
            public BuildJob(bool async) { this.async = async; }
            /// 返回 true = 搭完了
            public bool Step()
            {
                if (Done) return true;
                frames++; sw.Restart();
                while (true)
                {
                    if (!steps.MoveNext()) { Done = true; return true; }
                    if (!async) continue;
                    if (steps.Current == 1 || sw.Elapsed.TotalMilliseconds > budgetMs) return false;   // 1 = 在等后台线程
                }
            }
        }

        public static BuildJob Start(Transform parent, Net net, CityKit kit, int seed, bool async)
        {
            var job = new BuildJob(async);
            job.steps = Steps(job, parent, net, kit, seed);
            return job;
        }

        /// 一次搭完（编辑器工具 / 预览用）
        public static CityView Build(Transform parent, Net net, CityKit kit, int seed = 1)
        {
            var job = Start(parent, net, kit, seed, false); job.Step(); job.view.gameObject.SetActive(true); return job.view;
        }

        static IEnumerator<int> Steps(BuildJob job, Transform parent, Net net, CityKit kit, int seed)
        {
            if (Profile) { ProfLog.Clear(); profSw.Restart(); }
            var root = new GameObject("City").transform; root.SetParent(parent, false);
            root.gameObject.SetActive(false);                      // 搭完再显示
            var view = root.gameObject.AddComponent<CityView>(); job.view = view;
            float bx = net.bx, bz = net.bz, h = Geo.Half;
            float W = bx * 2 + 0.06f, D = bz * 2 + 0.06f;
            view.boardW = W; view.boardD = D;

            // ---------- 底板 ----------
            var ground = new GameObject("Ground").transform; ground.SetParent(root, false);
            Box(ground, "Board", L(0, 0, Y0 / 2), new Vector3(W, Y0, D), kit.boardSide, 0.05f);
            Box(ground, "BoardTrim", L(0, 0, Y0 * 0.25f), new Vector3(W + 0.004f, 0.004f, D + 0.004f), kit.boardTrim, 0.05f);
            Quad(ground, "Asphalt", L(0, 0, Y0 + 0.0001f), W, D, 0, kit.asphalt, 0.12f);
            // 底板侧面：一圈字母涂鸦 + 标记（玩家正对着的前沿最显眼）
            {
                var gp = new GraffitiPainter(ground, kit, new System.Random(seed * 7 + 3), false);     // 底板不回弹
                if (gp.Ready)
                {
                    float gy = 0.004f + (Y0 - 0.004f) / 2, gh = Y0 - 0.0055f;
                    var pool = gp.letters.Concat(gp.tags).Concat(gp.chars).ToList();
                    void Edge(Vector3 c, Vector3 n, float len) => gp.Strip(pool, ground.TransformPoint(c + n * 0.00005f), ground.TransformDirection(n), Vector3.up, len, gh, 0.8f, 1f, 6, 0.1f, 0.9f);
                    Edge(new Vector3(0, gy, -D / 2), Vector3.back, W - 0.01f);
                    Edge(new Vector3(-W / 2, gy, 0), Vector3.left, D - 0.01f);
                    Edge(new Vector3(W / 2, gy, 0), Vector3.right, D - 0.01f);
                    gp.Flush();
                }
            }

            Prof("底板"); yield return 0;
            // ---------- 马路矩形 ----------
            var roads = new List<Rect>();
            var done = new HashSet<string>();
            void AddRoad(float x0, float z0, float x1, float z1) => roads.Add(new Rect { x0 = Math.Min(x0, x1), x1 = Math.Max(x0, x1), z0 = Math.Min(z0, z1), z1 = Math.Max(z0, z1) });
            var marks = new GameObject("Markings").transform; marks.SetParent(root, false);
            foreach (var n in net.nodes.Values)
            {
                AddRoad(n.x - h, n.z - h, n.x + h, n.z + h);
                foreach (var a in n.armList)
                {
                    var v = n.arms[a];
                    string key = v == "edge" ? n.id + a : string.Join("-", new[] { n.id, v }.OrderBy(s => s, StringComparer.Ordinal));
                    if (!done.Add(key)) continue;
                    var (dx, dz) = Dir.V(a);
                    (float x, float z) far;
                    if (v == "edge") far = dx != 0 ? (dx * W / 2, n.z) : (n.x, dz * D / 2);
                    else { var m = net.nodes[v]; far = (m.x - dx * h, m.z - dz * h); }
                    var near = (x: n.x + dx * h, z: n.z + dz * h);
                    if (dx != 0) AddRoad(near.x, n.z - h, far.x, n.z + h); else AddRoad(n.x - h, near.z, n.x + h, far.z);
                    CenterLine(marks, kit, near, far, dx != 0, v == "edge");
                }
            }
            bool IsRoad(float x0, float z0, float x1, float z1, float pad) => roads.Any(r => x1 > r.x0 - pad && x0 < r.x1 + pad && z1 > r.z0 - pad && z0 < r.z1 + pad);

            Prof("马路"); yield return 0;
            // ---------- 人行道：非马路的格子 ----------
            var xs = new SortedSet<float> { -W / 2, W / 2 }; var zs = new SortedSet<float> { -D / 2, D / 2 };
            foreach (var r in roads) { xs.Add(Mathf.Clamp(r.x0, -W / 2, W / 2)); xs.Add(Mathf.Clamp(r.x1, -W / 2, W / 2)); zs.Add(Mathf.Clamp(r.z0, -D / 2, D / 2)); zs.Add(Mathf.Clamp(r.z1, -D / 2, D / 2)); }
            var xa = xs.ToList(); var za = zs.ToList();
            for (int i = 0; i + 1 < xa.Count; i++)
                for (int j = 0; j + 1 < za.Count; j++)
                {
                    float x0 = xa[i], x1 = xa[i + 1], z0 = za[j], z1 = za[j + 1];
                    if (x1 - x0 < 0.002f || z1 - z0 < 0.002f) continue;
                    float cx = (x0 + x1) / 2, cz = (z0 + z1) / 2;
                    if (roads.Any(r => cx > r.x0 && cx < r.x1 && cz > r.z0 && cz < r.z1)) continue;
                    Box(ground, $"Walk{i}_{j}", L(cx, cz, Y0 + Curb / 2), new Vector3(x1 - x0, Curb, z1 - z0), kit.sidewalk, 0.04f);
                }

            Prof("人行道"); yield return 0;
            // ---------- 停车线 / 斑马线 / 喷漆箭头 ----------
            foreach (var p in net.pieces.Values)
            {
                if (p.kind != "road" || p.toNode == null) continue;
                var end = p.pts[p.pts.Count - 1]; var st = p.pts[0];
                float hx = Math.Sign(end.x - st.x), hz = Math.Sign(end.z - st.z);
                Quad(marks, "Stop", L(end.x - hx * 0.003f, end.z - hz * 0.003f, Y0 + 0.0004f), hx != 0 ? 0.006f : 0.05f, hx != 0 ? 0.05f : 0.006f, 0, kit.lineWhite, 0);
                var ar = Quad(marks, $"Arrow_{p.toNode}_{p.toArm}", L(end.x - hx * 0.075f, end.z - hz * 0.075f, Y0 + 0.0005f)   /* 箭尖离斑马线 1.8 cm */, 0.03f, 0.06f, Mathf.Atan2(hx, -hz) * Mathf.Rad2Deg, kit.arrow, 0);
                view.arrows.Add(new CityView.Arrow { node = p.toNode, arm = p.toArm, r = ar });
                var n = net.nodes[p.toNode]; var (dx, dz) = Dir.V(p.toArm);
                // 斑马线：沿车道方向的长条（2.2 cm），横跨整条路排 5 条；画在路口方框内侧边上
                // （车停在方框边 = 停车线后面，不会压在斑马线上；停车线和斑马线不再叠成梳子形）
                float c = h - 0.014f;
                foreach (float k in new[] { -0.024f, -0.008f, 0.008f, 0.024f })      // 4 条，横向最远到 ±2.85 cm，四个方向的斑马线在路口四角不重叠
                    Quad(marks, "Zebra", L(n.x + dx * c + (dx != 0 ? 0 : k), n.z + dz * c + (dz != 0 ? 0 : k), Y0 + 0.0003f), dx != 0 ? 0.022f : 0.009f, dx != 0 ? 0.009f : 0.022f, 0, kit.lineWhite, 0);
            }

            Prof("标线"); yield return 0;
            // ---------- 楼房 ----------
            var rnd = new System.Random(seed);
            var bld = new GameObject("Buildings").transform; bld.SetParent(root, false);
            var placed = new List<Rect>();
            float pad = Walk, gap = 0.008f;                  // 楼退到人行道后面
            bool Free(float x0, float z0, float x1, float z1) => !IsRoad(x0, z0, x1, z1, pad) && x0 > -bx && x1 < bx && z0 > -bz && z1 < bz
                && !placed.Any(r => x1 > r.x0 - gap && x0 < r.x1 + gap && z1 > r.z0 - gap && z0 < r.z1 + gap);
            var sizes = new[] { (0.08f, 0.08f), (0.08f, 0.06f), (0.06f, 0.08f), (0.06f, 0.06f), (0.05f, 0.05f) };
            // 先只规划地块（不建楼）：试 8 种排法（不同的尺寸优先顺序 + 随机），挑楼盖得最满的一种。
            // 贪心扫描时先占了 8×8，常常会挤掉本来放得下的两块 6×6（第 12 关的小街区尤其明显）
            // 11-27 掉帧巡检：原来这一段在第 12 关要 2.1 秒（约 3.8 万格 × 5 种尺寸 × 每次 LINQ 查全部路和地块 × 8 种排法，每格还新建排序数组）。
            // 改成：路的覆盖先算好；地块放下就把它（外扩 gap）盖住的格子标记上；“起点格子已经被盖住”的格子任何尺寸都放不下，直接跳过。
            // 结果和原来逐格完全一致（随机排序那几种排法，跳过的格子也照样取 5 个随机数，保证随机序列不变）。
            int NX = 0; while (-bx + NX * 0.005f < bx) NX++;
            int NZ = 0; while (-bz + NZ * 0.005f < bz) NZ++;
            bool RoadL(float x0, float z0, float x1, float z1, float pd)
            {
                foreach (var r in roads) if (x1 > r.x0 - pd && x0 < r.x1 + pd && z1 > r.z0 - pd && z0 < r.z1 + pd) return true;
                return false;
            }
            bool[] roadCorner = null;
            void Corners() { roadCorner = new bool[NX * NZ]; for (int zi = 0; zi < NZ; zi++) for (int xi = 0; xi < NX; xi++) { float x = -bx + xi * 0.005f, z = -bz + zi * 0.005f; roadCorner[zi * NX + xi] = RoadL(x, z, x, z, pad); } }
            var order1 = sizes.Skip(3).Concat(sizes.Take(3)).ToArray();
            List<Rect> Plan(System.Random pr, int mode)
            {
                var lots = new List<Rect>();
                var covered = (bool[])roadCorner.Clone();
                var keys = new int[5]; var shuffled = new (float, float)[5];
                bool FreeP(float x0, float z0, float x1, float z1)
                {
                    if (!(x0 > -bx && x1 < bx && z0 > -bz && z1 < bz)) return false;
                    if (RoadL(x0, z0, x1, z1, pad)) return false;
                    foreach (var r in lots) if (x1 > r.x0 - gap && x0 < r.x1 + gap && z1 > r.z0 - gap && z0 < r.z1 + gap) return false;
                    return true;
                }
                for (int zi = 0; -bz + zi * 0.005f < bz; zi++)          // 整数步进（5 mm 一格）：浮点累加会让“刚好放得下”的地块对不上
                    for (int xi = 0; -bx + xi * 0.005f < bx; xi++)
                    {
                        float z = -bz + zi * 0.005f, x = -bx + xi * 0.005f;
                        (float, float)[] order;
                        if (mode == 0) order = sizes;
                        else if (mode == 1) order = order1;
                        else
                        {
                            // 等价于 sizes.OrderBy(_ => pr.Next())：先按原顺序取 5 个随机数，再稳定排序
                            for (int k = 0; k < 5; k++) { keys[k] = pr.Next(); shuffled[k] = sizes[k]; }
                            for (int a = 1; a < 5; a++) { var kv = keys[a]; var sv = shuffled[a]; int b = a - 1; while (b >= 0 && keys[b] > kv) { keys[b + 1] = keys[b]; shuffled[b + 1] = shuffled[b]; b--; } keys[b + 1] = kv; shuffled[b + 1] = sv; }
                            order = shuffled;
                        }
                        if (covered[zi * NX + xi]) continue;                  // 起点格子已被路 / 地块盖住：任何尺寸都放不下
                        foreach (var sz in order)
                            if (FreeP(x, z, x + sz.Item1, z + sz.Item2))
                            {
                                var lot = new Rect { x0 = x, z0 = z, x1 = x + sz.Item1, z1 = z + sz.Item2 }; lots.Add(lot);
                                // 标记这块地（外扩 gap）盖住的起点格子
                                for (int cz = 0; cz < NZ; cz++)
                                {
                                    float pz = -bz + cz * 0.005f; if (!(pz > lot.z0 - gap && pz < lot.z1 + gap)) continue;
                                    for (int cx = 0; cx < NX; cx++) { float px = -bx + cx * 0.005f; if (px > lot.x0 - gap && px < lot.x1 + gap) covered[cz * NX + cx] = true; }
                                }
                                break;
                            }
                    }
                return lots;
            }
            List<Rect> PlanAll() { Corners(); return Enumerable.Range(0, 8).Select(k => Plan(new System.Random(seed * 31 + k), k)).OrderByDescending(ls => ls.Sum(r => (r.x1 - r.x0) * (r.z1 - r.z0))).First(); }
            List<Rect> bestLots;
            if (job.async)
            {
                // 纯数学（只读 roads / 尺寸表），放后台线程算，主线程照常出帧
                var task = System.Threading.Tasks.Task.Run(PlanAll);
                while (!task.IsCompleted) yield return 1;
                bestLots = task.Result;
            }
            else bestLots = PlanAll();
            Prof("楼·规划地块"); yield return 0;
            int idx = 0; bool courtDone = false; string prevKey = null;
            var built = new List<(Rect r, float top)>();          // 盖了楼的地块 + 屋顶（檐口）高度
            var plazas = new List<(float x, float z, float w, float d)>();
            foreach (var lot in bestLots)
                {
                    yield return 0;
                    float x = lot.x0, z = lot.z0, w0 = lot.x1 - lot.x0, d0 = lot.z1 - lot.z0;
                    placed.Add(lot);
                    float cx = x + w0 / 2, cz = z + d0 / 2;
                    bool rowFront = cz > bz * 0.35f, rowBack = cz < -bz * 0.35f;
                    idx++;
                    if (rowFront && !courtDone && Math.Abs(cx) > 0.15f && w0 >= 0.08f && d0 >= 0.08f) { Court(root, kit, cx, cz, 0.085f); courtDone = true; continue; }
                    // 留空地（小广场），不是每块地都盖楼
                    // 街区内部（离马路 > 12 cm）：一半以上留成广场，盖楼也矮一层 → 楼沿街排一圈，街区里面透气
                    float dRoad = roads.Min(r => Mathf.Max(Mathf.Max(r.x0 - (x + w0), x - r.x1), Mathf.Max(r.z0 - (z + d0), z - r.z1)));
                    bool inner = dRoad > 0.12f;
                    if (rnd.NextDouble() < (inner ? 0.45 : 0.08)) { plazas.Add((cx, cz, w0, d0)); continue; }
                    int floors = rowFront ? 1 + (rnd.NextDouble() < 0.4 ? 1 : 0) : rowBack ? 3 + rnd.Next(3) : 2;   // 中间排最多 2 层：再高会挡住后面那条路上的车（玩家从前方斜上看）
                    if (inner) floors = Math.Max(1, floors - 1);
                    string key = $"b{Math.Round(w0 * 100)}{Math.Round(d0 * 100)}{floors}";      // 占地 8×6 cm、3 层 → b863
                    if (key == prevKey) { floors = floors < 5 && !rowFront ? floors + 1 : Math.Max(1, floors - 1); key = $"b{Math.Round(w0 * 100)}{Math.Round(d0 * 100)}{floors}"; }
                    prevKey = key;
                    var pf = kit.Building(key);
                    if (pf == null) { Debug.LogWarning("城市：缺楼 " + key); continue; }
                    var go = Inst(pf, bld, L(cx, cz, Y0 + Curb), 180f, key);
                    Tint(go, rnd, kit);
                    if (Profile) profSub.Start();
                    Graffiti.PaintBuilding(go, kit, rnd, root.TransformDirection(Vector3.forward), root.TransformPoint(PlayerEyeLocal));
                    if (Profile) profSub.Stop();
                    // 屋顶：防水层换色 + 矮楼（1–2 层，玩家看得最清楚的屋顶）在空屋顶上摆天台小场景。用单独的随机数，不打乱上面的城市布局
                    var rr = new System.Random(seed * 7919 + idx * 104729);
                    RoofTint(go, rr);
                    if (floors <= 2) RoofScene(go, kit, rr, root);
                    view.buildings.AddRange(go.GetComponentsInChildren<Renderer>(true));
                    built.Add((new Rect { x0 = x + 0.002f, z0 = z + 0.002f, x1 = x + w0 - 0.002f, z1 = z + d0 - 0.002f }, Y0 + Curb + (0.032f + (floors - 1) * 0.028f)));
                }

            if (Profile) { ProfLog.Append("（其中涂鸦 ").Append(profSub.Elapsed.TotalMilliseconds.ToString("0")).Append(" ms）"); profSub.Reset(); }
            Prof("楼房"); yield return 0;
            // ---------- 红绿灯 ----------
            var lightSpots = new List<(float x, float z)>(); var lampSpots = new List<(float x, float z)>();
            var furn = new GameObject("Street").transform; furn.SetParent(root, false);
            foreach (var n in net.nodes.Values)
            {
                if (!n.light) continue;
                yield return 0;
                var pf = kit.Prop("trafficlight"); if (pf == null) break;
                float cx = n.x + h + 0.011f, cz = n.z + h + 0.011f;     // 离玩家近的右侧街角，贴着路沿
                lightSpots.Add((cx, cz));
                var go = Inst(pf, furn, L(cx, cz, Y0 + Curb), 0, "Light_" + n.id);
                go.transform.localScale = Vector3.one * LightScale;     // 玩家要捏它：比真实比例大，机头约 2 cm 宽
                var head = new CityView.LightHead { node = n.id, root = go.transform };
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name.StartsWith("ring")) { head.ring.Add(r); continue; }
                    if (!r.name.StartsWith("lamp_")) continue;
                    // 灯面朝哪个方向 = 哪个入口的车看它
                    var mf = r.GetComponent<MeshFilter>(); var b = mf && mf.sharedMesh ? r.transform.TransformPoint(mf.sharedMesh.bounds.center) : r.transform.position; var o = go.transform.position;   // 与 r.bounds.center 相同，但城市搭的时候是隐藏的
                    var d = root.InverseTransformDirection(b - o); d.y = 0;
                    string arm = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? (d.x > 0 ? "E" : "W") : (d.z > 0 ? "N" : "S");
                    string col = r.name.Split('_')[2].Substring(0, 1);
                    string k = arm + "_" + col;
                    if (!head.lamps.TryGetValue(k, out var lst)) head.lamps[k] = lst = new List<Renderer>();
                    lst.Add(r);
                }
                view.lights[n.id] = head;
            }

            Prof("红绿灯"); yield return 0;
            // ---------- 街具带：沿每段马路两侧的人行道，按真实街道摆（11-24 用户：街道两旁不能只有房子；不许穿模） ----------
            // 每一侧人行道是一条带，街具在带上按“沿街区间”一个挨一个排，区间互不重叠 → 同一侧不会互相穿插；
            // 带宽 = Walk，楼退在带后面（Free 的 pad），树冠 / 伞面 / 站亭顶都算进区间和离路沿的深度里，不碰楼的雨棚、不伸到路面上。
            int li = 0;
            foreach (var road in roads)
            {
                yield return 0;
                bool alongX = road.x1 - road.x0 > road.z1 - road.z0 + 0.001f;
                float span = alongX ? road.z1 - road.z0 : road.x1 - road.x0;
                float len = alongX ? road.x1 - road.x0 : road.z1 - road.z0;
                if (len - span < 0.01f) continue;                                   // 路口方框
                foreach (int side in new[] { -1, 1 })
                {
                    // 路沿线和“朝马路”的方向（规则平面）
                    float curb = alongX ? (side < 0 ? road.z0 : road.z1) : (side < 0 ? road.x0 : road.x1);
                    float tx = alongX ? 0 : -side, tz = alongX ? -side : 0;           // 从人行道指向马路
                    float s0 = alongX ? road.x0 : road.z0, s1 = alongX ? road.x1 : road.z1;
                    (float x, float z) At(float s, float d) => alongX ? (s, curb - tz * d) : (curb - tx * d, s);
                    // 这一侧在底板内、且不是另一条马路
                    var probe = At((s0 + s1) / 2, Walk / 2);
                    if (Math.Abs(probe.x) > W / 2 - 0.005f || Math.Abs(probe.z) > D / 2 - 0.005f) continue;
                    if (IsRoad(probe.x - 0.003f, probe.z - 0.003f, probe.x + 0.003f, probe.z + 0.003f, 0)) continue;
                    // 两头：挨着路口的一头留 2.6 cm（转角 = 红绿灯 / 路灯），挨着底板边的一头留 1 cm
                    bool endA = net.nodes.Values.Any(n => alongX ? Math.Abs(n.x + h - s0) < 0.002f : Math.Abs(n.z + h - s0) < 0.002f);
                    bool endB = net.nodes.Values.Any(n => alongX ? Math.Abs(n.x - h - s1) < 0.002f : Math.Abs(n.z - h - s1) < 0.002f);
                    float a0 = s0 + (endA ? 0.026f : 0.01f), a1 = s1 - (endB ? 0.026f : 0.01f);
                    float yawRoad = Mathf.Atan2(tx, -tz) * Mathf.Rad2Deg;              // 让模型正面（导入后 +Z）朝马路；规则 z 轴到局部是 -z
                    // 转角路灯：挨着路口的两头各一根（不在红绿灯那个角）
                    foreach (var (sEnd, isEnd) in new[] { (s0 + 0.012f, endA), (s1 - 0.012f, endB) })
                    {
                        if (!isEnd) continue;
                        var p = At(sEnd, 0.006f);
                        if (lightSpots.Any(q => Math.Abs(q.x - p.x) < 0.03f && Math.Abs(q.z - p.z) < 0.03f)) continue;
                        if (lampSpots.Any(q => Math.Abs(q.x - p.x) < 0.02f && Math.Abs(q.z - p.z) < 0.02f)) continue;
                        lampSpots.Add(p);
                        Lamp(furn, kit, view, p, yawRoad + 90, li++);                  // 灯臂（导入后在局部 -X）转到朝马路
                    }
                    // 中间：按街道节奏排一串
                    float x = a0 + (float)rnd.NextDouble() * 0.012f;
                    int guard = 0, sinceTree = 9;
                    while (guard++ < 60)
                    {
                        var it = PickFurniture(rnd, sinceTree, a1 - x);
                        if (it == null) break;
                        if (x + it.len > a1) { if (it.len > 0.02f) continue; break; }
                        if (it.key == "tree") sinceTree = 0; else sinceTree++;
                        var c = At(x + it.len / 2, it.depth);
                        var pf = kit.Prop(it.key);
                        if (pf != null)
                        {
                            var go = Inst(pf, furn, L(c.x, c.z, Y0 + Curb), yawRoad + it.yaw + (it.jitter ? (float)(rnd.NextDouble() * 30 - 15) : 0), it.key);
                            if (it.scale != 1) go.transform.localScale = Vector3.one * it.scale;
                            if (it.key == "streetlamp") Lamp(furn, kit, view, c, yawRoad + 90, li++, go);
                        }
                        // 井盖 / 雨水口：画在旁边的路面上
                        if (rnd.NextDouble() < 0.05 && kit.Prop("manhole") != null) { var m = At(x + it.len / 2, -0.03f - (float)rnd.NextDouble() * 0.03f); Inst(kit.Prop("manhole"), furn, L(m.x, m.z, Y0), (float)rnd.NextDouble() * 360, "manhole"); }
                        else if (rnd.NextDouble() < 0.08 && kit.Prop("drain") != null) { var m = At(x + it.len / 2, -0.004f); Inst(kit.Prop("drain"), furn, L(m.x, m.z, Y0), yawRoad, "drain"); }
                        x += it.len + 0.008f + (float)rnd.NextDouble() * 0.022f;       // 留出空档，人行道不要塞满
                    }
                }
            }
            Prof("街具带"); yield return 0;
            // ---------- 小广场：长椅 + 树 + 花箱 + 街头物件（音箱堆 / 油漆桶 / 路锥 / 餐车），按圆形占地不重叠 ----------
            var clusters = new[] { new[] { "bench", "tree", "planter", "boombox" }, new[] { "foodcart", "bench", "trashcan" }, new[] { "boombox", "paintcan", "paintcan", "tree" }, new[] { "cone", "cone", "bollard", "paintcan" }, new[] { "tree", "bench", "bikerack" } };
            var radius = new Dictionary<string, float> { ["bench"] = 0.013f, ["tree"] = 0.0135f, ["planter"] = 0.007f, ["boombox"] = 0.012f, ["foodcart"] = 0.013f, ["trashcan"] = 0.006f, ["paintcan"] = 0.004f, ["cone"] = 0.0045f, ["bollard"] = 0.003f, ["bikerack"] = 0.011f };
            foreach (var (pcx, pcz, w0, d0) in plazas)
            {
                yield return 0;
                var set = clusters[rnd.Next(clusters.Length)];
                var occ = new List<(float x, float z, float r)>();
                foreach (var k in set)
                {
                    var pf = kit.Prop(k); if (pf == null) continue;
                    float r = radius.TryGetValue(k, out var rr) ? rr : 0.008f;
                    for (int tries = 0; tries < 12; tries++)
                    {
                        float ox = ((float)rnd.NextDouble() - 0.5f) * Math.Max(0, w0 - 2 * r - 0.006f), oz = ((float)rnd.NextDouble() - 0.5f) * Math.Max(0, d0 - 2 * r - 0.006f);
                        if (occ.Any(o => (o.x - ox) * (o.x - ox) + (o.z - oz) * (o.z - oz) < (o.r + r + 0.002f) * (o.r + r + 0.002f))) continue;
                        occ.Add((ox, oz, r));
                        var go = Inst(pf, furn, L(pcx + ox, pcz + oz, Y0 + Curb), (float)rnd.NextDouble() * 360, k);
                        if (k == "tree") go.transform.localScale = Vector3.one * TreeScale;
                        break;
                    }
                }
            }
            Prof("小广场"); yield return 0;
            // ---------- 街心小公园：人行道带以外、没盖楼也没当广场的空地，种树、放长椅 / 花箱 / 自行车架 ----------
            {
                var parkPool = new[] { ("tree", 0.0135f, 4f), ("bench", 0.013f, 1.5f), ("planter", 0.007f, 1f), ("bikerack", 0.011f, 0.6f), ("trashcan", 0.006f, 0.6f) };
                var occ = new List<(float x, float z, float r)>();
                for (float pz = -bz + 0.01f; pz < bz - 0.01f; pz += 0.022f)
                {
                    yield return 0;
                    for (float px = -bx + 0.01f; px < bx - 0.01f; px += 0.022f)
                    {
                        float jx = px + ((float)rnd.NextDouble() - 0.5f) * 0.01f, jz = pz + ((float)rnd.NextDouble() - 0.5f) * 0.01f;
                        float tot = parkPool.Sum(q => q.Item3), pick = (float)rnd.NextDouble() * tot; var it = parkPool[0];
                        foreach (var q in parkPool) { if ((pick -= q.Item3) <= 0) { it = q; break; } }
                        float r = it.Item2;
                        if (IsRoad(jx - r, jz - r, jx + r, jz + r, Walk)) continue;                         // 人行道街具带以外
                        if (Math.Abs(jx) > W / 2 - r - 0.006f || Math.Abs(jz) > D / 2 - r - 0.006f) continue;
                        if (placed.Any(q => jx + r > q.x0 - 0.004f && jx - r < q.x1 + 0.004f && jz + r > q.z0 - 0.004f && jz - r < q.z1 + 0.004f)) continue;
                        if (occ.Any(o => (o.x - jx) * (o.x - jx) + (o.z - jz) * (o.z - jz) < (o.r + r + 0.003f) * (o.r + r + 0.003f))) continue;
                        var pf = kit.Prop(it.Item1); if (pf == null) continue;
                        occ.Add((jx, jz, r));
                        var go = Inst(pf, furn, L(jx, jz, Y0 + Curb), (float)rnd.NextDouble() * 360, "park_" + it.Item1);
                        if (it.Item1 == "tree") go.transform.localScale = Vector3.one * TreeScale;
                    }
                }
            }
            Prof("小公园"); yield return 0;
            Wires(root, kit, roads, built, rnd);
            Prof("电线"); yield return 0;
            // 小件 / 扁件不投影（11-27 掉帧巡检）：阴影图约 6 mm 一个像素，1.2 cm 以下的东西（灯罩、花箱、路锥、油漆桶、楼上小零件）
            // 和贴地的井盖、雨水口，影子最多一两个像素、看不出来，却每帧要在阴影里多画一遍（第 12 关约 130 个）
            int shadowOff = 0, k2 = 0;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (++k2 % 200 == 0) yield return 0;
                if (r.shadowCastingMode == ShadowCastingMode.Off) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                var s = mf.sharedMesh.bounds.size; var ls = r.transform.lossyScale; var rs = root.lossyScale;
                var sz = new Vector3(Mathf.Abs(s.x * ls.x / rs.x), Mathf.Abs(s.y * ls.y / rs.y), Mathf.Abs(s.z * ls.z / rs.z));
                float big = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z)), tall = sz.y;
                if (big < 0.012f || tall < 0.0015f) { r.shadowCastingMode = ShadowCastingMode.Off; shadowOff++; }
            }
            if (Profile) ProfLog.Append("（关掉小件投影 ").Append(shadowOff).Append(" 个）");
            Prof("收尾");
            // 根节点保持隐藏：由调用方在挂好长出动画（CityGrow）的同一帧再显示，免得整座城闪一下
        }

        // ---------- 横跨马路的彩旗 / 电线（挂球鞋）：只在两边都是高楼的路段，挂在檐口高度，离玩家的手远 ----------
        static void Wires(Transform root, CityKit kit, List<Rect> roads, List<(Rect r, float top)> built, System.Random rnd)
        {
            if (kit.wireMat == null || kit.flagMats == null || kit.flagMats.Length == 0) return;
            var parent = new GameObject("Wires").transform; parent.SetParent(root, false);
            var wire = new MeshBuilder(); var flags = kit.flagMats.Select(_ => new MeshBuilder()).ToArray();
            int made = 0;
            var mids = new List<Vector3>();
            float laneTop = Y0 + 0.05f + 0.004f;                    // 车道空间顶（大货车 4.3 cm）+ 余量
            foreach (var road in roads)
            {
                bool alongX = road.x1 - road.x0 > road.z1 - road.z0;
                float span = alongX ? road.z1 - road.z0 : road.x1 - road.x0;
                if (span > 0.15f) continue;                          // 路口方框本身跳过（两条轴都是马路宽）
                if (!alongX) continue;                               // 只跨横向马路：电线方向和玩家视线一致，不会横着挡在马路上方
                // 路两边各自贴着马路的楼
                var sideA = built.Where(b => alongX ? Math.Abs(b.r.z1 - road.z0) < Walk + 0.012f : Math.Abs(b.r.x1 - road.x0) < Walk + 0.012f).ToList();
                var sideB = built.Where(b => alongX ? Math.Abs(b.r.z0 - road.z1) < Walk + 0.012f : Math.Abs(b.r.x0 - road.x1) < Walk + 0.012f).ToList();
                var pairs = new List<(Vector3 a, Vector3 b)>();
                foreach (var A in sideA)
                    foreach (var B in sideB)
                    {
                        float lo = alongX ? Math.Max(A.r.x0, B.r.x0) : Math.Max(A.r.z0, B.r.z0), hi = alongX ? Math.Min(A.r.x1, B.r.x1) : Math.Min(A.r.z1, B.r.z1);
                        if (hi - lo < 0.02f) continue;
                        float top = Math.Min(A.top, B.top);
                        if (top < 0.09f) continue;                   // 至少 3 层
                        float m = lo + (hi - lo) * (0.3f + 0.4f * (float)rnd.NextDouble());
                        float y = top - 0.008f;
                        // 两个挂点之间（俯视是一条线段）不能再穿过别的楼
                        bool blocked = built.Any(o => !o.Equals(A) && !o.Equals(B) && (alongX ? (m > o.r.x0 - 0.002f && m < o.r.x1 + 0.002f && o.r.z0 < B.r.z0 && o.r.z1 > A.r.z1)
                                                                                         : (m > o.r.z0 - 0.002f && m < o.r.z1 + 0.002f && o.r.x0 < B.r.x0 && o.r.x1 > A.r.x1)));
                        if (blocked) continue;
                        var pa = alongX ? L(m, A.r.z1, y) : L(A.r.x1, m, y);
                        var pb = alongX ? L(m, B.r.z0, y) : L(B.r.x0, m, y);
                        pairs.Add((pa, pb));
                    }
                foreach (var (a, b) in pairs.OrderBy(_ => rnd.Next()).Take(2))
                {
                    if (rnd.NextDouble() < 0.25) continue;
                    var mid0 = (a + b) / 2;
                    if (mids.Any(q => Vector3.Distance(q, mid0) < 0.03f)) continue;        // 同一处只拉一根
                    float sag = Vector3.Distance(a, b) * 0.12f;
                    if (mid0.y - sag - 0.009f < laneTop) sag = Math.Max(0.004f, mid0.y - 0.009f - laneTop);   // 彩旗最低点也要在车道空间以上
                    if (mid0.y - sag - 0.009f < laneTop) continue;
                    mids.Add(mid0);
                    var pts = Enumerable.Range(0, 17).Select(i => { float t = i / 16f; return Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4 * t * (1 - t)); }).ToList();
                    wire.Tube(pts, 0.00045f, 4);
                    if (rnd.NextDouble() < 0.7)
                    {
                        // 三角彩旗：沿绳每 9 mm 一面，颜色轮换
                        int k = rnd.Next(flags.Length);
                        float len = 0; for (int i = 1; i < pts.Count; i++) len += Vector3.Distance(pts[i - 1], pts[i]);
                        for (float s = 0.006f; s < len - 0.006f; s += 0.009f)
                        {
                            var (p, tan) = Along(pts, s);
                            var side = Vector3.Cross(tan, Vector3.up).normalized;
                            flags[k++ % flags.Length].Flag(p - tan * 0.0032f, p + tan * 0.0032f, p + Vector3.down * 0.0075f + side * 0.0004f * (float)(rnd.NextDouble() - 0.5));
                        }
                    }
                    else if (kit.Prop("sneakers") != null && pts[8].y - 0.022f > laneTop)      // 鞋挂在线下约 2 cm
                    {
                        // 挂一双球鞋（鞋带搭在电线中点）
                        var mid = pts[8];
                        var go = UnityEngine.Object.Instantiate(kit.Prop("sneakers"), parent);
                        go.transform.position = root.TransformPoint(mid); go.transform.rotation = root.rotation * Quaternion.Euler(0, (float)rnd.NextDouble() * 360, 0);
                    }
                    made++;
                }
            }
            wire.Emit(parent, "Wire", kit.wireMat);
            for (int i = 0; i < flags.Length; i++) flags[i].Emit(parent, "Flags" + i, kit.flagMats[i]);
        }

        static (Vector3, Vector3) Along(List<Vector3> pts, float s)
        {
            for (int i = 1; i < pts.Count; i++)
            {
                float d = Vector3.Distance(pts[i - 1], pts[i]);
                if (s <= d) return (Vector3.Lerp(pts[i - 1], pts[i], s / d), (pts[i] - pts[i - 1]).normalized);
                s -= d;
            }
            return (pts[pts.Count - 1], (pts[pts.Count - 1] - pts[pts.Count - 2]).normalized);
        }

        /// 简单网格拼装（局部坐标 = 城市根节点）
        class MeshBuilder
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); readonly List<int> t = new List<int>();
            public void Tube(List<Vector3> pts, float r, int sides)
            {
                Vector3 prevA = Vector3.zero;
                for (int i = 0; i < pts.Count; i++)
                {
                    var tan = (pts[Math.Min(i + 1, pts.Count - 1)] - pts[Math.Max(i - 1, 0)]).normalized;
                    var a = i == 0 ? Vector3.Cross(tan, Vector3.up).normalized : (prevA - tan * Vector3.Dot(prevA, tan)).normalized;
                    prevA = a; var b = Vector3.Cross(tan, a);
                    for (int k = 0; k < sides; k++) { float ang = 2 * Mathf.PI * k / sides; var d = a * Mathf.Cos(ang) + b * Mathf.Sin(ang); v.Add(pts[i] + d * r); n.Add(d); }
                }
                int o = v.Count - pts.Count * sides;
                for (int i = 0; i + 1 < pts.Count; i++)
                    for (int k = 0; k < sides; k++)
                    {
                        int a0 = o + i * sides + k, a1 = o + i * sides + (k + 1) % sides, b0 = a0 + sides, b1 = a1 + sides;
                        t.AddRange(new[] { a0, b0, b1, a0, b1, a1 });
                    }
            }
            public void Flag(Vector3 a, Vector3 b, Vector3 tip)
            {
                var nr = Vector3.Cross(b - a, tip - a).normalized;
                int o = v.Count; v.Add(a); v.Add(b); v.Add(tip); n.Add(nr); n.Add(nr); n.Add(nr);
                t.AddRange(new[] { o, o + 1, o + 2 });               // 材质双面
            }
            public void Emit(Transform parent, string name, Material mat)
            {
                if (v.Count == 0) return;
                var mesh = new Mesh { name = name }; mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
                var go = new GameObject(name); go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        class Furn { public string key; public float len, depth, yaw, scale = 1; public bool jitter; }
        // 街具清单：len = 沿街占的长度（含树冠 / 伞面 / 站亭顶），depth = 中心离路沿，yaw = 相对“正面朝马路”再转多少度
        static readonly Furn[] Furniture =
        {
            new Furn { key = "tree", len = 0.026f, depth = 0.0135f, scale = TreeScale, jitter = true },
            new Furn { key = "streetlamp", len = 0.012f, depth = 0.006f },
            new Furn { key = "hydrant", len = 0.008f, depth = 0.006f, jitter = true },
            new Furn { key = "bench", len = 0.024f, depth = 0.021f, yaw = 0 },
            new Furn { key = "busstop", len = 0.054f, depth = 0.017f, yaw = 0 },
            new Furn { key = "newsbox", len = 0.017f, depth = 0.009f, yaw = 180 },
            new Furn { key = "mailbox", len = 0.007f, depth = 0.008f, yaw = 180 },
            new Furn { key = "meter", len = 0.004f, depth = 0.003f, yaw = 180 },
            new Furn { key = "bikerack", len = 0.017f, depth = 0.017f, yaw = 0 },
            new Furn { key = "planter", len = 0.013f, depth = Walk - 0.005f, yaw = 0 },
            new Furn { key = "trashcan", len = 0.01f, depth = 0.008f, jitter = true },
            new Furn { key = "foodcart", len = 0.026f, depth = 0.014f, yaw = 0, jitter = true },
        };
        static readonly (string key, float w)[] FurnWeight = { ("tree", 5), ("streetlamp", 1.2f), ("hydrant", 1), ("bench", 1.5f), ("busstop", 0.3f), ("newsbox", 1), ("mailbox", 0.8f), ("meter", 1.2f), ("bikerack", 1), ("planter", 1.2f), ("trashcan", 1.2f), ("foodcart", 0.2f) };

        static Furn PickFurniture(System.Random rnd, int sinceTree, float room)
        {
            if (room < 0.004f) return null;
            // 行道树隔 2–3 件就来一棵（街道的节奏），其余按权重抽
            if (sinceTree >= 2 + rnd.Next(2) && room > 0.027f) return Furniture[0];
            float tot = FurnWeight.Where(f => f.key != "tree").Sum(f => f.w), r = (float)rnd.NextDouble() * tot;
            foreach (var (k, w) in FurnWeight)
            {
                if (k == "tree") continue;
                if ((r -= w) <= 0) return Furniture.First(f => f.key == k);
            }
            return Furniture[2];
        }

        static void Lamp(Transform furn, CityKit kit, CityView view, (float x, float z) p, float yaw, int li, GameObject existing = null)
        {
            var go = existing;
            if (go == null) { var pf = kit.Prop("streetlamp"); if (pf == null) return; go = Inst(pf, furn, L(p.x, p.z, Y0 + Curb), yaw, "Lamp" + li); }
            else go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var col = kit.globeTints[li % kit.globeTints.Length];
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                if (r.name.StartsWith("globe")) { var mpb = new MaterialPropertyBlock(); mpb.SetColor("_BaseColor", Color.Lerp(Color.white, col, 0.35f)); mpb.SetColor("_EmissionColor", Color.black); r.SetPropertyBlock(mpb); view.globes.Add(r); }
        }

        static float NearestRoadYaw(List<Rect> roads, float x, float z)
        {
            // 四个方向各探 6 cm，哪边先碰到马路，灯臂就朝哪边（灯臂在模型里朝 -X → 这里返回让它转过去的角度）
            var dirs = new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) };
            float best = 9; (float, float) bd = (1, 0);
            foreach (var (dx, dz) in dirs)
                for (float t = 0.005f; t < 0.08f; t += 0.005f)
                {
                    float px = x + dx * t, pz = z + dz * t;
                    if (roads.Any(r => px > r.x0 && px < r.x1 && pz > r.z0 && pz < r.z1)) { if (t < best) { best = t; bd = (dx, dz); } break; }
                }
            // 局部方向 (dx, -dz)；模型灯臂朝局部 -X
            var want = new Vector3(bd.Item1, 0, -bd.Item2);
            return Vector3.SignedAngle(Vector3.left, want, Vector3.up);
        }

        static GameObject Inst(GameObject pf, Transform parent, Vector3 pos, float yaw, string name)
        {
            var go = UnityEngine.Object.Instantiate(pf, parent);
            go.name = name; go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return go;
        }

        // ---------------- 换色 / 平铺用共享材质（11-26 性能） ----------------
        // 原来用 MaterialPropertyBlock 逐个渲染器改颜色：挂了属性块的渲染器会退出 SRP Batcher，每栋楼十几次绘制都变成完整设置（第 12 关约 800 次）。
        // 色板只有几种颜色 → 按（原材质, 颜色）缓存一份材质，所有楼共用。名字保持和原材质一样（后面有按材质名判断的代码）。
        static readonly Dictionary<(Material, Color), Material> tintCache = new Dictionary<(Material, Color), Material>();
        static readonly Dictionary<(Material, Vector4), Material> tileCache = new Dictionary<(Material, Vector4), Material>();
        public static int SharedMaterialCount => tintCache.Count + tileCache.Count;
        static Material Tinted(Material m, Color c)
        {
            if (m == null) return m;
            if (tintCache.TryGetValue((m, c), out var t) && t) return t;
            t = new Material(m) { name = m.name, hideFlags = HideFlags.DontSave }; t.SetColor("_BaseColor", c);
            tintCache[(m, c)] = t; return t;
        }
        static Material Tiled(Material m, Vector4 st)
        {
            if (m == null) return m;
            st = new Vector4(Mathf.Round(st.x * 100) / 100, Mathf.Round(st.y * 100) / 100, 0, 0);    // 取两位小数，尺寸差一点的地块共用
            if (tileCache.TryGetValue((m, st), out var t) && t) return t;
            t = new Material(m) { name = m.name, hideFlags = HideFlags.DontSave }; t.SetVector("_BaseMap_ST", st);
            tileCache[(m, st)] = t; return t;
        }

        // ---------------- 屋顶 ----------------
        // 11-26：前排矮楼从玩家角度看主要是灰屋顶，太素。屋顶防水层换几种低饱和的颜色（不能太花，会抢路上车的注意力），
        // 空屋顶上摆一组矮小的天台场景。只用不高于 2.2 cm 的东西（屋顶后面就是马路，高了挡视线）；
        // 摆放范围 = 建模时留给天台涂鸦的那块空位（gslot_rooftop，已避开楼梯间 / 空调 / 透气管），再四周留 3 mm。
        // 11-26 用户：城市太暗太灰、要涂鸦氛围 → 屋顶（玩家视野里面积最大）换成跳一点的粉彩：薄荷 / 珊瑚 / 奶油黄 / 天蓝 / 淡紫 / 粉
        static readonly Color[] RoofCols = { new Color(0.6f, 0.9f, 0.78f), new Color(1f, 0.66f, 0.56f), new Color(1f, 0.87f, 0.5f), new Color(0.6f, 0.8f, 1f), new Color(0.82f, 0.68f, 1f), new Color(1f, 0.7f, 0.82f) };
        static void RoofTint(GameObject go, System.Random rr)
        {
            if (rr.NextDouble() < 0.2) return;
            // 油毡贴图很暗（平均亮度约 35%），直接乘浅色看不出来 → 乘 1.9 提亮成浅色防水层（真实城市里浅色 / 白色屋顶很常见）
            var col = RoofCols[rr.Next(RoofCols.Length)] * 1.9f; col.a = 1;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null || !(ms[i].name == "C_Roof" || ms[i].name == "B_C_Roof")) continue;
                    ms[i] = Tinted(ms[i], col);
                }
                r.sharedMaterials = ms;
            }
        }

        /// 一件天台小物：街具键、占地（沿 u 宽、沿 v 深，米）、缩放
        struct RoofItem { public string key; public float w, d, scale; public RoofItem(string k, float w, float d, float s = 1) { key = k; this.w = w * s; this.d = d * s; scale = s; } }

        static void RoofScene(GameObject bld, CityKit kit, System.Random rr, Transform root)
        {
            Transform mark = null;
            foreach (Transform t in bld.transform) if (t.name.StartsWith("roof_free_")) { mark = t; break; }
            if (mark == null || rr.NextDouble() < 0.25) return;              // 留一些素屋顶，不是每个都摆
            var wh = mark.name.Substring("roof_free_".Length).Split('x');
            float W = int.Parse(wh[0]) / 1e4f, D = int.Parse(wh[1]) / 1e4f;
            // 槽的两根轴（世界）：u = 楼的左右，v = 楼的前后；v 正方向转成“离玩家远”
            var u = bld.transform.right; var v = bld.transform.forward;
            var away = root.TransformDirection(Vector3.forward);
            if (Vector3.Dot(v, away) < 0) v = -v;
            if (Vector3.Dot(Vector3.Cross(Vector3.up, v), u) < 0) u = -u;      // u 指向玩家看过去的右边
            const float M = 0.003f;
            float U0 = -W / 2 + M, U1 = W / 2 - M, V0 = -D / 2 + M, V1 = D / 2 - M;
            if (U1 - U0 < 0.012f || V1 - V0 < 0.01f) return;
            var holder = new GameObject("Rooftop").transform; holder.SetParent(bld.transform, true);
            holder.position = mark.position; holder.rotation = Quaternion.LookRotation(v, Vector3.up);     // 局部 +X = u，+Z = v（远）
            var used = new List<(float u0, float v0, float u1, float v1)>();
            bool Put(RoofItem it, float cu, float cv, float yaw)
            {
                bool turned = Mathf.Abs(Mathf.DeltaAngle(yaw, 90)) < 1 || Mathf.Abs(Mathf.DeltaAngle(yaw, -90)) < 1;
                float hw = (turned ? it.d : it.w) / 2, hd = (turned ? it.w : it.d) / 2;
                if (cu - hw < U0 || cu + hw > U1 || cv - hd < V0 || cv + hd > V1) return false;
                if (used.Any(r => cu + hw > r.u0 - 0.002f && cu - hw < r.u1 + 0.002f && cv + hd > r.v0 - 0.002f && cv - hd < r.v1 + 0.002f)) return false;
                var pf = kit.Prop(it.key); if (pf == null) return false;
                var go = UnityEngine.Object.Instantiate(pf, holder);
                go.name = "roof_" + it.key; go.transform.localPosition = new Vector3(cu, 0, cv);
                go.transform.localRotation = Quaternion.Euler(0, 180 + yaw, 0);           // 模型正面 +Z → 转 180° 朝玩家
                if (it.scale != 1) go.transform.localScale = Vector3.one * it.scale;
                used.Add((cu - hw, cv - hd, cu + hw, cv + hd));
                return true;
            }
            float J() => (float)rr.NextDouble() * 2 - 1;
            // 11-27 用户问“凳子能放楼顶上吗”：长椅、垃圾桶、路锥都是人行道上的公共设施，搬上楼顶不合理 → 楼顶只放“有人在楼顶待着”会有的东西：
            //   花箱、盆栽小树、录音机、倒扣的油漆桶（当凳子坐，街头很常见）。
            var planter = new RoofItem("planter", 0.012f, 0.006f);
            var can = new RoofItem("paintcan", 0.007f, 0.007f);
            var tree = new RoofItem("tree", 0.035f, 0.035f, 0.3f);
            var boom = new RoofItem("boombox", 0.0251f, 0.0100f, 0.45f);      // 原大 4 cm 高，楼顶上缩到 1.8 cm
            int scene = rr.Next(3);
            if (scene == 0)
            {
                // 屋顶花园：一排花箱贴着后沿 + 角上一棵盆栽小树 + 前面两只倒扣的油漆桶当凳子
                float x = U0 + 0.001f;
                while (x + planter.w < U1) { Put(planter, x + planter.w / 2, V1 - planter.d / 2 - 0.001f, J() * 4); x += planter.w + 0.002f; }
                Put(tree, U0 + tree.w / 2 + 0.002f, V0 + tree.d / 2 + 0.003f, J() * 180);
                float cv = (V0 + V1) / 2 - 0.004f, cu = (U0 + U1) / 2 + 0.006f;
                Put(can, cu - 0.006f, cv, J() * 180); Put(can, cu + 0.006f, cv + J() * 0.002f, J() * 180);
            }
            else if (scene == 1)
            {
                // 天台聚会：后沿一台录音机朝着街 + 前面三只油漆桶凳子围半圈 + 一侧花箱
                float cu = (U0 + U1) / 2, cv = (V0 + V1) / 2;
                Put(boom, cu, V1 - boom.d / 2 - 0.002f, 0);
                for (int k = 0; k < 3; k++) Put(can, cu + (k - 1) * 0.009f + J() * 0.001f, cv - 0.004f + (k == 1 ? -0.003f : 0), J() * 180);
                Put(planter, U1 - planter.d / 2 - 0.002f, cv, 90);
            }
            else
            {
                // 刷漆现场：一堆油漆桶 + 角上一个花箱
                float cu = (U0 + U1) / 2 + J() * 0.006f, cv = (V0 + V1) / 2 + J() * 0.004f;
                for (int k = 0; k < 5; k++) Put(can, cu + (k % 3 - 1) * 0.008f + J() * 0.001f, cv + (k / 3) * 0.008f - 0.004f, J() * 180);
                Put(planter, U0 + planter.w / 2 + 0.002f, V1 - planter.d / 2 - 0.002f, J() * 4);
            }
            if (holder.childCount == 0) Util.Kill(holder.gameObject);
        }

        static void Tint(GameObject go, System.Random rnd, CityKit kit)
        {
            // 每栋楼每种墙面材质只抽一次颜色：LOD0 / LOD1 / 阴影替身用同一个色（11-26 前是每个渲染器各抽一次，LOD 一切换楼就可能变色）
            var pick = new Dictionary<string, Color>();
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null || !(ms[i].name.StartsWith("C_Wall") || ms[i].name.StartsWith("B_C_Wall"))) continue;
                    var pal = ms[i].name.Contains("Brick") ? kit.brickTints : kit.stuccoTints;
                    if (!pick.TryGetValue(ms[i].name, out var col)) pick[ms[i].name] = col = pal[rnd.Next(pal.Length)];
                    ms[i] = Tinted(ms[i], col);
                }
                r.sharedMaterials = ms;
            }
        }

        static void CenterLine(Transform parent, CityKit kit, (float x, float z) near, (float x, float z) far, bool alongX, bool toEdge)
        {
            float len = alongX ? Math.Abs(far.x - near.x) : Math.Abs(far.z - near.z);
            int n = Mathf.FloorToInt(len / 0.04f);
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.5f) / n;
                if (i == 0 && !toEdge) continue;
                if (t <= 0.12f) continue;
                Quad(parent, "Center", L(near.x + (far.x - near.x) * t, near.z + (far.z - near.z) * t, Y0 + 0.0003f), alongX ? 0.022f : 0.004f, alongX ? 0.004f : 0.022f, 0, kit.lineYellow, 0);
            }
        }

        static void Court(Transform root, CityKit kit, float cx, float cz, float cell)
        {
            var t = new GameObject("Court").transform; t.SetParent(root, false);
            Box(t, "CourtSlab", L(cx, cz, Y0 + Curb / 2), new Vector3(cell, Curb, cell), kit.sidewalk, 0.04f);
            Quad(t, "CourtFloor", L(cx, cz, Y0 + Curb + 0.0002f), cell - 0.01f, cell - 0.01f, 0, kit.court, 0);
            var hp = kit.Prop("hoop");
            if (hp != null) Inst(hp, t, L(cx, cz - cell / 2 + 0.006f, Y0 + Curb), 180f, "Hoop");
            if (kit.fence != null) Quad(t, "Fence", L(cx, cz + cell / 2 - 0.004f, Y0 + Curb + 0.01f), cell - 0.008f, 0.02f, 0, kit.fence, 0, vertical: true);
        }

        // ---------- 网格工具 ----------
        static readonly Dictionary<(float, float, float, float), Mesh> boxCache = new Dictionary<(float, float, float, float), Mesh>();

        /// 方盒，UV = 世界尺寸 / tile（tile = 0 时每面 0–1）
        static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat, float tile)
        {
            var key = (size.x, size.y, size.z, tile);
            if (!boxCache.TryGetValue(key, out var mesh) || mesh == null)
            {
                mesh = new Mesh { name = name };
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
                Vector3 e = size / 2;
                void Face(Vector3 nrm, Vector3 a, Vector3 b)
                {
                    int o = v.Count;
                    Vector3 c = Vector3.Scale(nrm, e);
                    Vector3 ea = Vector3.Scale(a, e), eb = Vector3.Scale(b, e);
                    var ps = new[] { c - ea - eb, c + ea - eb, c + ea + eb, c - ea + eb };
                    foreach (var p in ps)
                    {
                        v.Add(p); n.Add(nrm);
                        float u = Vector3.Dot(p, a), w = Vector3.Dot(p, b);
                        uv.Add(tile > 0 ? new Vector2(u / tile, w / tile) : new Vector2(Vector3.Dot(p - (c - ea - eb), a) / (2 * Vector3.Dot(ea, a)), Vector3.Dot(p - (c - ea - eb), b) / (2 * Vector3.Dot(eb, b))));
                    }
                    tri.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });   // 六个面都满足 a × b = 法线，Unity 正面 = 顺时针
                }
                Face(Vector3.up, Vector3.right, Vector3.back); Face(Vector3.down, Vector3.right, Vector3.forward);
                Face(Vector3.right, Vector3.back, Vector3.up); Face(Vector3.left, Vector3.forward, Vector3.up);
                Face(Vector3.forward, Vector3.right, Vector3.up); Face(Vector3.back, Vector3.left, Vector3.up);
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateBounds();
                boxCache[key] = mesh;
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false); go.transform.localPosition = center;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        static Mesh quadMesh;
        /// 平放（或竖立）的四边形：w 沿局部 X、d 沿局部 Z（竖立时 d 沿 Y），yaw 绕 Y 转（度）
        static Renderer Quad(Transform parent, string name, Vector3 center, float w, float d, float yaw, Material mat, float tile, bool vertical = false)
        {
            if (quadMesh == null)
            {
                quadMesh = new Mesh { name = "CityQuad" };
                quadMesh.SetVertices(new List<Vector3> { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) });
                quadMesh.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
                quadMesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                quadMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0); quadMesh.RecalculateBounds();
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false); go.transform.localPosition = center;
            go.transform.localRotation = vertical ? Quaternion.Euler(-90, yaw, 0) : Quaternion.Euler(0, yaw, 0);
            go.transform.localScale = new Vector3(w, 1, d);
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
            if (tile > 0) mr.sharedMaterial = Tiled(mat, new Vector4(w / tile, d / tile, 0, 0));
            return mr;
        }
    }
}
