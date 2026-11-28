// 城市表现（每帧跟着规则状态走）：
//   红绿灯：每面 3 盏灯按 Sim.ArmState 亮（红 / 黄 / 绿，黄灯闪）；顶上圆环 = 能不能捏（白 = 能换，灰 + 进度 = 最短绿灯还没到）
//   地面喷漆箭头：跟着这个入口的灯变色（被手挡住 = 红）
//   HOLD UP 警戒胶带：入口被手挡住时从两根桩之间拉起来（有过程：桩先弹出来，再拉胶带），放手时收回去
//   入夜：night 0–1，窗灯按随机顺序一盏盏亮、路灯灯罩亮起来、环境光和主光变暗变暖
//   律动：全局 _CC_Beat（拍数 + 幅度），楼和涂鸦跟着节拍轻微压扁回弹
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CrossingChief
{
    public class CityFx : MonoBehaviour
    {
        public CityView view;
        public Sim sim;
        public float bpm = 88;
        [Range(0, 1)] public float bounce = 0f;              // 节拍压扁幅度（楼高的比例）。11-26 用户：城市固定住，不要跟着跳 → 0
        [Range(0, 1)] public float night;
        public bool party;                                   // 通关派对：全城红绿灯和路面箭头一起变绿、常亮（11-27）                    // 入夜程度（CCGame 按关卡和时间设置）
        public UnityEngine.Light sun;
        public Material tapeMat, postMat;

        static readonly int IdBase = Shader.PropertyToID("_BaseColor"), IdEmit = Shader.PropertyToID("_EmissionColor");
        static readonly Color Red = new Color(1f, 0.16f, 0.27f), Yellow = new Color(1f, 0.78f, 0.12f), Green = new Color(0.15f, 0.92f, 0.45f), Off = new Color(0.2f, 0.19f, 0.23f);
        MaterialPropertyBlock mpb;
        readonly Dictionary<string, Tape> tapes = new Dictionary<string, Tape>();
        float beatPos;
        Color sunDay; float sunDayI; Color ambSky, ambEq, ambGround;

        class Tape { public Transform root, postA, postB, tape; public float k; public Vector3 a, b; }

        public void Init(CityView v, Sim s, CityKit kit)
        {
            view = v; sim = s; mpb = new MaterialPropertyBlock();
            tapeMat = kit.tapeMat; postMat = kit.postMat;
            tapeAt = 0; tapeHolder = null;
            if (!Deferred) BuildTapes(int.MaxValue);
            else BuildTapes(sim.net.boxes.Count / 2);              // 分帧：先建一半，剩下的 FinishTapes() 在下一帧建
            if (sun == null) sun = FindAnyObjectByType<UnityEngine.Light>();
            // 白天基准只记一次（11-26 查出：每关都把“当时”的光记成白天，上一关结束时已入夜变暗 → 一关比一关暗，主光掉到 0.59、天光变深蓝）
            if (!based) { based = true; if (sun) { bSunC = sun.color; bSunI = sun.intensity; } bSky = RenderSettings.ambientSkyColor; bEq = RenderSettings.ambientEquatorColor; bGround = RenderSettings.ambientGroundColor; }
            sunDay = bSunC; sunDayI = bSunI; ambSky = bSky; ambEq = bEq; ambGround = bGround;
            Tick(0);
        }

        static bool based; static Color bSunC, bSky, bEq, bGround; static float bSunI;
        /// 城市离场时把光照恢复成白天（回标题 / 下一关都从白天开始）
        public static void RestoreDay()
        {
            if (!based) return;
            var s = FindAnyObjectByType<UnityEngine.Light>(); if (s) { s.color = bSunC; s.intensity = bSunI; }
            RenderSettings.ambientSkyColor = bSky; RenderSettings.ambientEquatorColor = bEq; RenderSettings.ambientGroundColor = bGround;
        }

        /// 播放模式（头显）下开局分帧：胶带分两帧建（11-27 掉帧巡检）
        public static bool Deferred;
        int tapeAt; Transform tapeHolder;
        public bool TapesDone => sim == null || tapeMat == null || tapeAt >= sim.net.boxes.Count;
        public void FinishTapes() => BuildTapes(int.MaxValue);

        void BuildTapes(int max)
        {
            if (tapeMat == null) return;
            if (tapeHolder == null) { tapeHolder = new GameObject("Tapes").transform; tapeHolder.SetParent(view.transform, false); }
            var holder = tapeHolder;
            int end = max >= sim.net.boxes.Count - tapeAt ? sim.net.boxes.Count : tapeAt + max;   // 先算终点（max 可能是 int.MaxValue，直接相加会溢出）
            for (int bi = tapeAt; bi < end; bi++)
            {
                var b = sim.net.boxes[bi];
                var n = sim.net.nodes[b.node]; var (dx, dz) = Dir.V(b.arm);
                // 胶带横跨这个入口车道（只跨车道，不跨整条路：对向出去的车不受影响），离停车线 1.2 cm 外侧
                float d = Geo.Half + Rules.TapeOff;
                float lx = n.x + dx * d, lz = n.z + dz * d;
                float rx = -dz, rz = dx;                       // 车道右手（规则平面）
                // 入口车道在路中线的哪一侧：车道中心 = 中线 + 右手 * LaneOff（驶向路口的车靠右）
                float cxl = lx - rx * Geo.LaneOff, czl = lz - rz * Geo.LaneOff;
                var a = new Vector3(cxl - rx * 0.028f, CityBuilder.Y0, -(czl - rz * 0.028f));
                var c = new Vector3(cxl + rx * 0.028f, CityBuilder.Y0, -(czl + rz * 0.028f));
                var root = new GameObject($"Tape_{b.node}_{b.arm}").transform; root.SetParent(holder, false);
                var t = new Tape { root = root, a = a, b = c };
                t.postA = Post(root, a); t.postB = Post(root, c);
                var q = Util.Prim(PrimitiveType.Quad);
                q.name = "Tape"; q.transform.SetParent(root, false);
                q.GetComponent<MeshRenderer>().sharedMaterial = tapeMat;
                q.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                t.tape = q.transform;
                tapes[b.Key] = t;
                Apply(t);
            }
            tapeAt = end;
        }

        Transform Post(Transform parent, Vector3 at)
        {
            var p = Util.Prim(PrimitiveType.Cylinder);
            p.name = "Post"; p.transform.SetParent(parent, false);
            p.GetComponent<MeshRenderer>().sharedMaterial = postMat;
            var g = new GameObject("PostRoot").transform; g.SetParent(parent, false); g.localPosition = at;
            p.transform.SetParent(g, false); p.transform.localPosition = new Vector3(0, 0.0085f, 0); p.transform.localScale = new Vector3(0.003f, 0.0085f, 0.003f);
            return g;
        }

        void Apply(Tape t)
        {
            // 0–0.4：桩从地里弹出来；0.4–1：胶带从左桩拉到右桩
            float kp = Mathf.Clamp01(t.k / 0.4f), kt = Mathf.Clamp01((t.k - 0.4f) / 0.6f);
            float pop = kp < 1 ? Ease(kp) * (1 + 0.15f * Mathf.Sin(kp * Mathf.PI)) : 1;
            t.postA.localScale = t.postB.localScale = new Vector3(1, pop, 1);
            t.postA.gameObject.SetActive(t.k > 0.001f); t.postB.gameObject.SetActive(t.k > 0.001f);
            var dir = t.b - t.a; float len = dir.magnitude * Ease(kt);
            t.tape.gameObject.SetActive(kt > 0.001f);
            t.tape.localPosition = t.a + dir.normalized * (len / 2) + Vector3.up * 0.0135f;
            // 胶带面往玩家那边仰起来 55°（玩家从前上方往下看；竖直的带子从上面看只是一条线）
            var side = Vector3.Cross(dir.normalized, Vector3.up).normalized;        // 水平法线
            if (Vector3.Dot(side, Vector3.back) < 0) side = -side;                // 朝玩家（局部 -Z）
            var face = Vector3.Slerp(side, Vector3.up, 0.6f).normalized;
            t.tape.localRotation = Quaternion.LookRotation(-face, Vector3.Cross(face, dir.normalized).normalized * (Vector3.Dot(Vector3.Cross(face, dir.normalized), Vector3.up) < 0 ? -1 : 1));
            t.tape.localScale = new Vector3(Mathf.Max(0.0001f, len), 0.011f, 1);
            // 贴图只显示拉出来的那一段（像从卷里抽出来）
            var r = t.tape.GetComponent<MeshRenderer>();
            mpb.Clear(); mpb.SetVector("_BaseMap_ST", new Vector4(Mathf.Max(0.001f, len) / 0.07f, 1, 0, 0)); r.SetPropertyBlock(mpb);
        }

        static float Ease(float x) => 1 - Mathf.Pow(1 - Mathf.Clamp01(x), 3);

        // 11-27 查出：这里和 CCGame.Tick 各推进一次 → 播放时动画（撞车烟雾、吊车、红绿灯闪、入夜）都是双倍速。只由 CCGame.Tick 推进。

        float clock;
        /// 编辑器里截图时手动推进（不进播放模式）
        // 每盏灯头“方向 × 红黄绿”的灯泡表，第一次用到时建好（11-27 掉帧巡检：原来每帧每盏灯拼 12 个字符串 + 建数组）
        static readonly string[] Cols = { "R", "Y", "G" };
        readonly Dictionary<CityView.LightHead, List<Renderer>[]> lampTables = new Dictionary<CityView.LightHead, List<Renderer>[]>();
        List<Renderer>[] LampTable(CityView.LightHead head)
        {
            if (lampTables.TryGetValue(head, out var t)) return t;
            t = new List<Renderer>[12];
            for (int ai = 0; ai < 4; ai++) for (int ci = 0; ci < 3; ci++) head.lamps.TryGetValue(Dir.All[ai] + "_" + Cols[ci], out t[ai * 3 + ci]);
            lampTables[head] = t; return t;
        }

        public void Tick(float dt)
        {
            if (view == null || sim == null) return;
            clock += dt; float t = clock;
            // ---------- 红绿灯 ----------
            foreach (var kv in view.lights)
            {
                var head = kv.Value; sim.lights.TryGetValue(kv.Key, out var L);
                var table = LampTable(head);
                for (int ai = 0; ai < 4; ai++)
                {
                    var arm = Dir.All[ai];
                    string st = party ? "green" : sim.ArmState(kv.Key, arm);
                    bool blink = st == "yellow" && Mathf.Repeat(t * 3, 1) < 0.25f;
                    for (int ci = 0; ci < 3; ci++)
                    {
                        var col = Cols[ci];
                        var rs = table[ai * 3 + ci]; if (rs == null) continue;
                        bool on = (col == "R" && st == "red") || (col == "Y" && st == "yellow" && !blink) || (col == "G" && st == "green");   // 结局全城绿灯常亮（11-27：闪的绿灯像“要变了”，和“畅通”不符）
                        var c = col == "R" ? Red : col == "Y" ? Yellow : Green;
                        foreach (var r in rs) { mpb.Clear(); mpb.SetColor(IdBase, on ? c : Off); mpb.SetColor(IdEmit, on ? c * (2.2f + night * 1.5f) : Color.black); r.SetPropertyBlock(mpb); }
                    }
                }
                // 顶上圆环：能换 = 白色亮；最短绿灯还没到 / 正在换 = 暗灰，亮度随进度爬升
                if (L != null)
                {
                    float prog = L.yellow > 0 || L.clear > 0 ? 0 : Mathf.Clamp01(L.green / Rules.MinGreen);
                    bool ready = sim.CanToggle(kv.Key);
                    var c = ready ? new Color(1, 0.97f, 0.88f) * (1.6f + 0.4f * Mathf.Sin(t * 4)) : Color.Lerp(new Color(0.15f, 0.14f, 0.18f), new Color(0.7f, 0.68f, 0.6f), prog);
                    foreach (var r in head.ring) { mpb.Clear(); mpb.SetColor(IdBase, ready ? Color.white : new Color(0.35f, 0.33f, 0.38f)); mpb.SetColor(IdEmit, c); r.SetPropertyBlock(mpb); }
                }
            }
            // ---------- 地面箭头 ----------
            foreach (var a in view.arrows)
            {
                string st = party ? "green" : sim.ArmState(a.node, a.arm);
                bool blocked = !party && sim.IsBlocked(a.node, a.arm);
                Color c = blocked ? Red : st == "green" ? Green : st == "yellow" ? Yellow : st == "red" ? Red : Color.white;
                float glow = st == "none" && !blocked ? 0.1f : 0.55f + 0.4f * night;
                mpb.Clear(); mpb.SetColor(IdBase, Color.Lerp(Color.white, c, st == "none" && !blocked ? 0 : 0.85f)); mpb.SetColor(IdEmit, c * glow); a.r.SetPropertyBlock(mpb);
            }
            // ---------- 警戒胶带 ----------
            foreach (var kv in tapes)
            {
                bool want = false; foreach (var h in sim.hands) if (h.arm == kv.Key) want = true;
                float k0 = kv.Value.k;
                kv.Value.k = Mathf.MoveTowards(k0, want ? 1 : 0, dt / (want ? 0.35f : 0.25f));
                if (!Mathf.Approximately(k0, kv.Value.k) || Time.frameCount < 3) Apply(kv.Value);
            }
            // ---------- 入夜 ----------
            Shader.SetGlobalVector("_CC_Beat", new Vector4(beatPos, bounce, Mathf.Clamp01((night - 0.2f) / 0.6f), 0));
            float lampOn = Mathf.Clamp01((night - 0.35f) * 3);
            for (int i = 0; i < view.globes.Count; i++)
            {
                var r = view.globes[i]; r.GetPropertyBlock(mpb);
                var bc = mpb.GetColor(IdBase); if (bc.a == 0) bc = Color.white;
                mpb.SetColor(IdEmit, bc * (lampOn * 2.6f)); r.SetPropertyBlock(mpb);
            }
            if (sun)
            {
                // 11-26 用户：城市太暗 → 入夜只做“霓虹傍晚”：主光最低 65%、带一点紫粉，环境光不压黑；夜的感觉靠窗灯 / 路灯 / 纸片月亮
                sun.intensity = Mathf.Lerp(sunDayI, sunDayI * 0.65f, night);
                sun.color = Color.Lerp(sunDay, new Color(1f, 0.82f, 0.8f), night);   // 暖粉傍晚（淡紫会把整座城染紫）
            }
            RenderSettings.ambientSkyColor = Color.Lerp(ambSky, ambSky * new Color(0.8f, 0.78f, 1.05f), night);
            RenderSettings.ambientEquatorColor = Color.Lerp(ambEq, ambEq * new Color(0.95f, 0.8f, 0.95f), night);
            RenderSettings.ambientGroundColor = Color.Lerp(ambGround, ambGround * 0.8f, night);
            // ---------- 节拍 ----------
            beatPos += dt * bpm / 60f;
        }
    }
}
