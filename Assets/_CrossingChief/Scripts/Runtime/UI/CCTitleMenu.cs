// 开始界面：浮在桌子上方的分层纸片拼贴（定稿效果图 ArtSource/Cover/concept_1125/封面效果_中文.png / 英文.png）。
// 分层规则（用户定）：不能全在一层，也不能每块纸一层 —— 按组分四层，同组共享深度、组内只错开几毫米：
//   0 背景撕纸（格子布 / 网点 / 报纸 / 白纸 / 闪电） → 1 标题 + 副标题纸条 → 2 道具（录音机带公司标志贴纸、喷漆罐、哨子、爆炸星） → 3 按钮
// 每一件的影子投在后一组的纸面上（左上前方来光），深度差越大影子离得越远 —— 层次靠它读出来。
// 按钮：开始游戏 / 选择关卡 / 设置 / 退出游戏；换语言在“设置”里（中文 / ENGLISH / 返回）。
// 交互：眼睛看着（没有眼动就用头的朝向）+ 捏一下；或者手直接碰到按钮捏；编辑器里鼠标点。
// 凡事有过程：出场 背景撕开 → 标题拍上 → 道具弹出 → 按钮滑入；离开时按钮先走、背景最后收。
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public class CCTitleMenu : MonoBehaviour
    {
        public CityKit kit;
        public CCGame game;
        public Transform eye;
        public CCHandInput hands;
        public Action onPlay, onLevels, onBack;
        public Action<int> onLevel;

        // 菜单整体宽度（米）；坐标都用它的倍数写
        public const float W = 0.62f;
        // 每组离背景多远（负数 = 朝玩家）
        static readonly float[] GroupZ = { 0f, -0.04f, -0.07f, -0.105f };
        // 光从左上前方来：影子往右下落，落多远 = 深度差 × 这个比例
        static readonly Vector2 ShadowDir = new Vector2(0.32f, -0.45f);

        class Piece
        {
            public string key, tex;
            public int group, idx;
            public Transform t;
            public MeshRenderer face, shadow;
            public Material faceMat, shadowMat;
            public Vector3 home;
            public float rot, width, height, delay;
            public Action act;
            public BoxCollider col;
            public float hover, press, appear, selected;
            public bool leaving, dim;
            public readonly List<Material> extra = new List<Material>();     // 挂在这一件上的小件（卡片上的编号 / 关名 / 星星），跟着一起淡入淡出
        }

        readonly List<Piece> pieces = new List<Piece>();
        Transform root;
        float clock;
        bool closing; float closeT; Action afterClose;
        bool inSettings;
        Piece hovered;
        float pendingT = -1; Action pending;

        // ---------------- 打开 / 关闭 ----------------
        public void Open()
        {
            Clear();
            if (root == null) { root = new GameObject("MenuRoot").transform; root.SetParent(transform, false); }
            Place();
            clock = 0; closing = false; inSettings = false; pending = null; pendingT = -1;
            BuildStatic();
            BuildButtons(false, 0.75f);
            Sfx("sfx_spray", 0.35f);
        }

        /// 选关页（和开始界面同一套分层纸片）：背景撕纸 → 三章章名纸条 → 12 张关卡卡片（纸片 + 手写编号 + 手写关名 + 星星贴纸）→ 返回
        public void OpenSelect()
        {
            Clear();
            if (root == null) { root = new GameObject("MenuRoot").transform; root.SetParent(transform, false); }
            Place();
            clock = 0; closing = false; inSettings = false; pending = null; pendingT = -1;
            Add("back", "menu_back", 0, 0.02f, -0.02f, 1.22f, 0f, 0f);
            // 三章：第一章 6 关（两列三行），第二、三章各 3 关（一列）；列中心
            float[] cx = { -0.32f, 0.08f, 0.38f };
            for (int c = 1; c <= 3; c++)
            {
                var ct = kit.Menu($"hud_ch{c}_{L}");
                if (ct) Add($"ch{c}", ct.name, 1, cx[c - 1] + (c == 1 ? 0 : 0.0f), 0.29f - (c - 1) * 0.012f, Mathf.Min(c == 1 ? 0.42f : 0.3f, 0.09f * ct.width / ct.height), (c - 2) * 2.5f, 0.15f + c * 0.06f);
            }
            int best = Progress.Best();
            foreach (var lv in Levels.All)
            {
                int c = lv.chapter, k = lv.id - (c == 1 ? 1 : c == 2 ? 7 : 10);
                float x = c == 1 ? cx[0] + (k % 2 == 0 ? -0.1f : 0.1f) : cx[c - 1];
                float y = c == 1 ? 0.16f - (k / 2) * 0.155f : 0.16f - k * 0.155f;
                float rot = ((lv.id * 37) % 11) - 5;
                int id = lv.id;
                // 纸色按关名的颜色挑撞色（关名手写字按 粉 / 黄 / 青 / 淡紫 轮换）：同色字压同色纸会看不见
                int nc = (lv.id - 1) % 4;                                   // 0 粉 1 黄 2 青 3 淡紫
                string[][] ok = { new[] { "hud_p_cyan", "hud_p_yellow" }, new[] { "hud_p_magenta", "hud_p_cyan" }, new[] { "hud_p_magenta", "hud_p_yellow" }, new[] { "hud_p_yellow", "hud_p_cyan" } };
                var paper = ok[nc][(lv.id / 4) % 2];
                var p = Add($"lv{id}", paper, 3, x, y, 0.2f, rot, 0.35f + lv.id * 0.045f, () => Choose(() => onLevel?.Invoke(id)));
                if (p == null) continue;
                // 卡片上的小件（坐标 = 卡片自身，米）：左边大号手写编号，右边手写关名，下面三颗星
                float cw = p.width, chh = p.height;
                var nt = kit.Menu($"hud_name_{L}_{lv.id:00}");
                int stars = Progress.Stars(lv.id);
                bool longName = nt && (float)nt.width / nt.height > 3.2f;   // 英文长名（TWO CROSSINGS 这类）放不进右半张卡
                if (!longName)
                {
                    // 短名：左边大号编号，右上关名，右下三颗星
                    // 字图四周留了阴影边距（约 15%），实际字比贴图框小一圈 → 关名按框高 0.66 排
                    Digit(p, lv.id.ToString(), new Vector2(-cw * 0.28f, chh * 0.02f), chh * 0.6f);
                    if (nt) Child(p, nt, new Vector2(cw * 0.14f, chh * 0.12f), Mathf.Min(cw * 0.62f, chh * 0.66f * nt.width / nt.height), 0);
                    for (int st = 0; st < 3; st++) Star(p, st < stars, new Vector2(cw * (0.04f + st * 0.1f), -chh * 0.26f), chh * 0.22f, (st - 1) * -10f);
                }
                else
                {
                    // 长名：上半 = 小编号（左）+ 三颗星（右），下半 = 关名横跨整张卡
                    Digit(p, lv.id.ToString(), new Vector2(-cw * 0.27f, chh * 0.2f), chh * 0.44f);
                    for (int st = 0; st < 3; st++) Star(p, st < stars, new Vector2(cw * (0.08f + st * 0.1f), chh * 0.2f), chh * 0.24f, (st - 1) * -10f);
                    Child(p, nt, new Vector2(0, -chh * 0.2f), Mathf.Min(cw * 0.84f, chh * 0.4f * nt.width / nt.height), -2f);
                }
                p.dim = false;
            }
            Add("back_btn", $"menu_btn_back_{L}", 3, 0.45f, -0.25f, 0.19f, 6f, 1.0f, () => Choose(onBack));
            Sfx("sfx_spray", 0.35f);
        }

        /// 卡片上的一张小贴图（排在这一组所有纸片上面画）
        MeshRenderer Child(Piece p, Texture2D tx, Vector2 xy, float width, float rot, Color? fill = null)
        {
            // 排在所有纸片之后画（同组纸片的队列是 3000 + 组×10 + 2 + 序号，序号到 12 会超过 +9 —— 第 8 关以后的卡片内容曾被自己的纸盖住）
            var r = UIK.Sprite(p.t, "C_" + tx.name, tx, new Vector3(xy.x, xy.y, -0.0015f), width, Quaternion.Euler(0, 0, rot), 3090);
            if (fill.HasValue) r.sharedMaterial.SetColor("_Fill", fill.Value);
            p.extra.Add(r.sharedMaterial);
            return r;
        }

        void Star(Piece p, bool on, Vector2 xy, float size, float rot)
        {
            var tx = kit.Menu(on ? "hud_star_on" : "hud_star_off"); if (tx) Child(p, tx, xy, size, rot);
        }

        /// 手写数字（每个字符一张贴图，和计分同一套），白色填充染成深紫，压在彩色纸片上
        void Digit(Piece p, string text, Vector2 center, float h)
        {
            var ws = new List<float>(); float total = 0;
            foreach (var ch in text) { var t = kit.Menu("hud_d_" + ch); float w = t ? h * t.width / t.height : h * 0.6f; ws.Add(w); total += w * 0.8f; }
            float x = center.x - total / 2;
            for (int i = 0; i < text.Length; i++)
            {
                var t = kit.Menu("hud_d_" + text[i]); if (!t) continue;
                Child(p, t, new Vector2(x + ws[i] * 0.4f, center.y + (i % 2 == 0 ? 0.001f : -0.001f)), ws[i], i % 2 == 0 ? -4f : 3f, Color.white);
                x += ws[i] * 0.8f;
            }
        }

        /// 收起再执行 then（按钮先走、背景最后）
        public void Close(Action then)
        {
            if (closing) return;
            closing = true; closeT = 0; afterClose = then;
        }

        public bool IsOpen => root != null && pieces.Count > 0 && !closing;

        /// 不经过收起动画直接拿掉（流程从别处跳走时：数字键选关、重来等）
        public void Hide() { Clear(); closing = false; afterClose = null; pending = null; }

        void Clear()
        {
            foreach (var p in pieces) if (p.t) { Util.Kill(p.t.gameObject); if (p.shadow) Util.Kill(p.shadow.gameObject); }
            pieces.Clear(); hovered = null;
        }

        /// 摆位：玩家正前方 0.75 m、比眼睛低 0.1 m，正面对着头（在桌子上方）
        void Place()
        {
            Vector3 head = eye ? eye.position : new Vector3(0, 1.55f, -0.75f);
            Vector3 fwd = eye ? eye.forward : Vector3.forward;
            Vector3 pos;
            if (UnityEngine.XR.XRSettings.isDeviceActive)
            {
                // 头显：只取水平朝向，放在平视略低处（玩家刚戴上时低头看桌子，菜单也不会钻进桌子里）
                fwd.y = 0; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
                pos = head + fwd * 0.75f + Vector3.down * 0.1f;
            }
            else
            {
                // 电脑上（桌面试玩 / 编辑器）：相机是往下看桌子的，沿相机真实朝向摆，菜单正好在画面中间
                pos = head + fwd.normalized * 0.75f;
            }
            root.position = pos;
            root.rotation = Quaternion.LookRotation(pos - head, Vector3.up);
        }

        // ---------------- 搭建 ----------------
        string L => CCLang.Zh ? "zh" : "en";

        void BuildStatic()
        {
            Add("back", "menu_back", 0, 0f, -0.01f, 1.16f, 0f, 0.00f);
            if (CCLang.Zh)
            {
                Add("title", "menu_title_zh", 1, 0.03f, 0.21f, 0.88f, -2f, 0.22f);
                Add("strip", "menu_prop_strip_zh", 1, -0.07f, -0.015f, 0.36f, 2.5f, 0.38f);
            }
            else
            {
                Add("title", "menu_title_en", 1, 0.03f, 0.155f, 0.78f, -2f, 0.22f);
                Add("strip", "menu_prop_strip_en", 1, -0.15f, -0.055f, 0.34f, 2.5f, 0.38f);
            }
            AddBoombox(0.45f);
            // 全部 12 关通关过：标题左上角拍一个皇冠贴纸（11-27 结局）
            if (Progress.Best() >= Levels.All.Count) Add("crown", "hud_crown", 2, -0.38f, 0.33f, 0.1f, -18f, 0.45f);
            Add("spray", "menu_prop_spray", 2, -0.02f, -0.1f, 0.085f, -14f, 0.5f);
            Add("whistle", "menu_prop_whistle", 2, -0.21f, -0.13f, 0.13f, 14f, 0.55f);
            Add("star1", "menu_prop_star1", 2, -0.31f, -0.01f, 0.09f, 8f, 0.6f);
            Add("star2", "menu_prop_star2", 2, 0.42f, 0.05f, 0.07f, -10f, 0.62f);
        }

        // 录音机 + 公司署名。11-26 用户：标志压在录音机上的白卡片“位置不合适、不自然” →
        // 署名改成封面下沿正中一条撕边牛皮纸胶带（Tools/cc_logo_tape.py：标志原色 + 署名印在胶带上），像独立演出海报底下的出品条；
        // 录音机去掉那张留给标志的空白贴纸，右喇叭补完整。胶带宽 0.3 W，标志字高和原来差不多，头显里能读清。署名分中英，切语言时只换胶带。
        void AddBoombox(float delay)
        {
            if (!pieces.Exists(p => p.key == "boombox" && !p.leaving)) Add("boombox", "menu_prop_boombox", 2, 0.22f, -0.075f, 0.36f, -3f, delay);
            Add("logo", $"menu_logo_{L}", 2, 0.03f, -0.335f, 0.3f, -3f, delay + 0.18f);
        }

        void BuildButtons(bool settings, float delay0)
        {
            inSettings = settings;
            if (!settings)
            {
                // 按钮压在拼贴下沿上（一半在纸上、一半探出去），不在下面另起一排
                Add("play", $"menu_btn_play_{L}", 3, -0.2f, -0.235f, 0.36f, 5f, delay0, () => Choose(onPlay));
                Add("levels", $"menu_btn_levels_{L}", 3, 0.09f, -0.215f, 0.27f, 4f, delay0 + 0.07f, () => Choose(onLevels));
                Add("settings", $"menu_btn_settings_{L}", 3, 0.37f, -0.19f, 0.2f, 3f, delay0 + 0.14f, () => SwapButtons(true));
                Add("quit", $"menu_btn_quit_{L}", 3, 0.33f, -0.285f, 0.27f, 7f, delay0 + 0.21f, () => Choose(Quit));
            }
            else
            {
                var zh = Add("lang_zh", "menu_prop_lang_zh", 3, -0.15f, -0.215f, 0.16f, -4f, delay0, () => SetLang(true));
                var en = Add("lang_en", "menu_prop_lang_en", 3, 0.07f, -0.215f, 0.21f, 3f, delay0 + 0.07f, () => SetLang(false));
                Add("back_btn", $"menu_btn_back_{L}", 3, 0.36f, -0.27f, 0.21f, 6f, delay0 + 0.14f, () => SwapButtons(false));
                MarkLang(zh, en);
            }
        }

        void MarkLang(Piece zh, Piece en)
        {
            // 当前语言那张往前翘起，另一张颜色压暗一点
            if (zh != null) { zh.selected = CCLang.Zh ? 1 : 0; zh.dim = !CCLang.Zh; }
            if (en != null) { en.selected = CCLang.Zh ? 0 : 1; en.dim = CCLang.Zh; }
        }

        Piece Add(string key, string tex, int group, float x, float y, float width, float rot, float delay, Action act = null)
        {
            var tx = kit ? kit.Menu(tex) : null;
            if (tx == null) { Debug.LogWarning("缺少菜单贴图 " + tex); return null; }
            var p = new Piece { key = key, tex = tex, group = group, rot = rot, delay = delay, act = act };
            p.idx = pieces.FindAll(q => q.group == group).Count;
            float aspect = (float)tx.width / tx.height;
            p.width = width * W; p.height = p.width / aspect;
            // 同组的件只错开几毫米（后加的在前）
            p.home = new Vector3(x * W, y * W, GroupZ[group] - p.idx * 0.003f);

            p.t = new GameObject("Menu_" + key).transform; p.t.SetParent(root, false);
            p.face = UIK.Sprite(p.t, "Face", tx, Vector3.zero, p.width, null, 3000 + group * 10 + 2 + p.idx);
            p.faceMat = p.face.sharedMaterial; p.faceMat.SetFloat("_Glow", 1f);

            // 影子：贴在后一组的纸面上（背景组没有后一层，投一个很淡的落影浮在房间里）
            var sh = kit.Menu(tex + "_sh");
            if (sh != null)
            {
                p.shadow = UIK.Sprite(root, "Shadow_" + key, sh, Vector3.zero, p.width, null, group == 0 ? 2990 : 3000 + (group - 1) * 10 + 8);
                p.shadowMat = p.shadow.sharedMaterial;
                p.shadowMat.SetColor("_Tint", group == 0 ? new Color(0.05f, 0.03f, 0.08f, 0.22f) : new Color(0.1f, 0.04f, 0.14f, 0.5f));
            }
            if (act != null)
            {
                p.col = p.t.gameObject.AddComponent<BoxCollider>();
                p.col.size = new Vector3(p.width * 0.92f, p.height * 0.9f, 0.02f);
            }
            pieces.Add(p);
            Pose(p);
            return p;
        }

        // ---------------- 按钮动作 ----------------
        void Choose(Action a)
        {
            if (pending != null || closing) return;
            pending = () => Close(a); pendingT = 0.18f;
        }

        void SwapButtons(bool toSettings)
        {
            if (pending != null || closing) return;
            pending = () =>
            {
                foreach (var p in pieces) if (p.group == 3) { p.leaving = true; if (p.col) p.col.enabled = false; }
                BuildButtons(toSettings, clock + 0.25f);
            };
            pendingT = 0.15f;
        }

        void SetLang(bool zh)
        {
            if (pending != null || closing) return;
            if (CCLang.Zh == zh) return;
            pending = () =>
            {
                CCLang.Zh = zh;
                // 标题、副标题、返回按钮跟着换：旧的飞走，新的拍上来
                foreach (var p in pieces) if (p.key == "title" || p.key == "strip" || p.key == "logo" || p.group == 3) { p.leaving = true; if (p.col) p.col.enabled = false; }
                float d = clock + 0.2f;
                if (CCLang.Zh) { Add("title", "menu_title_zh", 1, 0.03f, 0.21f, 0.88f, -2f, d); Add("strip", "menu_prop_strip_zh", 1, -0.07f, -0.015f, 0.36f, 2.5f, d + 0.12f); }
                else { Add("title", "menu_title_en", 1, 0.03f, 0.155f, 0.78f, -2f, d); Add("strip", "menu_prop_strip_en", 1, -0.15f, -0.055f, 0.34f, 2.5f, d + 0.12f); }
                AddBoombox(d + 0.16f);
                BuildButtons(true, d + 0.2f);
            };
            pendingT = 0.15f;
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Sfx(string name, float vol, float pitch = 1f)
        {
            if (game != null && game.audioFx != null && root != null) game.audioFx.Play(name, root.position, vol, pitch);
        }

        // ---------------- 每帧 ----------------
        void Update()
        {
            if (!Application.isPlaying) return;
            Tick(Time.deltaTime);
        }

        public void Tick(float dt)
        {
            if (root == null || pieces.Count == 0) return;
            clock += dt;
            if (pending != null) { pendingT -= dt; if (pendingT <= 0) { var a = pending; pending = null; a(); } }
            if (closing)
            {
                closeT += dt;
                if (closeT > 0.75f)
                {
                    Clear(); closing = false;
                    var a = afterClose; afterClose = null; a?.Invoke();
                    return;
                }
            }
            else Input();

            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                var p = pieces[i];
                bool gone;
                Animate(p, dt, out gone);
                if (gone) { Util.Kill(p.t.gameObject); if (p.shadow) Util.Kill(p.shadow.gameObject); pieces.RemoveAt(i); }
            }
        }

        void Animate(Piece p, float dt, out bool gone)
        {
            gone = false;
            float target;
            if (closing)
            {
                // 收起：按钮先走（0），道具（0.1），标题（0.2），背景最后（0.3）
                float start = (3 - p.group) * 0.1f;
                target = closeT < start ? 1 : 0;
                p.appear = Mathf.MoveTowards(p.appear, target, dt / 0.3f);
            }
            else if (p.leaving)
            {
                p.appear = Mathf.MoveTowards(p.appear, 0, dt / 0.22f);
                if (p.appear <= 0) gone = true;
            }
            else
            {
                // 出场：到点后 0.35 秒内拍上来（带一点回弹）
                float k = Mathf.Clamp01((clock - p.delay) / 0.35f);
                if (k > 0 && p.appear == 0) Sfx(p.group == 0 ? "sfx_spray" : "sfx_drop", p.group == 0 ? 0.3f : 0.18f, 1.2f + p.group * 0.1f);
                p.appear = k;
            }
            bool isHover = hovered == p && !closing && !p.leaving;
            p.hover = Mathf.MoveTowards(p.hover, isHover ? 1 : 0, dt * 6);
            p.press = Mathf.MoveTowards(p.press, 0, dt * 5);
            Pose(p);
        }

        static float BackOut(float x) { x = Mathf.Clamp01(x); const float s = 1.9f; x -= 1; return 1 + x * x * ((s + 1) * x + s); }

        void Pose(Piece p)
        {
            float e = BackOut(p.appear);
            float lift = Mathf.Max(p.hover, p.selected * 0.6f);
            // 呼吸：每组相位不同，只动 1–2 毫米（大家一起晃会像一块板）
            float bob = Mathf.Sin(clock * 1.4f + p.group * 1.7f + p.idx) * 0.0016f;
            // 标题跟节拍（88 BPM）轻轻一顿
            float beat = p.group == 1 ? Mathf.Pow(Mathf.Max(0, Mathf.Cos(clock * Mathf.PI * 88f / 60f)), 12) * 0.012f : 0;

            var pos = p.home + new Vector3(0, bob, 0);
            pos.z += (1 - Mathf.Clamp01(p.appear)) * -0.06f - lift * 0.022f + p.press * 0.012f;
            float scale = Mathf.LerpUnclamped(0.55f, 1f, e) * (1 + lift * 0.05f + beat - p.press * 0.08f);
            float rot = p.rot + (1 - Mathf.Clamp01(p.appear)) * (p.idx % 2 == 0 ? -18f : 18f) + Mathf.Sin(clock * 0.9f + p.idx * 2.1f) * 0.6f;
            p.t.localPosition = pos;
            p.t.localRotation = Quaternion.Euler(0, 0, rot);
            p.t.localScale = Vector3.one * Mathf.Max(0.001f, scale);
            float a = Mathf.Clamp01(p.appear * 1.6f);
            p.faceMat.SetFloat("_Alpha", a);
            foreach (var m in p.extra) if (m) m.SetFloat("_Alpha", a);
            p.faceMat.SetColor("_Tint", p.dim ? new Color(0.72f, 0.72f, 0.78f, 1) : Color.white);

            if (p.shadow)
            {
                // 影子落在后一组的纸面上：深度差 × 光方向；抬起来时深度差变大，影子跑远、变淡
                float behindZ = p.group == 0 ? 0.03f : GroupZ[p.group - 1] - 0.0006f;
                float gap = behindZ - pos.z;
                var sp = new Vector3(pos.x + ShadowDir.x * gap, pos.y + ShadowDir.y * gap, behindZ);
                p.shadow.transform.localPosition = sp;
                p.shadow.transform.localRotation = Quaternion.Euler(0, 0, rot);
                // 影子直接挂在菜单根上（不跟着本体的父节点缩放），所以要自己乘上宽高
                float ss = Mathf.Max(0.001f, scale) * (1 + gap * 0.6f);
                p.shadow.transform.localScale = new Vector3(p.width * ss, p.height * ss, 1);
                p.shadowMat.SetFloat("_Alpha", a * Mathf.Lerp(1f, 0.7f, lift));
            }
        }

        // ---------------- 输入 ----------------
        void Input()
        {
            if (hands == null) hands = CCHandInput.Instance;          // 头显场景里没手动连线时自己找
            if (eye == null && Camera.main) eye = Camera.main.transform;
            Piece hit = null;
            bool click = false;
            if (hands != null && !CCHandInput.Sim)
            {
                // 1) 手直接碰到按钮（捏合点在按钮跟前）
                for (int s = 0; s < 2 && hit == null; s++)
                {
                    var h = hands.hands[s]; if (!h.tracked) continue;
                    var near = Nearest(h.pinchPoint, 0.045f);
                    if (near != null) { hit = near; click = hands.pinchDown[s]; }
                }
                // 2) 眼睛看着 + 任意一只手捏
                if (hit == null && Physics.Raycast(hands.Gaze, out var gh, 5f))
                {
                    hit = Find(gh.collider);
                    if (hit != null) click = hands.pinchDown[0] || hands.pinchDown[1];
                }
            }
            else
            {
                var ms = UnityEngine.InputSystem.Mouse.current; var cam = Camera.main;
                if (ms != null && cam != null && Physics.Raycast(cam.ScreenPointToRay(ms.position.ReadValue()), out var mh, 10f))
                {
                    hit = Find(mh.collider);
                    click = hit != null && ms.leftButton.wasPressedThisFrame;
                }
            }
            if (hit != hovered && hit != null) Sfx("sfx_tick", 0.3f, 1.2f);          // 11-28：悬停嘀降调（原来 1.6 倍 ≈ 3.3 kHz）
            hovered = hit;
            if (click && hit != null && hit.act != null && pending == null)
            {
                hit.press = 1;
                Sfx("sfx_drop", 0.6f, 1.1f);
                hit.act();
            }
        }

        Piece Find(Collider c)
        {
            if (c == null) return null;
            foreach (var p in pieces) if (p.col == c && !p.leaving && p.appear > 0.9f) return p;
            return null;
        }

        Piece Nearest(Vector3 point, float within)
        {
            Piece best = null; float bd = within;
            foreach (var p in pieces)
            {
                if (p.col == null || !p.col.enabled || p.leaving || p.appear < 0.9f) continue;
                float d = Vector3.Distance(point, p.col.ClosestPoint(point));
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        /// 编辑器截图 / 自检用：把出场动画直接推到 t 秒
        public void Advance(float seconds, float step = 1 / 60f)
        {
            for (float t = 0; t < seconds; t += step) Tick(step);
        }

        /// 编辑器自检：让某个按钮处于“看着它”的状态
        public void DebugHover(string key)
        {
            hovered = pieces.Find(p => p.key == key);
        }

        public bool Has(string key) => pieces.Exists(p => p.key == key && !p.leaving);
        public string TexOf(string key) => pieces.Find(p => p.key == key && !p.leaving)?.tex;
        public int CountDup() { var seen = new HashSet<string>(); int d = 0; foreach (var p in pieces) if (!p.leaving && !seen.Add(p.key)) d++; return d; }

        public string DebugPress(string key)
        {
            var p = pieces.Find(q => q.key == key && !q.leaving);
            if (p == null || p.act == null) return "没有按钮 " + key;
            p.press = 1; p.act(); return "按下 " + key;
        }
    }
}
