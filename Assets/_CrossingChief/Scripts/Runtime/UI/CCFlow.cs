// 一整局的流程（凡事有过程）：
//   标题：桌子上方浮起分层纸片拼贴的开始界面（CCTitleMenu：开始游戏 / 选择关卡 / 设置（含语言）/ 退出游戏）
//   选关：同一套浮空拼贴（三章手写章名 + 12 张撕纸关卡卡片 + 返回，CCTitleMenu.OpenSelect）
//   开局：城市从桌面上长出来（楼一栋栋弹起来，从中间往外）→ 关卡名卡片拍在城市上方 → 飞到左上角、两组计分弹出 → 车流开始（CCHud）
//   玩：后排两角浮着撕纸拼贴计分；手写字在出事的地方弹出来（砰！、该放行了！、绿波！、要堵死了！、救护车来了！）；桌边入口外排队的车显示 +N
//   结算：车流停住 → 计分飞散 → 城市上方拍下结算拼贴 + 星星一颗颗贴上去 + 胶带手写战绩 → 三块纸片按钮：下一关 / 重来 / 选关
// （11-26 旧的“城市后面的大涂鸦墙”连同墙上计分板、喷字已删除）
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CrossingChief
{
    public class CCFlow : MonoBehaviour
    {
        public CCGame game;
        public CityKit kit;
        public Transform eye;                                  // 玩家头（摄像机）
        public CCHandInput hands;                              // 头显手（编辑器为空 → 鼠标）
        public enum Mode { Title, Select, Intro, Play, Result, Finale }
        public Mode mode;

        [System.NonSerialized] Transform tableUI;                                     // 桌面上的小件（入口外排队 +N）
        readonly List<StickerButton> buttons = new List<StickerButton>();
        readonly Dictionary<string, QueueSign> queueSigns = new Dictionary<string, QueueSign>();

        /// 入口外排队的 +N：手写数字贴图（和计分同一套），白色，快堵死时红白闪；永远面朝玩家
        class QueueSign
        {
            public Transform root; readonly CityKit kit; string text = ""; readonly List<MeshRenderer> gs = new List<MeshRenderer>();
            public QueueSign(Transform parent, CityKit kit, string name) { this.kit = kit; root = new GameObject(name).transform; root.SetParent(parent, false); }
            int lastN = -1;
            /// 数字变了才拼新字符串（11-27 掉帧巡检：原来每帧每个入口拼一次）
            public void SetCount(int n, Color c) { if (n != lastN) { lastN = n; Set("+" + n, c); } else Set(text, c); }
            public void Set(string t, Color c)
            {
                if (t != text)
                {
                    foreach (var g in gs) if (g) Util.Kill(g.gameObject); gs.Clear();
                    const float h = 0.03f; var ws = new List<float>(); float total = 0;
                    foreach (var ch in t) { var tx = kit.Menu(ch == '+' ? "hud_d_plus" : "hud_d_" + ch); float w = tx ? h * tx.width / tx.height : h * 0.6f; if (ch == '+') w *= 0.8f; ws.Add(w); total += w * 0.8f; }
                    float x = -total / 2;
                    for (int i = 0; i < t.Length; i++)
                    {
                        var tx = kit.Menu(t[i] == '+' ? "hud_d_plus" : "hud_d_" + t[i]); if (!tx) continue;
                        var r = UIK.Sprite(root, "G" + i, tx, new Vector3(x + ws[i] * 0.4f, (i % 2) * 0.001f, 0), ws[i], Quaternion.Euler(0, 0, i % 2 == 0 ? -5 : 4), 3120);
                        gs.Add(r); x += ws[i] * 0.8f;
                    }
                    text = t;
                }
                foreach (var g in gs) if (g) g.sharedMaterial.SetColor("_Fill", c);
            }
        }
        float modeT;
        public CCTitleMenu titleMenu;
        public CCHud hud;                                      // 游戏中计分：后排两角的撕纸拼贴（方案 A，墙在开局 / 游戏中藏起来）
        public CCCoach coach;                                  // 手势教学（第 1 / 2 / 4 关第一次玩）
        public CCSky sky;
        public CCFinale finale;                                // 全部通关的结局（全城涂鸦派对）                                      // 纸片天空：太阳 → 夕阳 → 月亮，随一局的时间走
        public System.Action<Level> onLevel;                   // 开局前（头显：按这一关的底板大小选桌子方案）
        public float cityWait;                                 // onLevel 里设：城市等多少秒再长（头显：等垫板 / 工作台搭好），用一次清零
        public System.Action onNoLevel;                        // 回标题 / 选关（头显：收起垫板 / 工作台）

        /// 开始游戏 = 接着玩：最高通过关的下一关（全通了就停在最后一关）
        static int NextLevel() => Mathf.Clamp(Progress.Best() + 1, 1, Levels.All.Count);

        // ---------------- 生命周期 ----------------
        [System.NonSerialized] bool built;                    // 不参与序列化：进播放模式重载脚本时不能被保留，否则会跳过初始化
        /// 编辑器里（不进播放模式，截图 / 试玩工具直接调）Start 不会跑：第一次用到时自己补建
        void Ensure()
        {
            if (built) return;
            if (game == null) game = GetComponent<CCGame>() ?? GetComponentInParent<CCGame>() ?? Object.FindAnyObjectByType<CCGame>();
            if (game == null || kit == null) { kit = game ? game.kit : kit; }
            UIK.sticker = kit.stickerShader; UIK.fontZh = kit.fontZh; UIK.fontEn = kit.fontEn; UIK.noteZh = kit.noteZh; UIK.noteEn = kit.noteEn;
            game.autoStart = false;
            // 没指定眼睛（桌面试玩 / 编辑器里的头显场景）就用主相机：界面拼贴要正对真正看它的相机，
            // 否则按默认眼位朝向，分层的纸片和字从实际相机看会错开（11-26 用户：面板上的字不在面板上）
            if (eye == null && Application.isPlaying && Camera.main) eye = Camera.main.transform;
            tableUI = new GameObject("TableUI").transform; tableUI.SetParent(game.tableTop, false);
            titleMenu = gameObject.GetComponent<CCTitleMenu>() ?? gameObject.AddComponent<CCTitleMenu>();
            titleMenu.kit = kit; titleMenu.game = game; titleMenu.eye = eye; titleMenu.hands = hands;
            titleMenu.onPlay = () => StartLevel(NextLevel());
            titleMenu.onLevels = ToSelect;
            titleMenu.onLevel = StartLevel;
            titleMenu.onBack = ToTitle;
            hud = gameObject.GetComponent<CCHud>() ?? gameObject.AddComponent<CCHud>();
            hud.kit = kit; hud.game = game; hud.eye = eye;
            hud.onBeginPlay = () => { if (mode == Mode.Play) ShowPauseButton(); };   // 11-27：手眼 XR 游戏，界面里不放鼠标键盘说明（电脑试玩操作写在 README）
            coach = gameObject.GetComponent<CCCoach>() ?? gameObject.AddComponent<CCCoach>();
            coach.kit = kit; coach.game = game; coach.eye = eye;
            sky = gameObject.GetComponent<CCSky>() ?? gameObject.AddComponent<CCSky>();
            sky.kit = kit; sky.game = game; sky.eye = eye;
            finale = gameObject.GetComponent<CCFinale>() ?? gameObject.AddComponent<CCFinale>();
            finale.game = game; finale.hud = hud; finale.kit = kit; finale.home = ToTitle;
            finale.onButtons = bs => { foreach (var b in bs) buttons.Add(b); };
            built = true;
            Debug.Log($"[街口指挥家] 流程初始化：贴纸着色器 {(UIK.sticker ? UIK.sticker.name : "空")}，眼睛 {(eye ? eye.name : "无")}");
        }

        /// 头显：开始界面要按头的位置摆，等 CCXRBoot 确认头追踪到了再由它调用 ToTitle
        [System.NonSerialized] public bool waitForHead;

        void Start()
        {
            Ensure();
            if (!waitForHead) ToTitle();
        }

        Texture2D G(string key) => kit.GText(key, CCLang.Zh);

        void ClearUI()
        {
            // 离开标题时开始界面必须不在了（正常是按钮触发、先播收起动画；数字键直接开局时这里兜底）
            if (titleMenu && titleMenu.IsOpen) titleMenu.Hide();
            if (hud) hud.Clear();
            if (coach) coach.Clear();
            if (sky) sky.Clear();
            if (finale) finale.Stop();
            foreach (var b in buttons) if (b) Util.Kill(b.gameObject);
            buttons.Clear();
            paused = false; pauseBtn = null; pauseMenuBtns.Clear(); if (game && game.audioFx) game.audioFx.duck = 1;
            foreach (Transform t in tableUI) Util.Kill(t.gameObject);
            queueSigns.Clear();
        }

        // ---------------- 标题 ----------------
        public void ToTitle()
        {
            Ensure();
            mode = Mode.Title; modeT = 0; ClearUI();
            game.Clear(); onNoLevel?.Invoke();
            // 开始界面只有浮着的纸片菜单（公司署名在录音机的贴纸上）
            if (eye) titleMenu.eye = eye;
            titleMenu.Open();
        }

        // ---------------- 选关 ----------------
        public void ToSelect()
        {
            Ensure();
            mode = Mode.Select; modeT = 0; ClearUI();
            game.Clear(); onNoLevel?.Invoke();
            // 选关和开始界面同一套：浮在桌子上方的分层纸片拼贴（章名纸条 + 12 张关卡卡片 + 返回）
            if (eye) titleMenu.eye = eye;
            titleMenu.OpenSelect();
        }

        // ---------------- 开局 ----------------
        float introT0;                                             // 开局标题出来的时刻（城市搭好那一帧）
        public void StartLevel(int id)
        {
            Ensure();
            mode = Mode.Intro; modeT = 0; ClearUI();
            tableUI.gameObject.SetActive(true);
            game.Leave();                                          // 旧城市先离场（摘下来），下面 onLevel 挪桌面原点时它不跟着跳
            onLevel?.Invoke(Levels.All.Find(l => l.id == id) ?? Levels.All[0]);
            // 城市分帧搭（播放模式下要几帧到十几帧，城市一直隐藏着），搭好后再接着做下面这些
            float wait0 = Mathf.Max(cityWait, game.LeaveWait); cityWait = 0; float t0 = modeT;
            pendingIntro = false; playStage = 0; debugFinalePending = false;
            game.onLoaded = () => { game.onLoaded = null; if (mode == Mode.Intro) AfterLoad(Mathf.Max(0, wait0 - (modeT - t0))); };
            game.Begin(id);
        }

        /// 城市搭好以后：长出来（等旧城市收完 / 台子搭好）、开局标题、排队牌
        void AfterLoad(float wait)
        {
            introT0 = modeT;
            if (eye && game.cars) game.cars.eye = eye;
            game.paused = true;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            game.city.GetComponent<CityGrow>()?.Begin(wait);
            CCGame.LoadProf.Append("（长出准备 ").Append(sw.Elapsed.TotalMilliseconds.ToString("0.0")).Append("）");
            // 开局标题和排队牌下一帧再建（掉帧巡检：和显示城市挤在同一帧，头显上会超一帧的预算）。编辑器工具一次搭完时立刻建
            if (Application.isPlaying || CCGame.ForceAsync == true) pendingIntro = true; else IntroUI();
        }
        bool pendingIntro; public static double IntroMs; int playStage;

        void IntroUI()
        {
            introT0 = modeT;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var lv = game.sim.level;
            if (eye) hud.eye = eye;
            hud.Intro(lv);
            // 排队 +N 牌子：每个入口外侧（桌边）
            foreach (var sp in game.sim.spawners)
            {
                var p = game.sim.net.pieces[sp.piece].pts[0]; var (dx, dz) = Dir.V(sp.arm);
                var t = new QueueSign(tableUI, kit, "Queue_" + sp.id);
                t.root.position = game.ToWorld(p.x + dx * 0.04f, p.z + dz * 0.04f, 0.035f);
                queueSigns[sp.id] = t;
            }
            IntroMs = sw.Elapsed.TotalMilliseconds;
        }

        // ---------------- 结算 ----------------
        void ToResult()
        {
            mode = Mode.Result; modeT = 0;
            var s = game.sim; bool won = s.state == "won"; int stars = s.Stars();
            if (won) Progress.Save(s.level.id, stars);
            if (won && s.level.id == Levels.All.Count)
            {
                // 最后一关通关：不走普通结算，进全城涂鸦派对（城市留着，计分收起）
                mode = Mode.Finale; modeT = 0;
                hud.Leave(); hud.ClosePauseButton(); if (pauseBtn) buttons.Remove(pauseBtn); pauseBtn = null;
                coach.Clear();
                tableUI.gameObject.SetActive(false);
                if (eye) hud.eye = eye;
                finale.Begin();
                return;
            }
            hud.Leave();
            hud.ClosePauseButton(); if (pauseBtn) buttons.Remove(pauseBtn); pauseBtn = null;
            coach.Clear(); sky.Leave();
            tableUI.gameObject.SetActive(false);                // 结算时入口外的排队 +N 收掉
            game.audioFx?.Play(won ? "sfx_win" : "sfx_lose", game.tableTop.position + Vector3.up * 0.2f, won ? 0.8f : 0.65f);   // 11-28：输的时候常和撞车声同一刻，压低一点
            string why = s.loseReason == "crash" ? CCLang.T("撞太多了", "Too many crashes") : s.loseReason == "jam" ? CCLang.T("堵死了", "Gridlock") : s.loseReason == "timeout" ? CCLang.T("时间到了", "Time's up") : "";
            // 战绩分两行写在胶带便条上（中文用全角间隔，像手写清单，不用一长串）
            string stats = CCLang.T($"放行 {s.passed}　撞车 {s.crashes}\n平均等 {s.AvgWait():0.0} 秒　最大连击 {s.bestCombo}",
                                    $"passed {s.passed} · crashes {s.crashes}\navg wait {s.AvgWait():0.0}s · best combo {s.bestCombo}");
            int next = s.level.id + 1;
            System.Action onNext = won && next <= Levels.All.Count ? () => StartLevel(next) : (System.Action)null;
            if (eye) hud.eye = eye;
            var bs = hud.Result(won, stars, stats, won ? "" : why, onNext, () => StartLevel(s.level.id), ToTitle);   // 11-27 用户：游戏中的“选择关卡”改成回首页
            foreach (var b in bs) { b.gameObject.SetActive(false); buttons.Add(b); }
        }

        /// 自查用：直接演全部通关的结局（在第 12 关城市里），不用真打完
        public void DebugFinale()
        {
            // 预览：存档里还没有星数时，壁画按满星（36/36）演，不改真实存档
            int total = 0; for (int i = 1; i <= Levels.All.Count; i++) total += Progress.Stars(i);
            finale.starsOverride = total == 0 ? Levels.All.Count * 3 : -1;
            // 已经在第 12 关城市里（真实通关就是这样）：直接演；否则先开第 12 关，等城市分帧搭好再演
            if (game.sim != null && game.sim.level.id == Levels.All.Count && !game.Loading && mode != Mode.Title && mode != Mode.Select) FinaleNow();
            else { StartLevel(Levels.All.Count); debugFinalePending = true; }
        }
        bool debugFinalePending;
        void FinaleNow()
        {
            debugFinalePending = false;
            mode = Mode.Finale; modeT = 0; game.paused = true;
            hud.Clear(); coach.Clear(); tableUI.gameObject.SetActive(false);
            if (eye) hud.eye = eye;
            finale.Begin();
        }

        // ---------------- 暂停（11-26 用户：游戏中要有暂停按钮） ----------------
        bool paused; StickerButton pauseBtn; readonly List<StickerButton> pauseMenuBtns = new List<StickerButton>();
        public bool Paused => paused;
        static bool XRDevice => UnityEngine.XR.XRSettings.isDeviceActive && !Application.isEditor;

        void ShowPauseButton()
        {
            if (pauseBtn) buttons.Remove(pauseBtn);
            pauseBtn = hud.PauseButton(Pause);
            if (pauseBtn) buttons.Add(pauseBtn);
        }

        /// 暂停：规则层和计时停住，城市上方拍出“暂停”拼贴 + 继续 / 重来 / 首页，音乐压低
        public void Pause()
        {
            if (mode != Mode.Play || paused) return;
            paused = true; game.paused = true;
            if (game.audioFx) game.audioFx.duck = 0.35f;
            hud.ClosePauseButton(); if (pauseBtn) buttons.Remove(pauseBtn); pauseBtn = null;
            int id = game.sim.level.id;
            var bs = hud.PauseMenu(Resume, () => StartLevel(id), ToTitle);
            pauseMenuBtns.Clear(); pauseMenuBtns.AddRange(bs); buttons.AddRange(bs);
        }

        public void Resume()
        {
            if (!paused) return;
            paused = false; game.paused = false;
            if (game.audioFx) game.audioFx.duck = 1;
            foreach (var b in pauseMenuBtns) buttons.Remove(b);
            pauseMenuBtns.Clear();
            hud.ClosePauseMenu();
            ShowPauseButton();
        }

        void Keys()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current; if (kb == null) return;
            // Esc / P 只给编辑器调试用（玩家用手捏暂停按钮）
            if (Application.isEditor && mode == Mode.Play && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)) { if (paused) Resume(); else Pause(); }
            // F：直接看全部通关的结局（编辑器调试用，任何画面都能按）
            if (Application.isEditor && kb.fKey.wasPressedThisFrame && mode != Mode.Finale) DebugFinale();
        }

        // ---------------- 每帧 ----------------
        void Update()
        {
            if (!Application.isPlaying) return;
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            modeT += dt;
            // 播放模式下菜单自己 Update；编辑器工具推进时由这里代为推进
            if (!Application.isPlaying && titleMenu) titleMenu.Tick(dt);
            if (!Application.isPlaying && hud) hud.Tick(dt, game.sim);
            if (!Application.isPlaying && coach) coach.Tick(dt);
            if (!Application.isPlaying && sky) sky.Tick(dt);
            if (!Application.isPlaying && finale) finale.Tick(dt);
            if (Application.isPlaying) Keys();
            switch (mode)
            {

                case Mode.Intro:
                    if (game.Loading || game.city == null) break;     // 城市还在分帧搭
                    if (debugFinalePending) { FinaleNow(); break; }
                    if (pendingIntro) { pendingIntro = false; IntroUI(); break; }
                    var grow = game.city.GetComponent<CityGrow>();
                    if ((grow == null || grow.Done) && modeT - introT0 > 2.6f) { mode = Mode.Play; modeT = 0; game.paused = false; hud.IntroToPlay(game.sim.level); if (eye) { coach.eye = eye; sky.eye = eye; } playStage = 1; }
                    break;
                case Mode.Play:
                    // 开打后纸天空、教学各晚一帧建（掉帧巡检：和标题起飞挤在同一帧，头显上会超预算）
                    if (playStage == 1) { sky.Begin(); playStage = 2; }
                    else if (playStage == 2) { coach.Begin(game.sim.level); playStage = 0; }
                    UpdateQueueSigns();
                    if (game.sim.state != "play") { game.paused = true; ToResult(); }
                    break;
                case Mode.Result:
                    // 星星拍完（约 1.5 秒）再放出按钮，一块块弹上来
                    for (int k = 0; k < buttons.Count; k++)
                        if (buttons[k] && !buttons[k].gameObject.activeSelf && modeT > 1.7f + k * 0.12f) { buttons[k].gameObject.SetActive(true); game.audioFx?.Play("sfx_drop", buttons[k].transform.position, 0.3f, 1.3f); }
                    break;
            }
            Buttons();
        }

        void UpdateQueueSigns()
        {
            var s = game.sim;
            foreach (var sp in s.spawners)
            {
                if (!queueSigns.TryGetValue(sp.id, out var t)) continue;
                t.root.gameObject.SetActive(sp.pending > 0);
                t.SetCount(sp.pending, sp.pending >= Rules.JamPending ? (Mathf.Repeat(Time.time * 3, 1) < 0.5f ? new Color(1, 0.3f, 0.35f) : Color.white) : Color.white);
                if (eye) { var d = t.root.position - eye.position; d.y = 0; if (d.sqrMagnitude > 1e-6f) t.root.rotation = Quaternion.LookRotation(d.normalized); }
            }
        }

        // 规则事件 → 涂鸦字弹出（CCGame 转发）
        public void OnEvents(List<SimEvent> evs)
        {
            if (mode != Mode.Play) return;
            coach.OnEvents(evs);
            foreach (var e in evs)
            {
                switch (e.t)
                {
                    case "crash": Pop("bonk", game.ToWorld(e.x, e.z, 0.1f), 0.2f, 1.8f); break;   // 11-27：停 1.2 → 1.8 s   // 11-26 加强：13 → 20 cm，停 1.2 s，压在爆炸星上
                    case "hint": { var k = e.arm.Split(':'); var n = game.sim.net.nodes[k[0]]; Pop("letgo", game.ToWorld(n.x, n.z, 0.09f), 0.16f, 1.2f); break; }
                    // 第一次生气按喇叭：车上方弹“嘀嘀！”（之后每隔几秒再按，只让表情弹，不再弹字，免得满屏字）
                    case "honk": if (e.first) { var q = game.sim.CarPos(e.car); Pop("honk", game.ToWorld(q.x, q.z, 0.1f), 0.12f, 0.9f); } break;
                    case "wave": { var q = game.sim.CarPos(e.car); Pop("greenwave", game.ToWorld(q.x, q.z, 0.07f), 0.14f, 0.9f); break; }
                    // 堵车 / 救护车：在出事的那个入口上方弹（原来贴在城市最后面的旧墙位置，又小又远，看不出是哪里）
                    case "jamWarn": Pop("jam", EntryWorld(e.entry, 0.09f), 0.22f, 1.6f); break;
                    case "ambWarn": Pop("siren", EntryWorld(e.entry, 0.09f), 0.22f, 1.6f); break;
                }
            }
        }

        /// 入口外侧（桌边、排队牌那个位置）的世界坐标；找不到入口就用城市中心上方
        Vector3 EntryWorld(string entry, float h)
        {
            foreach (var sp in game.sim.spawners)
            {
                if (sp.id != entry) continue;
                var p = game.sim.net.pieces[sp.piece].pts[0]; var (dx, dz) = Dir.V(sp.arm);
                return game.ToWorld(p.x + dx * 0.02f, p.z + dz * 0.02f, h);
            }
            return game.tableTop.position + Vector3.up * (CityBuilder.Y0 + h);
        }

        void Pop(string key, Vector3 at, float width, float hold)
        {
            // 新的马克笔手写字（和标题同一套）；按字高定大小（短词不会显得特别大），宽度封顶
            var tex = kit.Menu($"pop_{key}_{(CCLang.Zh ? "zh" : "en")}");
            if (tex == null) { GraffitiPop.Spawn(game.city.transform, G(key), at, width, hold, kit.stickerShader, eye); return; }
            // 字高：砰！最大；警告类（堵死 / 救护车）次之，要一眼注意到；提示类（该放行 / 绿波）小一点
            float h = key == "bonk" ? 0.062f : key == "jam" || key == "siren" ? 0.058f : 0.046f;
            GraffitiPop.Spawn(game.city.transform, tex, at, Mathf.Min(h * tex.width / tex.height, 0.22f), hold, kit.stickerShader, eye);
        }

        // ---------------- 按钮：头显捏 / 编辑器鼠标点 ----------------
        void Buttons()
        {
            if (buttons.Count == 0) return;
            if (hands != null && !CCHandInput.Sim)
            {
                for (int s = 0; s < 2; s++)
                {
                    var h = hands.hands[s]; if (!h.tracked) continue;
                    foreach (var b in buttons) if (b && b.gameObject.activeInHierarchy) b.Hover(Mathf.Clamp01(1 - Vector3.Distance(h.pinchPoint, b.transform.position) / 0.1f));
                    if (hands.pinchDown[s]) foreach (var b in buttons.ToList()) if (b && b.TryPress(h.pinchPoint)) return;
                }
                // 眼睛看着按钮 + 任意一只手捏（结算按钮浮在城市上方，伸手够不着时用；和开始界面同一套）
                if (Physics.Raycast(hands.Gaze, out var gh, 5f))
                {
                    var gb = gh.collider.GetComponent<StickerButton>();
                    if (gb && gb.gameObject.activeInHierarchy) { gb.Hover(1); if (hands.pinchDown[0] || hands.pinchDown[1]) gb.Press(); }
                }
                return;
            }
            var ms = UnityEngine.InputSystem.Mouse.current; var cam = Camera.main;
            if (ms == null || cam == null) return;
            var ray = cam.ScreenPointToRay(ms.position.ReadValue());
            if (Physics.Raycast(ray, out var hit, 10))
            {
                var b = hit.collider.GetComponent<StickerButton>();
                if (b) { b.Hover(1); if (ms.leftButton.wasPressedThisFrame) b.Press(); }
            }
        }
    }

    /// 存档：每关最好的星数
    public static class Progress
    {
        // 编辑器不在播放状态时（截图 / 自测工具在跑）只记在内存里，不写磁盘：
        // 11-26 测试机器人把存档打到了第 12 关、教学也被标成已学会，用户在 Unity 里点“开始游戏”直接进最后一关
        public static bool Volatile => Application.isEditor && !Application.isPlaying;
        static readonly System.Collections.Generic.Dictionary<int, int> mem = new System.Collections.Generic.Dictionary<int, int>();
        public static int Stars(int id) { if (Volatile && mem.TryGetValue(id, out var v)) return v; try { return PlayerPrefs.GetInt("cc_stars_" + id, 0); } catch { return 0; } }
        public static int Best() { int b = 0; for (int i = 1; i <= 12; i++) if (Stars(i) > 0) b = i; return b; }
        public static void Save(int id, int stars)
        {
            if (stars <= Stars(id)) return;
            if (Volatile) { mem[id] = stars; return; }
            try { PlayerPrefs.SetInt("cc_stars_" + id, stars); PlayerPrefs.Save(); } catch { }
        }
        /// 清空存档（星数 + 教学）
        public static void ResetAll() { mem.Clear(); try { for (int i = 1; i <= 12; i++) PlayerPrefs.DeleteKey("cc_stars_" + i); PlayerPrefs.Save(); } catch { } CCCoach.ResetAll(); }
    }
}
