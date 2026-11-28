// 一局游戏的总控：桌面 → 城市 → 规则层 → 车 / 城市表现 → 输入（手）。
// 规则层每帧按固定步长推进（1/60 s），表现层每帧插值跟随。
// 输入：IHands（PICO 手势 / 编辑器鼠标模拟 / 自动机器人），坐标都换成规则平面 (x, z)。
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CrossingChief
{
    public interface IHands
    {
        /// 两只手：规则平面坐标 + 离桌面高度 + 是否平放（挡车）；捏的动作通过回调
        void Poll(CCGame g, float dt);
    }

    public class CCGame : MonoBehaviour
    {
        public CityKit kit;
        public int levelId = 1;
        public bool autoBot;                                   // 自动打（测试 / 演示）
        public System.Action<Sim, float, BotMem> bot = (s, d, m) => Bots.Human(s, d, m);
        public Transform tableTop;                             // 桌面原点（城市中心）

        public static List<string> DebugEvents;               // 编辑器巡检用（CCPerfAudit），平时是 null 不记
        public Sim sim; public CityView city; public CityFx fx; public CarView cars; public CCAudio audioFx;
        public IHands hands;
        public CCFlow flow;                                    // 有流程时：规则事件也转给它（弹涂鸦字）
        public bool autoStart = true, paused;                  // paused：城市长出来 / 结算时规则层不走
        readonly BotMem botMem = new BotMem();
        float acc;

        /// 城市“背景层”压饱和 / 收明暗的全局参数（x 降饱和、y 明暗收拢比例、z 收拢目标亮度、w 车边缘高光）。
        /// 以前只在编辑器里设，真机上是 0 —— 编辑器看到的城市比真机灰。现在运行时也设同一个值。
        /// 11-26 用户：城市太暗、要涂鸦氛围 → 不再降饱和 / 收明暗（x、y 归零），车边缘高光保留（车有白描边，不会被城市淹没）。
        public static readonly Vector4 Calm = new Vector4(0f, 0f, 0.5f, 0.35f);

        void Awake()
        {
            Shader.SetGlobalVector("_CC_Calm", Calm);
            if (Application.isPlaying) { var gh = gameObject.GetComponent<HandGhost>() ?? gameObject.AddComponent<HandGhost>(); gh.game = this; }   // 手的剪影（头显 / 电脑都用）
            if (Application.isPlaying) EnsureAudio();             // 11-28 用户：开局（开始界面）就要有背景音乐 —— 原来第一关开打才创建声音，开始界面 / 选关页一片安静、按钮也没声
        }
        /// 声音（背景音乐 + 音效池）：一启动就建，开始界面就有音乐（2 秒淡入）。editor = true 给编辑器自查工具用（不进播放模式也能记声音日志）
        public void EnsureAudio(bool editor = false)
        {
            if (audioFx != null || (!Application.isPlaying && !editor) || kit == null) return;
            var go = new GameObject("Audio"); go.transform.SetParent(transform, false); go.SetActive(false);
            audioFx = go.AddComponent<CCAudio>(); audioFx.musicDay = kit.musicDay; audioFx.musicNight = kit.musicNight; audioFx.clips = kit.sfx;
            go.SetActive(true);
        }

        void Start()
        {
            // 编辑器 / 桌面试玩也跑一遍开机预热（同一套流程，便于发现报错；头显上由 CCXRBoot 在头追踪就绪后启动）
            if (Application.isPlaying && !(UnityEngine.XR.XRSettings.isDeviceActive && !Application.isEditor) && Camera.main) CCPrewarm.Begin(this, Camera.main);
            if (autoStart) Begin(levelId);
        }

        /// 清掉城市（回到标题 / 选关时桌上是空的）：不是一下子没了，走 CityLeave 的离场过程
        public void Clear() => Leave();

        readonly List<CityLeave> leaving = new List<CityLeave>();
        /// 旧城市还要多久收完（新城市 / 新台子等它）
        public float LeaveWait { get { float w = 0; foreach (var l in leaving) if (l) w = Mathf.Max(w, l.Left); return w; } }

        /// 当前城市开始离场（车是城市的子物体，一起收）；从桌面原点上摘下来，之后挪桌面原点它不跟着动
        public void Leave()
        {
            if (building != null) { if (building.view) Util.Kill(building.view.gameObject); building = null; buildingSim = null; }
            finishing = 0;   // 还没搭完就换关：半成品直接丢（它一直是隐藏的）
            if (city) { leaving.Add(CityLeave.Begin(city)); CityFx.RestoreDay(); }
            city = null; cars = null; fx = null; sim = null;
        }

        /// 分帧搭城市（11-27 掉帧巡检）：播放模式下默认开；编辑器工具一次搭完。ForceAsync 给自查工具强制指定
        public static bool? ForceAsync;
        CityBuilder.BuildJob building; Sim buildingSim;
        public bool Loading => building != null || finishing > 0;
        public int LastBuildFrames { get; private set; }
        public System.Action onLoaded;                             // 城市搭好（分帧时晚几帧；一次搭完时立刻）

        public void Begin(int id)
        {
            levelId = id;
            Leave();
            var lv = Levels.All.Find(l => l.id == id) ?? Levels.All[0];
            if (tableTop == null) tableTop = transform;
            bool async = ForceAsync ?? Application.isPlaying;
            buildingSim = new Sim(lv);
            building = CityBuilder.Start(tableTop, buildingSim.net, kit, (int)lv.seed, async);
            if (!async) { building.Step(); FinishBegin(); }
            // 播放模式：从下一帧起在 Tick 里每帧搭一点（点按钮这一帧已经有旧城市离场、清界面等事，不再挤）；搭完的下一帧再 FinishBegin
        }

        void FinishBegin()
        {
            sim = buildingSim; city = building.view; LastBuildFrames = building.frames; building = null; buildingSim = null;
            var lv = sim.level;
            var sw = System.Diagnostics.Stopwatch.StartNew(); LoadProf.Clear();
            city.gameObject.SetActive(true);                       // 显示城市；CityGrow 在这一帧就把它缩到 0（onLoaded → CCFlow.AfterLoad），看不到整城闪一下
            LoadProf.Append("激活 ").Append(sw.Elapsed.TotalMilliseconds.ToString("0.0")).Append("；"); sw.Restart();
            bool split = Application.isPlaying || ForceAsync == true;
            CityFx.Deferred = split;
            fx = city.gameObject.AddComponent<CityFx>(); fx.Init(city, sim, kit);
            LoadProf.Append("城市表现 ").Append(sw.Elapsed.TotalMilliseconds.ToString("0.0")).Append("；"); sw.Restart();
            cars = new GameObject("Cars").AddComponent<CarView>(); cars.transform.SetParent(city.transform, false);
            cars.puffMat = kit.puffMat; cars.splatMat = kit.splatMat; cars.Init(sim, kit);
            cars.sfx = (n, p, v, pi) => { if (audioFx) audioFx.Play(n, p, v, pi); };
            LoadProf.Append("车 ").Append(sw.Elapsed.TotalMilliseconds.ToString("0.0")).Append("；"); sw.Restart();
            finishing = split ? 1 : 0;                             // 分帧：剩下的胶带 + 烟团池下一帧再做
            city.gameObject.AddComponent<CityGrow>();
            LoadProf.Append("长出组件 ").Append(sw.Elapsed.TotalMilliseconds.ToString("0.0")).Append("；"); sw.Restart();
            botMem.hold.Clear(); botMem.holdOrder.Clear(); acc = 0;
            if (hands == null) hands = new MouseHands();
            if (Application.isPlaying) EnsureAudio();
            onLoaded?.Invoke();
            LoadProf.Append("流程接续 ").Append(sw.Elapsed.TotalMilliseconds.ToString("0.0")).Append("；");
        }
        int finishing;
        /// 开局收尾第二帧：建完剩下的胶带、预建烟团池
        void FinishMore()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (fx && !fx.TapesDone) fx.FinishTapes();
            if (cars) cars.PrewarmPuffs(60);
            finishing = 0;
            LoadProf.Append("【下一帧】胶带 + 烟团池 ").Append(sw.Elapsed.TotalMilliseconds.ToString("0.0")).Append("；");
        }
        public static readonly System.Text.StringBuilder LoadProf = new System.Text.StringBuilder();   // 掉帧巡检：搭完那一帧各部分耗时

        void Update()
        {
            if (!Application.isPlaying) return;
            var kb = Keyboard.current;
            if (kb != null)
            {
                // 编辑器调试：数字键 1–9、0、-、= 选第 1–12 关；空格切换自动打；R 重开
                var keys = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key, kb.digit5Key, kb.digit6Key, kb.digit7Key, kb.digit8Key, kb.digit9Key, kb.digit0Key, kb.minusKey, kb.equalsKey };
                for (int i = 0; i < keys.Length; i++) if (keys[i].wasPressedThisFrame) { if (flow) flow.StartLevel(i + 1); else Begin(i + 1); }
                if (kb.spaceKey.wasPressedThisFrame) autoBot = !autoBot;
                if (kb.rKey.wasPressedThisFrame) { if (flow) flow.StartLevel(levelId); else Begin(levelId); }
            }
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            for (int i = leaving.Count - 1; i >= 0; i--) if (!leaving[i] || !leaving[i].Tick(dt)) leaving.RemoveAt(i);
            if (building != null) { if (building.Done) FinishBegin(); else building.Step(); return; }
            if (finishing > 0) { FinishMore(); return; }
            if (sim == null) return;
            if (!paused)
            {
                if (!autoBot) hands?.Poll(this, dt);
                acc += dt;
                while (acc >= 1 / 60f)
                {
                    acc -= 1 / 60f;
                    if (autoBot) bot(sim, 1 / 60f, botMem);
                    sim.Step(1 / 60f);
                    var evs = sim.DrainEvents();
                    if (DebugEvents != null) foreach (var e in evs) DebugEvents.Add(e.t);   // 掉帧巡检用：这一帧发生了哪些事
                    cars.OnEvents(evs);
                    if (audioFx) audioFx.OnEvents(evs, this);
                    if (flow) flow.OnEvents(evs);
                }
            }
            var lv = sim.level;
            fx.night = Mathf.Min(1, lv.night * (0.35f + 0.65f * Mathf.Min(1, sim.t / lv.time)));
            cars.Tick(dt); fx.Tick(dt);
            if (audioFx) audioFx.SetNight(fx.night);
        }

        /// 世界坐标 → 规则平面
        public (float x, float z) ToRule(Vector3 world) { var l = city.transform.InverseTransformPoint(world); return (l.x, -l.z); }
        public Vector3 ToWorld(float x, float z, float y = 0) => city.transform.TransformPoint(new Vector3(x, y, -z));
    }

    /// 编辑器里用鼠标模拟一只手（11-27 改：拎起的车跟着鼠标走；画出手的剪影）：
    ///   左键按住路面 = 手掌按在路上（挡车）；右键点红绿灯 = 捏一下换向；
    ///   中键按住车（或 Shift + 左键，触控板用）= 拎起，拖到别处松开 = 放下。
    /// 手按在鼠标射线上对应的高度（悬停 6 cm / 按着 3 cm / 捏 6 cm），所以剪影正好在光标下面。
    public class MouseHands : IHands
    {
        Car lifted; bool liftByShift; Transform anchor; float pinchFlash;
        public void Poll(CCGame g, float dt)
        {
            var cam = Camera.main; var ms = Mouse.current; if (cam == null || ms == null || g.city == null) return;
            var kb = Keyboard.current; bool shift = kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
            var ray = cam.ScreenPointToRay(ms.position.ReadValue());
            var up = g.city.transform.up; var y0 = g.city.transform.TransformPoint(new Vector3(0, CityBuilder.Y0, 0));
            bool At(float h, out Vector3 p) { var pl = new Plane(up, y0 + up * h); p = default; if (!pl.Raycast(ray, out float d)) return false; p = ray.GetPoint(d); return true; }
            if (!At(0.03f, out var press)) { g.sim.SetHands(); return; }
            var (x, z) = g.ToRule(press);
            bool onBoard = Mathf.Abs(x) < g.sim.net.bx + 0.06f && Mathf.Abs(z) < g.sim.net.bz + 0.06f;

            // 拎车：中键 / Shift + 左键按在车上
            if (lifted == null && (ms.middleButton.wasPressedThisFrame || (shift && ms.leftButton.wasPressedThisFrame)))
            {
                At(0.02f, out var carH);
                lifted = g.cars.NearestCar(carH, 0.035f);
                if (lifted != null && !g.sim.LiftCar(lifted.id)) lifted = null;
                liftByShift = lifted != null && !ms.middleButton.wasPressedThisFrame;
                pinchFlash = 0.5f;
            }
            At(0.06f, out var hold);
            if (lifted != null)
            {
                if (anchor == null) anchor = new GameObject("MouseLiftAnchor").transform;
                g.cars.liftTarget = anchor;
                anchor.position = hold - up * 0.022f;                     // 和头显一致：车挂在捏合点下方 2.2 cm
                bool released = liftByShift ? !ms.leftButton.isPressed : ms.middleButton.wasReleasedThisFrame || !ms.middleButton.isPressed;
                if (released)
                {
                    var (dx, dz) = g.ToRule(hold);                          // 放在看到的车的正下方（车挂在捏合点下面），和头显一致
                    if (!g.sim.DropCar(lifted.id, dx, dz)) g.sim.DropCar(lifted.id, dx, dz, true);
                    lifted = null; pinchFlash = 0.2f;
                }
            }

            // 挡车：左键按住（拎着车 / 按着 Shift 时不算）
            bool pressing = lifted == null && !shift && ms.leftButton.isPressed;
            g.sim.SetHands(new HandInput { x = x, z = z, h = 0.03f, active = pressing });

            // 换灯：右键点灯头附近（离射线 4 cm 内最近的灯）
            Vector3? lightHead = null;
            if (ms.rightButton.wasPressedThisFrame)
            {
                string best = null; float bd = 0.04f;
                foreach (var kv in g.city.lights)
                {
                    var head = kv.Value.root.position + up * PicoHandsHead(kv.Value);
                    float d = Vector3.Cross(ray.direction, head - ray.origin).magnitude;
                    if (d < bd) { bd = d; best = kv.Key; lightHead = head; }
                }
                if (best != null) g.sim.ToggleLight(best);
                pinchFlash = 0.5f;
            }

            // 手的剪影
            pinchFlash -= dt;
            var ghost = HandGhost.Instance;
            if (ghost != null && onBoard)
            {
                var fwd = Vector3.ProjectOnPlane(cam.transform.forward, up); if (fwd.sqrMagnitude < 1e-6f) fwd = g.city.transform.forward;
                var rot = Quaternion.LookRotation(fwd.normalized, up);
                Vector3[] j; Color col;
                if (lifted != null || pinchFlash > 0)
                {
                    var p = lifted != null ? hold : lightHead ?? hold;
                    j = HandGhost.Synth(HandGhost.Shape.Pinch, p, rot); col = HandGhost.Pink;
                    ghost.Pose(1, j, col, lifted != null ? 0.5f : 1f); return;
                }
                else if (pressing)
                {
                    j = HandGhost.Synth(HandGhost.Shape.Flat, press, rot);
                    col = g.sim.hands.Length > 0 && g.sim.hands[0].arm != null ? HandGhost.Lime : HandGhost.Idle;
                }
                else { j = HandGhost.Synth(HandGhost.Shape.Hover, hold, rot); col = HandGhost.Idle; }
                ghost.Pose(1, j, col);
            }
        }

        static float PicoHandsHead(CityView.LightHead h)
        {
            float top = float.MinValue; foreach (var r in h.root.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y);
            return Mathf.Max(0.02f, top - h.root.position.y - 0.02f);
        }
    }
}
