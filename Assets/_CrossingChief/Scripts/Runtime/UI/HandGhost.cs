// 玩家手的剪影 = 卡通手套（11-27 第二版。第一版用户嫌丑：手掌是一片三角形、半透明紫色）。
//   头显：读 CCHandInput 的 26 个关节（PICO / OpenXR 顺序）；电脑试玩：MouseHands 按鼠标位置合成一只右手。
//   形状：手掌 = 有厚度的圆角“超椭球”（贴着腕和四个指根），手指 = 粗一号的胶囊（指尖圆），腕口一圈短袖口。
//   画法：和游戏贴纸一样的奶白底 + 深紫墨线，暗面叠网点；描边用反面外壳（同一张网格外扩），手指压在手掌上也有墨线。
//   颜色表示状态：普通 = 奶白；正在挡车 = 青柠；捏 = 粉。出现 / 消失 0.12 秒从手心缩放。
// 每只手每帧重建一张网格，填充 + 描边两个渲染器共用，一共 2 次绘制。着色器 CrossingChief/HandGhost（深度压到最前，永远不被楼挡住）。
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public class HandGhost : MonoBehaviour
    {
        public static HandGhost Instance { get; private set; }
        public CCGame game;

        public static readonly Color Idle = new Color(0.98f, 0.95f, 0.87f), Lime = new Color(0.74f, 0.96f, 0.36f), Pink = new Color(1f, 0.58f, 0.78f);

        class Side
        {
            public Mesh mesh; public MeshRenderer fr, lr; public Material fm, lm;
            public Vector3[] joints; public Color col; public bool posed; public float k, alpha = 1, alphaNow = 1; public int meshVerts = -1;   // k：显示程度 0–1（出现 / 消失有过程）
        }
        readonly Side[] sides = new Side[2];

        void Awake() => Init();
        bool inited;
        /// 第一次用到时初始化（编辑器里不进播放模式时 Awake 不跑，自测工具直接调 Pose / Flush）
        void Init()
        {
            if (inited) return; inited = true;
            Instance = this;
            var fillMat = Resources.Load<Material>("HandGhostFill"); var lineMat = Resources.Load<Material>("HandGhostLine");
            for (int s = 0; s < 2; s++)
            {
                var sd = new Side();
                var go = new GameObject("HandGhost_" + (s == 0 ? "L" : "R")); go.transform.SetParent(transform, false);
                sd.mesh = new Mesh { name = "HandGhost" }; sd.mesh.MarkDynamic();
                sd.fr = Make(go.transform, "Fill", fillMat, sd.mesh, out sd.fm);
                sd.lr = Make(go.transform, "Line", lineMat, sd.mesh, out sd.lm);
                sides[s] = sd;
            }
        }
        void OnDestroy() { if (Instance == this) Instance = null; }

        MeshRenderer Make(Transform parent, string name, Material mat, Mesh mesh, out Material inst)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            inst = mat ? new Material(mat) : null; r.sharedMaterial = inst;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return r;
        }

        /// 这一帧显示第 side 只手（joints：26 个世界坐标，OpenXR 顺序）
        /// 自测：每个三角形的法线是否朝外（相对它所在零件的中心）——返回朝内的比例
        public static float InwardRatio(Mesh m)
        {
            var v = m.vertices; var t = m.triangles; var c = m.bounds.center; int bad = 0;
            for (int i = 0; i < t.Length; i += 3) { var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]); var mid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3; if (n.sqrMagnitude > 1e-14f && Vector3.Dot(n, mid - c) < 0) bad++; }
            return bad / (float)Mathf.Max(1, t.Length / 3);
        }

        /// alpha：拎着车时传 0.5 —— 手套半透明，下面挂着的车能透出来（11-27：不透明的拳头把车整个盖住了）
        public void Pose(int side, Vector3[] joints, Color col, float alpha = 1)
        {
            if (joints == null || joints.Length < 26) return;
            Init();
            var sd = sides[side]; sd.joints = joints; sd.col = col; sd.alpha = alpha; sd.posed = true;
        }

        void Update()
        {
            // 头显：自己读关节（菜单 / 选关 / 游戏中都显示）
            var hi = CCHandInput.Instance;
            if (hi == null || CCHandInput.Sim) return;
            for (int s = 0; s < 2; s++)
            {
                var h = hi.hands[s];
                if (!h.tracked || h.joints == null) continue;
                bool blocking = game != null && game.sim != null && s < game.sim.hands.Length && game.sim.hands[s].arm != null;
                bool holding = h.pinch && game != null && game.sim != null && game.sim.cars.Exists(c => c.state == "lifted");
                Pose(s, h.joints, h.pinch ? Pink : blocking ? Lime : Idle, holding ? 0.5f : 1f);
            }
        }

        void LateUpdate() { Flush(Time.unscaledDeltaTime); }

        /// 按这一帧收到的姿势重建网格（编辑器工具不进播放模式时手动调）
        public void Flush(float dt)
        {
            Init();
            foreach (var sd in sides)
            {
                if (sd == null) continue;
                sd.k = Mathf.MoveTowards(sd.k, sd.posed ? 1 : 0, dt / 0.12f);       // 出现 / 消失 0.12 秒（从手心缩放）
                bool show = sd.k > 0.001f && sd.joints != null;
                sd.fr.enabled = sd.lr.enabled = show;
                if (show)
                {
                    Build(sd, sd.joints, Ease(sd.k), sd.fr.transform.worldToLocalMatrix);
                    sd.alphaNow = Mathf.MoveTowards(sd.alphaNow, sd.alpha, dt / 0.15f);
                    var c = sd.col; c.a = sd.alphaNow;
                    if (sd.fm) sd.fm.SetColor("_Color", c);
                    if (sd.lm) sd.lm.SetColor("_Ink", new Color(0.15f, 0.07f, 0.22f, Mathf.Lerp(0.6f, 1f, sd.alphaNow)));
                }
                sd.posed = false;
            }
        }
        static float Ease(float x) => 1 - (1 - x) * (1 - x);

        // ---------------- 网格：圆角手掌 + 胶囊手指 + 袖口 ----------------
        // 11-27 掉帧巡检：原来每帧约 5000 顶点 + 整张网格重算法线，两只手在头显上要 5–6 ms。
        // 现在：细分降一档、法线按公式直接算（球 = 从球心指出去、胶囊 = 径向、手掌 = 超椭球梯度）、三角形拓扑只建一次（每帧结构一样），每帧只更新顶点和法线。
        readonly List<Vector3> vs = new List<Vector3>(), ns = new List<Vector3>(); readonly List<int> ts = new List<int>();
        bool buildTopo, topoDone;                              // 拓扑（三角形下标）两只手一样，只算一次；每张网格各自设一次

        // 手指链（不含掌骨，掌骨藏在手掌里）：拇指 掌骨→指尖；四指 近节→指尖
        static readonly int[][] Fingers = { new[] { 2, 3, 4, 5 }, new[] { 7, 8, 9, 10 }, new[] { 12, 13, 14, 15 }, new[] { 17, 18, 19, 20 }, new[] { 22, 23, 24, 25 } };
        static readonly float[] ThumbR = { 0.0125f, 0.0115f, 0.0106f, 0.0098f }, FingerBaseR = { 0.0108f, 0.0101f, 0.0095f, 0.0093f };
        static float FingerR(int f, int k)
        {
            if (f == 0) return ThumbR[k];                                             // 拇指
            float s = f == 4 ? 0.84f : f == 3 ? 0.95f : 1f;                           // 小指、无名指细一点
            return s * FingerBaseR[k];                                                // 卡通手套：比真手粗一号，指尖圆
        }

        void Build(Side sd, Vector3[] j, float k, Matrix4x4 toLocal)
        {
            var m = sd.mesh;
            vs.Clear(); ns.Clear();
            buildTopo = !topoDone; if (buildTopo) ts.Clear();
            // 手掌坐标系：腕 → 四指根的平均（前），食指根 → 小指根（侧）
            var wrist = j[1]; var knu = (j[7] + j[12] + j[17] + j[22]) * 0.25f;
            var fwd = knu - wrist; float len = fwd.magnitude; fwd = len > 1e-5f ? fwd / len : Vector3.forward;
            var side = Vector3.ProjectOnPlane(j[22] - j[7], fwd); float wid = side.magnitude; side = wid > 1e-5f ? side / wid : Vector3.right;
            var up = Vector3.Cross(fwd, side).normalized;
            var center = wrist + fwd * (len * 0.5f);
            SuperEllipsoid(center, side, up, fwd, wid * 0.5f + 0.011f, 0.0115f, len * 0.5f + 0.006f);
            Capsule(wrist + fwd * 0.004f, wrist - fwd * 0.014f, 0.0215f, 0.0225f);
            for (int f = 0; f < 5; f++)
            {
                var c = Fingers[f];
                for (int i = 0; i < c.Length; i++)
                {
                    Sphere(j[c[i]], FingerR(f, i));
                    if (i > 0) Cone(j[c[i - 1]], j[c[i]], FingerR(f, i - 1), FingerR(f, i));
                }
            }
            float kk = Mathf.Max(0.001f, k);
            for (int i = 0; i < vs.Count; i++) { vs[i] = toLocal.MultiplyPoint3x4(center + (vs[i] - center) * kk); ns[i] = toLocal.MultiplyVector(ns[i]).normalized; }
            topoDone = true;
            if (vs.Count != sd.meshVerts)
            {
                m.Clear();
                m.indexFormat = vs.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                m.SetVertices(vs); m.SetNormals(ns); m.SetTriangles(ts, 0, false);
                sd.meshVerts = vs.Count;
            }
            else { m.SetVertices(vs); m.SetNormals(ns); }
            m.bounds = new Bounds(toLocal.MultiplyPoint3x4(center), Vector3.one * 0.5f);      // 手不会超过 50 cm，省掉每帧重算包围盒
        }

        const int Seg = 10, Rows = 7;
        // 单位球方向、圆环 cos/sin、超椭球参数都是固定的：算一次放表里，每帧只做乘加（11-27 掉帧巡检：三角函数 / 幂是手套的大头）
        static Vector3[] unitSphere; static float[] ringCos, ringSin;
        static void Tables()
        {
            if (unitSphere != null) return;
            unitSphere = new Vector3[(Rows + 1) * Seg]; ringCos = new float[Seg]; ringSin = new float[Seg];
            for (int x = 0; x < Seg; x++) { float u = Mathf.PI * 2 * x / Seg; ringCos[x] = Mathf.Cos(u); ringSin[x] = Mathf.Sin(u); }
            for (int y = 0; y <= Rows; y++)
            {
                float v = Mathf.PI * y / Rows, sy = Mathf.Cos(v), sr = Mathf.Sin(v);
                for (int x = 0; x < Seg; x++) unitSphere[y * Seg + x] = new Vector3(ringCos[x] * sr, sy, ringSin[x] * sr);
            }
        }
        void Sphere(Vector3 c, float r)
        {
            Tables();
            int b0 = vs.Count;
            for (int i = 0; i < unitSphere.Length; i++) { var d = unitSphere[i]; vs.Add(c + d * r); ns.Add(d); }
            if (buildTopo) Grid(b0, Rows);
        }

        /// 轴对齐到 (ax, ay, az) 的超椭球：半轴 (a, b, c)，指数让它像圆角的软垫（不是尖角、也不是正球）
        static Vector3[] seTab, seNTab;
        void SuperEllipsoid(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, float a, float b, float cz)
        {
            int b0 = vs.Count; const int R = 9, S = 16;
            if (seTab == null)
            {
                // 参数表：位置用 (ct·pcφ, st, ct·psφ)，法线用 (nct·ncφ, nst, nct·nsφ)，和半轴无关
                const float E1 = 0.75f, E2 = 0.45f;
                float P(float x, float e) => Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), e);
                seTab = new Vector3[(R + 1) * S]; seNTab = new Vector3[(R + 1) * S];
                for (int y = 0; y <= R; y++)
                {
                    float th = -Mathf.PI / 2 + Mathf.PI * y / R, cth = Mathf.Cos(th), sth = Mathf.Sin(th);
                    for (int x = 0; x < S; x++)
                    {
                        float ph = -Mathf.PI + Mathf.PI * 2 * x / S, cph = Mathf.Cos(ph), sph = Mathf.Sin(ph);
                        seTab[y * S + x] = new Vector3(P(cth, E1) * P(cph, E2), P(sth, E1), P(cth, E1) * P(sph, E2));
                        // 超椭球法线（隐式面梯度）：n ∝ (cos^(2−e1)θ·cos^(2−e2)φ / a, sin^(2−e1)θ / b, cos^(2−e1)θ·sin^(2−e2)φ / c)
                        seNTab[y * S + x] = new Vector3(P(cth, 2 - E1) * P(cph, 2 - E2), P(sth, 2 - E1), P(cth, 2 - E1) * P(sph, 2 - E2));
                    }
                }
            }
            for (int i = 0; i < seTab.Length; i++)
            {
                var t = seTab[i]; var u = seNTab[i];
                vs.Add(c + ax * (a * t.x) + az * (cz * t.z) + ay * (b * t.y));
                var n = ax * (u.x / a) + az * (u.z / cz) + ay * (u.y / b);
                ns.Add(n.sqrMagnitude > 1e-12f ? n.normalized : ay * Mathf.Sign(t.y));
            }
            if (!buildTopo) return;
            for (int y = 0; y < R; y++)
                for (int x = 0; x < S; x++)
                {
                    int p0 = b0 + y * S + x, p1 = b0 + y * S + (x + 1) % S, p2 = p0 + S, p3 = p1 + S;
                    ts.Add(p0); ts.Add(p2); ts.Add(p1); ts.Add(p1); ts.Add(p2); ts.Add(p3);      // 朝外
                }
        }

        void Grid(int b0, int rows)
        {
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < Seg; x++)
                {
                    int a = b0 + y * Seg + x, b = b0 + y * Seg + (x + 1) % Seg, c2 = a + Seg, d = b + Seg;
                    ts.Add(a); ts.Add(b); ts.Add(c2); ts.Add(b); ts.Add(d); ts.Add(c2);      // 朝外（Unity：法线 = (b−a)×(c−a)）
                }
        }

        void Capsule(Vector3 a, Vector3 b, float ra, float rb) { Sphere(a, ra); Sphere(b, rb); Cone(a, b, ra, rb); }

        void Cone(Vector3 a, Vector3 b, float ra, float rb)
        {
            var ax = b - a; var dir = ax.sqrMagnitude < 1e-10f ? Vector3.up : ax.normalized;   // 两端重合也照样出顶点（拓扑每帧要一样）
            var p = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized; var q = Vector3.Cross(dir, p);
            int b0 = vs.Count;
            Tables();
            for (int x = 0; x < Seg; x++)
            {
                var o = p * ringCos[x] + q * ringSin[x];
                vs.Add(a + o * ra); vs.Add(b + o * rb); ns.Add(o); ns.Add(o);
            }
            if (!buildTopo) return;
            for (int x = 0; x < Seg; x++)
            {
                int i0 = b0 + x * 2, i1 = b0 + ((x + 1) % Seg) * 2;
                ts.Add(i0); ts.Add(i1); ts.Add(i0 + 1); ts.Add(i1); ts.Add(i1 + 1); ts.Add(i0 + 1);
            }
        }

        // ---------------- 电脑试玩：合成一只右手（手背朝上、手指朝前） ----------------
        public enum Shape { Hover, Flat, Pinch }

        /// 局部坐标（米）：手腕在原点，x 向右，y 手背朝上，z 手指方向。anchor 的含义：Hover / Flat = 掌心，Pinch = 捏合点
        public static Vector3[] Synth(Shape shape, Vector3 anchor, Quaternion rot)
        {
            var j = new Vector3[26];
            j[1] = Vector3.zero;
            var meta = new[] { new Vector3(-0.012f, 0.005f, 0.03f), new Vector3(0, 0.006f, 0.03f), new Vector3(0.012f, 0.005f, 0.03f), new Vector3(0.022f, 0.003f, 0.028f) };
            var prox = new[] { new Vector3(-0.024f, 0.004f, 0.082f), new Vector3(-0.005f, 0.005f, 0.087f), new Vector3(0.013f, 0.004f, 0.083f), new Vector3(0.029f, 0.002f, 0.072f) };
            var len = new[] { new[] { 0.04f, 0.025f, 0.022f }, new[] { 0.045f, 0.028f, 0.023f }, new[] { 0.042f, 0.026f, 0.022f }, new[] { 0.032f, 0.02f, 0.019f } };
            float[] spread = shape == Shape.Flat ? new[] { -3f, -1f, 1f, 4f } : new[] { -8f, -2f, 4f, 11f };
            for (int f = 0; f < 4; f++)
            {
                int b = 6 + f * 5;
                j[b] = meta[f]; j[b + 1] = prox[f];
                Vector3[] dirs;
                if (shape == Shape.Pinch && f == 0)
                    dirs = new[] { new Vector3(0, -0.35f, 1), new Vector3(-0.3f, -1f, 0.5f), new Vector3(-0.4f, -1f, -0.2f) };    // 食指勾下来去碰拇指
                else if (shape == Shape.Pinch)
                {
                    // 其余三指伸着、微微弯（OK 手势 —— 和头显的捏合识别规则一致：不是握拳）
                    var yaw = Quaternion.Euler(0, spread[f] * 1.4f, 0); float[] pitch = { 14f, 30f, 42f };
                    dirs = new Vector3[3]; for (int k = 0; k < 3; k++) dirs[k] = yaw * Quaternion.Euler(pitch[k], 0, 0) * Vector3.forward;
                }
                else
                {
                    var yaw = Quaternion.Euler(0, spread[f], 0);
                    float[] pitch = shape == Shape.Flat ? new[] { 0f, 0f, 0f } : new[] { 6f, 16f, 26f };
                    dirs = new Vector3[3]; for (int k = 0; k < 3; k++) dirs[k] = yaw * Quaternion.Euler(pitch[k], 0, 0) * Vector3.forward;
                }
                var p = prox[f];
                for (int k = 0; k < 3; k++) { p += dirs[k].normalized * len[f][k]; j[b + 2 + k] = p; }
            }
            // 拇指
            j[2] = new Vector3(-0.022f, -0.004f, 0.022f); j[3] = new Vector3(-0.042f, -0.008f, 0.045f);
            if (shape == Shape.Pinch) { j[5] = j[10]; j[4] = Vector3.Lerp(j[3], j[5], 0.5f) + new Vector3(-0.008f, 0, 0); }
            else if (shape == Shape.Flat) { j[4] = new Vector3(-0.058f, -0.006f, 0.066f); j[5] = new Vector3(-0.068f, -0.006f, 0.086f); }
            else { j[4] = new Vector3(-0.056f, -0.011f, 0.067f); j[5] = new Vector3(-0.064f, -0.012f, 0.087f); }
            j[0] = new Vector3(0, 0, 0.045f);
            var at = shape == Shape.Pinch ? j[10] : j[0];
            for (int i = 0; i < 26; i++) j[i] = anchor + rot * (j[i] - at);
            return j;
        }
    }
}
