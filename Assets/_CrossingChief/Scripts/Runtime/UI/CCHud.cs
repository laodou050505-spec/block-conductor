// 游戏中计分（用户 11-25 选定方案 A，效果图 ArtSource/HUD/concept/A）：拆掉城市后面的大墙，
// 计分改成两小组撕纸拼贴，浮在城市后排左 / 右两个角的楼顶上方，正对玩家眼睛；城市中间和前面全部空出来（手在前面挡车、捏灯）。
//   左组：关卡标签（胶带纸条）+ 倒计时（手写数字）+ 秒表涂鸦
//   右组：放行 已放 / 目标（手写数字）+ 小车涂鸦；撞车三格（撞一次盖一个红叉章）；拎车（小手贴纸 × 剩余次数，本关能拎才出现）
// 每组内部三层（纸底 / 中间件 / 前面的数字和贴纸），层间 1.2 cm、影子落在后一层上 —— 和开始界面同一套分层做法，只是小一号。
// 凡事有过程：开局关卡名先在城市中央上方拍出来 → 停一下 → 飞到左上角缩成关卡标签；数字变了那一位弹一下；撞车红叉“啪”地盖上；
// 最后 10 秒数字变红、秒表抖；结算时两组飞散收掉。
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CrossingChief
{
    public class CCHud : MonoBehaviour
    {
        public CityKit kit;
        public CCGame game;
        public Transform eye;

        // 计分组的颜色（手写数字只染白色填充，深紫描边不变）
        static readonly Color Yellow = new Color(1f, 0.86f, 0.18f), Pink = new Color(1f, 0.25f, 0.62f), Cyan = new Color(0.25f, 0.85f, 1f), Lilac = new Color(0.82f, 0.6f, 1f), Hot = new Color(1f, 0.3f, 0.3f);
        const float Layer = 0.012f;                       // 组内层间距（米）
        static readonly Vector2 ShadowDir = new Vector2(0.32f, -0.45f);

        Transform left, right, intro;
        Digits timer, passed, lifts, honks;
        int lastSec = -1, lastPassedN = -1, lastLifts = -1, lastHonks = -1; string timerText, passedText, liftsText, honksText;
        readonly List<MeshRenderer> slots = new List<MeshRenderer>(), stamps = new List<MeshRenderer>();
        Transform stopwatch, liftGroup;
        TextMeshPro tag;
        float clock, introT = -1, flyT = -1, shake, leaveT = -1;
        int shownCrash, lastPassed = -1;
        Vector3 introFrom, introTo; Quaternion introRotFrom; float introScaleTo;

        class Pop { public Transform t; public Vector3 s; public float k; }
        readonly List<Pop> pops = new List<Pop>();

        // ---------------- 搭建 ----------------
        public void Clear()
        {
            foreach (var t in new[] { left, right, intro, result, resultBtns, pauseBtnGroup, pauseGroup, pauseBtns, finMural, finCredit, finBtns }) if (t) Util.Kill(t.gameObject);
            pauseBtnGroup = pauseGroup = pauseBtns = finMural = finCredit = finBtns = null;
            foreach (var o in outs) if (o.t) Util.Kill(o.t.gameObject); outs.Clear();
            result = resultBtns = null; resultLater.Clear(); resultT = -1;
            left = right = intro = null; slots.Clear(); stamps.Clear(); pops.Clear();
            timer = passed = lifts = honks = null; tag = null; introT = flyT = leaveT = -1; shownCrash = 0; lastPassed = -1;
            timerText = passedText = liftsText = honksText = null; rightPending = null;
        }

        /// 计分组悬在哪：城市后排的角，比最高的楼再高一截；朝向玩家
        Vector3 Corner(float side)
        {
            float w = game.city ? game.city.boardW : 1f, d = game.city ? game.city.boardD : 0.66f;
            var local = new Vector3(side * (w / 2 - 0.13f), CityBuilder.Y0 + 0.2f, d / 2 - 0.06f);
            return game.tableTop.TransformPoint(local);
        }
        Quaternion Face(Vector3 at)
        {
            // 没有头显（电脑试玩）：相机固定俯视，纸片跟画面平面对齐；朝相机“位置”摆的话，画面角落里的纸片会显得歪斜转角（11-26）
            if (eye && !UnityEngine.XR.XRSettings.isDeviceActive && Application.isPlaying) return Quaternion.LookRotation(eye.forward, eye.up);
            var e = eye ? eye.position : game.tableTop.position + new Vector3(0, 0.62f, -0.78f);
            return Quaternion.LookRotation(at - e, Vector3.up);
        }
        float Scale(Vector3 at)
        {
            // 离眼睛越远越大一点，保证数字视角高度大致不变（基准 1 m）
            var e = eye ? eye.position : game.tableTop.position + new Vector3(0, 0.62f, -0.78f);
            return Mathf.Clamp(Vector3.Distance(at, e), 0.7f, 1.6f);
        }

        static TextMeshPro Ink(TextMeshPro t) { t.fontMaterial.renderQueue = 3140; return t; }
        /// 胶带上的短标签：一行、自动缩放填满胶带
        /// 写在胶带 / 纸片上的手写字：挂在组上，位置和角度跟着纸片，排字框按纸片真实尺寸（米）扣掉边距。
        /// 不能挂在纸片四边形下面 —— 四边形是按宽高非等比缩放的，字会被拉宽（11-26 查出胶带上的字被横向拉了 2.8 倍）。
        static TextMeshPro OnPaper(MeshRenderer paper, string text, float maxSize = 0.3f, bool oneLine = true, float roll = 1.5f, float margin = 0.16f, Rect? uvLimit = null)
        {
            // 11-27：按纸片的可写区域排（PaperSafe），整块居中、四周留边距；不再按贴图外框扣百分比（撕边毛边会让字压到纸边）
            var t = UIK.Note(paper.transform.parent, "Ink_" + paper.name, text, Vector3.zero, maxSize, 1, 1, 0);
            t.characterSpacing = CCLang.Zh ? 6 : 2;
            t.fontMaterial.renderQueue = 3140;
            UIK.FitPaper(t, paper, paper.name, maxSize, !oneLine, roll, margin, uvLimit);
            return t;
        }

        Transform Group(string name, Vector3 at)
        {
            var t = new GameObject(name).transform; t.SetParent(transform, false);
            t.position = at; t.rotation = Face(at); t.localScale = Vector3.one * Scale(at);
            return t;
        }

        /// 一张纸片 / 贴纸 + 它的影子（影子落在 behind 层的纸面上）
        MeshRenderer Piece(Transform parent, string tex, Vector2 xy, int layer, float width, float rot, Color? fill = null)
        {
            var tx = kit.Menu(tex); if (tx == null) { Debug.LogWarning("缺少计分贴图 " + tex); return null; }
            float z = -layer * Layer;
            var r = UIK.Sprite(parent, tex, tx, new Vector3(xy.x, xy.y, z), width, Quaternion.Euler(0, 0, rot), 3100 + layer * 4 + 2);
            if (fill.HasValue) r.sharedMaterial.SetColor("_Fill", fill.Value);
            var sh = kit.Menu(tex + "_sh");
            if (sh && layer > 0)
            {
                float gap = Layer;
                var s = UIK.Sprite(parent, tex + "_sh", sh, new Vector3(xy.x + ShadowDir.x * gap, xy.y + ShadowDir.y * gap, z + gap - 0.0005f), width * 1.03f, Quaternion.Euler(0, 0, rot), 3100 + (layer - 1) * 4 + 3);
                s.sharedMaterial.SetColor("_Tint", new Color(0.1f, 0.04f, 0.14f, 0.45f));
                s.transform.SetParent(r.transform, true);
            }
            return r;
        }

        public System.Action onBeginPlay;
        /// 一次建完（编辑器工具 / 没有开局标题时）
        public void BeginPlay(Level lv) { BeginPlayLeft(lv); BeginPlayRight(lv); }
        // 11-27 掉帧巡检：整套计分界面一帧建完要 8 ms（Mac，头显约 3 倍）→ 标题飞到角上那一帧先建左组，下一帧再建右组
        //（两组本来就是从 0 弹出来的，右组晚 0.25 秒，分两帧看不出差别）
        Level rightPending;
        void BeginPlayLeft(Level lv)
        {
            Clear();
            // ---- 左组：纸底（洋红网点 + 一角格子布）→ 关卡标签 + 秒表 → 倒计时数字
            left = Group("HUD_Left", Corner(-1));
            Piece(left, "hud_p_magenta", new Vector2(0, -0.005f), 0, 0.2f, -4f);
            Piece(left, "hud_p_tartan", new Vector2(-0.085f, 0.03f), 0, 0.055f, 12f);
            var tape = Piece(left, "hud_p_tape", new Vector2(-0.045f, 0.045f), 1, 0.085f, -6f);
            tag = OnPaper(tape, CCLang.T($"第 {lv.id} 关", $"LEVEL {lv.id}"));
            stopwatch = Piece(left, "hud_p_stopwatch", new Vector2(0.08f, -0.025f), 2, 0.05f, 8f).transform;
            timer = new Digits(this, left, new Vector2(-0.015f, -0.02f), 2, 0.052f, Yellow);
            // 喇叭计数（11-27：等太久生气按喇叭要看得见；超过 2 次就拿不到 3 星 → 变红弹一下）
            Piece(left, "hud_p_yellow", new Vector2(0.01f, -0.1f), 0, 0.14f, 3f);
            Piece(left, "hud_horn", new Vector2(-0.03f, -0.098f), 2, 0.055f, -6f);
            honks = new Digits(this, left, new Vector2(0.035f, -0.102f), 2, 0.036f, Pink);

            Pop0(left, 0.1f);
        }

        void BeginPlayRight(Level lv)
        {
            rightPending = null;
            // ---- 右组：纸底（青色网点 + 报纸）→ 小车、撞车格、小手 → 放行数字
            right = Group("HUD_Right", Corner(1));
            Piece(right, "hud_p_cyan", new Vector2(0, 0.005f), 0, 0.21f, 3f);
            Piece(right, "hud_p_news", new Vector2(-0.095f, 0.042f), 0, 0.06f, -12f);
            Piece(right, "hud_p_yellow", new Vector2(0.005f, -0.045f), 0, 0.2f, -2f);
            Piece(right, "hud_p_car", new Vector2(0.088f, 0.04f), 2, 0.05f, -6f);
            passed = new Digits(this, right, new Vector2(-0.015f, 0.022f), 2, 0.05f, Pink);
            for (int i = 0; i < Rules.MaxCrashes; i++)
            {
                var b = Piece(right, "hud_p_box", new Vector2(-0.072f + i * 0.033f, -0.04f), 1, 0.031f, (i - 1) * 4f);
                slots.Add(b);
                var x = Piece(right, "hud_p_xstamp", new Vector2(-0.072f + i * 0.033f, -0.04f), 2, 0.036f, (i * 37 % 20) - 10f);
                x.gameObject.SetActive(false); stamps.Add(x);
            }
            if (lv.lifts > 0)
            {
                liftGroup = new GameObject("Lift").transform; liftGroup.SetParent(right, false);
                Piece(liftGroup, "hud_p_hand", new Vector2(0.05f, -0.042f), 1, 0.04f, 10f);
                lifts = new Digits(this, liftGroup, new Vector2(0.092f, -0.046f), 2, 0.032f, Yellow);
            }
            // 两组从小弹出来（左组在 BeginPlayLeft 里已经加了）
            Pop0(right, 0.25f);
            Sfx("sfx_drop", 0.4f, 1.2f);
            onBeginPlay?.Invoke();                         // 计分组建好之后流程再放暂停按钮 / 操作便条（BeginPlay 开头的 Clear 会清掉更早建的）
        }

        void Pop0(Transform t, float delay) { var p = new Pop { t = t, s = t.localScale, k = -delay / 0.35f }; t.localScale = Vector3.one * 0.0001f; pops.Add(p); }

        // ---------------- 开局：关卡名拍在城市中央上方 → 飞到左上角 ----------------
        public void Intro(Level lv)
        {
            Clear();
            var at = game.tableTop.TransformPoint(new Vector3(0, CityBuilder.Y0 + 0.2f, -0.06f));
            intro = Group("HUD_Intro", at);
            // 11-27：黄纸 0.38 → 0.48 m，提示有两三行的高度（原来挤在关卡名下面一条，长句只能缩到 4–5 mm）；其余几片按比例外移
            var paperY = Piece(intro, "hud_p_yellow", new Vector2(0, -0.01f), 0, 0.48f, -3f);
            Piece(intro, "hud_p_cyan", new Vector2(0.205f, 0.115f), 0, 0.11f, 9f);        // 11-27：从黄纸下半挪到右上角（下半要写提示）
            Piece(intro, "hud_p_tartan", new Vector2(-0.18f, 0.085f), 0, 0.075f, 14f);
            var tape = Piece(intro, "hud_p_tape", new Vector2(-0.1f, 0.12f), 1, 0.13f, -6f);
            OnPaper(tape, CCLang.T($"第 {lv.id} 关", $"LEVEL {lv.id}"));
            // 关卡名：生成的马克笔手写字贴图（和标题同一套），没有就退回字体
            var nameTex = kit.Menu($"hud_name_{(CCLang.Zh ? "zh" : "en")}_{lv.id:00}");
            MeshRenderer nameR = null;
            if (nameTex) nameR = Piece(intro, nameTex.name, new Vector2(0f, 0.055f), 2, Mathf.Min(0.3f, 0.1f * nameTex.width / nameTex.height), -2f);
            else { var name = Ink(UIK.Label(intro, "Name", CCLang.T(lv.name), new Vector3(0, 0.03f, -Layer * 2), 0.6f, Color.white, Quaternion.Euler(0, 0, -2), TextAlignmentOptions.Center, 0.3f)); name.outlineWidth = 0.28f; name.outlineColor = new Color32(52, 22, 90, 255); }
            // 提示：手写便条字，靠左、排在纸片的版心里（左右各留 3 cm），略歪 —— 像有人随手写在纸上的，不居中堆字
            // 字贴在黄纸面上（离纸 0.8 mm）：原来浮在纸前 2.4 cm，视线一斜字就滑出纸片（11-26 用户反馈）
            // 11-27：提示排在黄纸可写区里、关卡名下沿以下（留 6 mm），整块居中、四周留边距
            if (paperY)
            {
                // 11-27 用户：字排得偏下 → “关卡名 + 提示”当成一个整体，在黄纸可写区里上下左右居中。
                // ①先按“可写区高度 − 关卡名可见高 − 间距”给提示排字；②再把两者一起平移，让整体中心 = 纸面可写区中心。
                var pt = paperY.transform; float ph = pt.localScale.y;
                var safe = PaperSafe.Of("hud_p_yellow");
                float nameVis = nameR ? nameR.transform.localScale.y * (CCLang.Zh ? 0.84f : 0.72f) : 0;   // 关卡名贴图上下各有约 8%（中）/ 14%（英）透明留边
                const float Gap = 0.01f;
                float vTop = nameR ? safe.yMax - (nameVis + Gap) / ph : 1;
                var tip = UIK.Note(intro, "Tip", CCLang.T(lv.tip), Vector3.zero, 0.2f, 1, 1, 0);
                UIK.FitPaper(tip, paperY, "hud_p_yellow", 0.21f, true, -1f, 0.1f, Rect.MinMaxRect(0, 0, 1, vTop), wrap: true);
                CenterBlock(pt, safe, nameR ? nameR.transform : null, nameVis, tip, Gap);
            }
            Pop0(intro, 0f);
            introT = 0; flyT = -1;
            Sfx("sfx_drop", 0.6f, 1f);
        }

        /// 纸面坐标（纸片的位置 / 朝向，不含它的非等比缩放）
        static Vector3 ToPaper(Transform pt, Vector3 world) => Quaternion.Inverse(pt.localRotation) * (pt.parent.InverseTransformPoint(world) - pt.localPosition);
        static Vector3 FromPaper(Transform pt, Vector3 p) => pt.localPosition + pt.localRotation * p;

        /// 关卡名（贴图）+ 提示（字）整体在纸面可写区里居中：关卡名在上、间距 gap、提示在下；横向各自居中
        public static void CenterBlock(Transform pt, Rect safeUv, Transform name, float nameVis, TextMeshPro tip, float gap)
        {
            float w = pt.localScale.x, h = pt.localScale.y;
            float cx = (safeUv.center.x - 0.5f) * w, cy = (safeUv.center.y - 0.5f) * h;
            tip.ForceMeshUpdate();
            float tipH = tip.textBounds.size.y;
            float total = (name ? nameVis + gap : 0) + tipH;
            float top = cy + total / 2;
            if (name)
            {
                var np = ToPaper(pt, name.position);
                name.localPosition = FromPaper(pt, new Vector3(cx, top - nameVis / 2, np.z));
            }
            // 提示挂在 InkSpace 下，InkSpace 的坐标系就是纸面坐标系：按字形外框中心平移
            var bc = tip.transform.localRotation * (Vector3)(Vector2)tip.textBounds.center;
            float want = top - total + tipH / 2;
            tip.transform.localPosition = new Vector3(cx - bc.x, want - bc.y, tip.transform.localPosition.z);
        }

        /// 开局演出结束：关卡名飞向左上角（0.5 秒），到了以后计分两组弹出来
        public void IntroToPlay(Level lv)
        {
            if (intro == null) { BeginPlay(lv); return; }
            flyT = 0; introFrom = intro.position; introRotFrom = intro.rotation;
            introTo = Corner(-1) + Vector3.up * 0.03f; introScaleTo = Scale(introTo) * 0.3f;
            pendingLevel = lv;
        }
        Level pendingLevel;

        // ---------------- 结算：两组飞散 ----------------
        public void Leave() { if (left || right) leaveT = 0; }

        // ---------------- 结算拼贴：大字 + 星星浮在后排楼上方，按钮在桌子靠玩家的一边 ----------------
        // 纸底（赢 = 黄、输 = 洋红）→ 手写大字（通关！/ 再来一次）→ 三颗星贴纸一颗颗拍上 → 胶带便条写战绩；
        // 三块纸片按钮单独一组，放在城市前沿上方一点：伸手就捏得到（不能只靠眼动），城市中间的路口也不被挡住。
        Transform result, resultBtns;
        readonly List<(Transform t, float at)> resultLater = new List<(Transform, float)>();
        float resultT = -1;

        public List<StickerButton> Result(bool won, int stars, string stats, string reason, System.Action next, System.Action retry, System.Action home)
        {
            if (result) Util.Kill(result.gameObject);
            if (resultBtns) Util.Kill(resultBtns.gameObject);
            resultLater.Clear();
            float bd = game.city ? game.city.boardD : 0.66f;
            var at = game.tableTop.TransformPoint(new Vector3(0, CityBuilder.Y0 + 0.27f, bd / 2 - 0.1f));
            result = Group("HUD_Result", at);
            Piece(result, won ? "hud_p_yellow" : "hud_p_magenta", new Vector2(0, 0.01f), 0, 0.46f, won ? -3f : 2f);
            Piece(result, "hud_p_tartan", new Vector2(-0.2f, 0.08f), 0, 0.08f, 14f);
            Piece(result, "hud_p_news", new Vector2(0.2f, 0.07f), 0, 0.08f, -9f);
            var word = kit.Menu($"res_{(won ? "win" : "lose")}_{L}");
            if (word) Piece(result, word.name, new Vector2(-0.01f, 0.075f), 2, Mathf.Min(0.36f, 0.13f * word.width / word.height), won ? -3f : 2f);
            // 星星：先放好、藏起来，按时间一颗颗拍上（没拿到的是空心星）
            for (int k = 0; k < 3; k++)
            {
                var st = Piece(result, k < stars ? "hud_star_on" : "hud_star_off", new Vector2((k - 1) * 0.062f, -0.005f + (k == 1 ? 0.008f : 0)), 2, k == 1 ? 0.058f : 0.05f, (k - 1) * -12f);
                if (st) { st.gameObject.SetActive(false); resultLater.Add((st.transform, 0.55f + k * 0.32f)); }
            }
            // 战绩：胶带便条，手写，左对齐（输了第一行写原因）
            var tape = Piece(result, "hud_p_tape", new Vector2(0.0f, -0.085f), 1, 0.36f, 1.5f);
            if (tape)
            {
                // 输了第一行写原因（红笔），下面两行战绩
                string txt = string.IsNullOrEmpty(reason) ? stats : $"<color=#C8263A>{reason}</color>\n" + stats;
                OnPaper(tape, txt, 0.2f, false, -1f);   // 每行已手动断好，放不下整体缩字号
            }
            // 按钮：城市前沿上方一条撕纸底，三块纸片按钮错落压在上面
            var btnAt = game.tableTop.TransformPoint(new Vector3(0, CityBuilder.Y0 + 0.15f, -bd / 2 + 0.07f));
            resultBtns = Group("HUD_ResultButtons", btnAt);
            // 底纸和上方拼贴撞色（赢 = 洋红底、输 = 黄底）；不能用青色——“选择关卡”按钮本身是青色纸
            Piece(resultBtns, won ? "hud_p_magenta" : "hud_p_yellow", new Vector2(0.01f, 0.005f), 0, next != null ? 0.5f : 0.36f, -1.5f);
            var list = new List<StickerButton>();
            float x = next != null ? -0.155f : -0.08f;
            if (next != null) { list.Add(Button(resultBtns, $"menu_btn_next_{L}", new Vector2(x, 0.004f), 0.15f, 4f, next)); x += 0.155f; }
            list.Add(Button(resultBtns, $"menu_btn_retry_{L}", new Vector2(x, 0.012f), 0.13f, -3f, retry)); x += 0.15f;
            list.Add(Button(resultBtns, $"menu_btn_home_{L}", new Vector2(x, -0.004f), 0.15f, 5f, home));   // 回首页（开始界面）
            list.RemoveAll(b => b == null);
            Pop0(result, 0f); Pop0(resultBtns, 1.6f); resultT = 0;
            Sfx("sfx_drop", 0.7f, 1f);
            return list;
        }

        /// 只收掉两组计分（结算拼贴留着）
        void ClearPlay()
        {
            foreach (var t in new[] { left, right }) if (t) Util.Kill(t.gameObject);
            left = right = null; slots.Clear(); stamps.Clear(); timer = passed = lifts = honks = null; tag = null; leaveT = -1;
        }

        public void ClearResult() { if (result) Util.Kill(result.gameObject); if (resultBtns) Util.Kill(resultBtns.gameObject); result = resultBtns = null; resultLater.Clear(); resultT = -1; }

        string L => CCLang.Zh ? "zh" : "en";

        /// 可以捏 / 点的纸片按钮（StickerButton），带影子，排在按钮层
        StickerButton Button(Transform parent, string tex, Vector2 xy, float width, float rot, System.Action act)
        {
            var tx = kit.Menu(tex); if (tx == null || act == null) return null;
            var b = StickerButton.Make(parent, tex, tx, new Vector3(xy.x, xy.y, -3 * Layer), width, act, Quaternion.Euler(0, 0, rot));
            b.face.sharedMaterial.renderQueue = 3100 + 3 * 4 + 2;
            var sh = kit.Menu(tex + "_sh");
            if (sh)
            {
                var s = UIK.Sprite(b.transform, "Shadow", sh, new Vector3(ShadowDir.x * Layer * 1.5f, ShadowDir.y * Layer * 1.5f, Layer * 1.5f - 0.0005f), width * 1.03f, null, 3100 + 2 * 4 + 3);
                s.sharedMaterial.SetColor("_Tint", new Color(0.1f, 0.04f, 0.14f, 0.45f));
            }
            return b;
        }

        // ---------------- 全部通关的结局（11-27：全城涂鸦派对） ----------------
        Transform finMural, finCredit, finBtns;

        /// 城市后上方的壁画拼贴：大撕纸叠几层 + “全城畅通！”+ 总星数（★ N/36）+ 皇冠
        public void FinaleMural(int stars, int max)
        {
            float bd = game.city ? game.city.boardD : 0.66f;
            var at = game.tableTop.TransformPoint(new Vector3(0, CityBuilder.Y0 + 0.2f, bd / 2 - 0.12f));   // 和结算拼贴同一高度一带，不出画
            finMural = Group("HUD_FinaleMural", at);
            Piece(finMural, "hud_p_magenta", new Vector2(-0.02f, 0.02f), 0, 0.46f, -3f);
            Piece(finMural, "hud_p_cyan", new Vector2(0.17f, -0.075f), 0, 0.2f, 6f);
            Piece(finMural, "hud_p_yellow", new Vector2(-0.17f, -0.08f), 0, 0.19f, -8f);
            Piece(finMural, "hud_p_tartan", new Vector2(-0.22f, 0.1f), 1, 0.075f, 16f);
            Piece(finMural, "hud_p_news", new Vector2(0.21f, 0.095f), 1, 0.08f, -10f);
            var word = kit.Menu($"fin_clear_{L}");
            if (word) Piece(finMural, word.name, new Vector2(0, 0.04f), 2, Mathf.Min(0.38f, 0.1f * word.width / word.height), -3f);
            // 总星数：黄星 + 手写数字，压在左下的黄纸上
            Piece(finMural, "hud_star_on", new Vector2(-0.215f, -0.078f), 2, 0.05f, -10f);
            var d = new Digits(this, finMural, new Vector2(-0.135f, -0.083f), 2, 0.04f, Pink);
            d.Set($"{stars}/{max}", stars >= max ? Hot : Pink);
            Piece(finMural, "hud_crown", new Vector2(0.17f, -0.07f), 3, 0.075f, 12f);
            Pop0(finMural, 0f);
            Sfx("sfx_drop", 0.8f, 0.9f);
        }

        /// 前沿：Tripo XR 出品胶带 + “谢谢游玩”
        public void FinaleCredit()
        {
            float bd = game.city ? game.city.boardD : 0.66f;
            var at = game.tableTop.TransformPoint(new Vector3(0, CityBuilder.Y0 + 0.17f, -bd / 2 + 0.12f));
            finCredit = Group("HUD_FinaleCredit", at);
            var thanks = kit.Menu($"fin_thanks_{L}");
            if (thanks) Piece(finCredit, thanks.name, new Vector2(0, 0.03f), 2, Mathf.Min(0.36f, 0.1f * thanks.width / thanks.height), 2f);
            var logo = kit.Menu($"menu_logo_{L}");
            if (logo) Piece(finCredit, logo.name, new Vector2(0.01f, -0.045f), 1, 0.26f, -2f);
            Pop0(finCredit, 0f);
            Sfx("sfx_drop", 0.6f, 1.1f);
        }

        /// “首页”按钮
        public List<StickerButton> FinaleButtons(System.Action home)
        {
            float bd = game.city ? game.city.boardD : 0.66f;
            finBtns = Group("HUD_FinaleButtons", game.tableTop.TransformPoint(new Vector3(0, CityBuilder.Y0 + 0.08f, -bd / 2 + 0.05f)));
            var list = new List<StickerButton>();
            var b = Button(finBtns, $"menu_btn_home_{L}", new Vector2(0, 0), 0.16f, -3f, home); if (b) list.Add(b);
            Pop0(finBtns, 0f);
            Sfx("sfx_drop", 0.5f, 1.3f);
            return list;
        }

        // ---------------- 暂停（11-26 用户：游戏中要有暂停按钮） ----------------
        Transform pauseBtnGroup, pauseGroup, pauseBtns;
        readonly List<(Transform t, Vector3 s, float k)> outs = new List<(Transform, Vector3, float)>();

        /// 收起：0.2 s 缩没再销毁（不一下子消失）
        void Out(Transform t) { if (t) outs.Add((t, t.localScale, 0)); }
        void TickOuts(float dt)
        {
            for (int i = outs.Count - 1; i >= 0; i--)
            {
                var (t, s, k) = outs[i]; k += dt / 0.2f;
                if (!t) { outs.RemoveAt(i); continue; }
                if (k >= 1) { Util.Kill(t.gameObject); outs.RemoveAt(i); continue; }
                t.localScale = s * Mathf.Max(0.0001f, 1 - k * k); outs[i] = (t, s, k);
            }
        }

        /// 暂停按钮：城市前沿左角（头显里伸手够得到；眼睛看着 + 捏也行；电脑上鼠标点 / Esc / P）
        public StickerButton PauseButton(System.Action onPause)
        {
            ClosePauseButton();
            float bw = game.city ? game.city.boardW : 1f, bd = game.city ? game.city.boardD : 0.66f;
            var at = game.tableTop.TransformPoint(new Vector3(-bw / 2 + 0.07f, CityBuilder.Y0 + 0.05f, -bd / 2 - 0.015f));
            pauseBtnGroup = Group("HUD_PauseButton", at);
            var b = Button(pauseBtnGroup, $"menu_btn_pause_{L}", new Vector2(0, 0), 0.11f, 4f, onPause);
            Pop0(pauseBtnGroup, 0.3f);
            return b;
        }
        public void ClosePauseButton() { Out(pauseBtnGroup); pauseBtnGroup = null; }

        /// 暂停拼贴：城市上方一张洋红撕纸 + 涂鸦大字“暂停”（没有贴图就退回胶带手写字），前沿三块纸片按钮：继续 / 重来 / 首页
        public List<StickerButton> PauseMenu(System.Action resume, System.Action retry, System.Action home)
        {
            ClosePauseMenu();
            var at = game.tableTop.TransformPoint(new Vector3(0, CityBuilder.Y0 + 0.2f, -0.06f));
            pauseGroup = Group("HUD_Pause", at);
            Piece(pauseGroup, "hud_p_magenta", new Vector2(0, 0), 0, 0.3f, -3f);
            Piece(pauseGroup, "hud_p_tartan", new Vector2(-0.13f, 0.045f), 1, 0.06f, 12f);
            var word = kit.Menu($"res_pause_{L}");
            if (word) Piece(pauseGroup, word.name, new Vector2(0, 0.005f), 2, Mathf.Min(0.24f, 0.09f * word.width / word.height), -2f);
            else { var tape = Piece(pauseGroup, "hud_p_tape", new Vector2(0, 0.005f), 1, 0.2f, -2f); if (tape) OnPaper(tape, CCLang.T("暂停中", "PAUSED"), 0.4f); }
            float bd = game.city ? game.city.boardD : 0.66f;
            pauseBtns = Group("HUD_PauseButtons", game.tableTop.TransformPoint(new Vector3(0, CityBuilder.Y0 + 0.15f, -bd / 2 + 0.07f)));
            Piece(pauseBtns, "hud_p_yellow", new Vector2(0.01f, 0.005f), 0, 0.5f, -1.5f);
            var list = new List<StickerButton>
            {
                Button(pauseBtns, $"menu_btn_resume_{L}", new Vector2(-0.155f, 0.008f), 0.15f, -3f, resume),
                Button(pauseBtns, $"menu_btn_retry_{L}", new Vector2(0f, 0.012f), 0.13f, 3f, retry),
                Button(pauseBtns, $"menu_btn_home_{L}", new Vector2(0.155f, -0.004f), 0.15f, 5f, home),
            };
            list.RemoveAll(b => b == null);
            Pop0(pauseGroup, 0f); Pop0(pauseBtns, 0.15f);
            Sfx("sfx_drop", 0.6f, 0.9f);
            return list;
        }
        public void ClosePauseMenu() { Out(pauseGroup); Out(pauseBtns); pauseGroup = pauseBtns = null; }


        // ---------------- 每帧 ----------------
        public void Tick(float dt, Sim s)
        {
            TickOuts(dt);
            clock += dt;
            // 弹出（带回弹）
            for (int i = pops.Count - 1; i >= 0; i--)
            {
                var p = pops[i]; if (!p.t) { pops.RemoveAt(i); continue; }
                p.k += dt / 0.35f;
                float e = BackOut(Mathf.Clamp01(p.k));
                p.t.localScale = p.s * Mathf.Max(0.0001f, p.k <= 0 ? 0 : e);
                if (p.k >= 1) { p.t.localScale = p.s; pops.RemoveAt(i); }
            }
            if (flyT >= 0 && intro)
            {
                flyT += dt / 0.5f;
                float k = Smooth(Mathf.Clamp01(flyT));
                intro.position = Vector3.Lerp(introFrom, introTo, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.05f;
                intro.rotation = Quaternion.Slerp(introRotFrom, Face(introTo), k) * Quaternion.Euler(0, 0, Mathf.Sin(k * Mathf.PI) * 12);
                intro.localScale = Vector3.one * Mathf.Lerp(Scale(introFrom), introScaleTo, k);
                if (flyT >= 1) { Util.Kill(intro.gameObject); intro = null; flyT = -1; BeginPlayLeft(pendingLevel); rightPending = pendingLevel; Sfx("sfx_drop", 0.5f, 1.4f); }
            }
            else if (rightPending != null) BeginPlayRight(rightPending);   // 标题飞到位的下一帧
            if (leaveT >= 0)
            {
                leaveT += dt;
                foreach (var g in new[] { left, right })
                {
                    if (!g) continue;
                    float k = Mathf.Clamp01(leaveT / 0.35f);
                    g.localScale = Vector3.one * Scale(g.position) * (1 - Smooth(k));
                    g.position += Vector3.up * dt * 0.15f;
                }
                if (leaveT > 0.4f) ClearPlay();
            }
            if (resultT >= 0 && result)
            {
                resultT += dt;
                for (int i = resultLater.Count - 1; i >= 0; i--)
                {
                    var (t, when) = resultLater[i];
                    if (t && resultT >= when) { t.gameObject.SetActive(true); pops.Add(new Pop { t = t, s = t.localScale, k = 0 }); t.localScale *= 0.0001f; Sfx("sfx_tick", 0.8f, 1f + i * 0.2f); resultLater.RemoveAt(i); }
                }
            }
            if (s == null || left == null || right == null) return;

            // 倒计时
            float leftT = Mathf.Max(0, s.level.time - s.t);
            int sec = Mathf.CeilToInt(leftT);
            bool hurry = leftT <= 10 && leftT > 0;
            if (sec != lastSec || timerText == null) { lastSec = sec; timerText = $"{sec / 60}:{sec % 60:00}"; }   // 数字变了才重新拼字符串（11-27 掉帧巡检）
            timer.Set(timerText, hurry ? (Mathf.Repeat(clock * 2, 1) < 0.5f ? Hot : Yellow) : Yellow);
            if (stopwatch)
            {
                float a = hurry ? Mathf.Sin(clock * 40) * 9 : 0;
                stopwatch.localRotation = Quaternion.Euler(0, 0, 8 + a);
            }
            // 放行
            if (s.passed != lastPassedN || passedText == null) { lastPassedN = s.passed; passedText = $"{s.passed}/{s.level.quota}"; }
            passed.Set(passedText, Pink);
            if (lastPassed >= 0 && s.passed > lastPassed) passed.Bump(); lastPassed = s.passed;
            // 撞车：多了一次就盖一个章（从大往下拍）
            while (shownCrash < Mathf.Min(s.crashes, stamps.Count))
            {
                var st = stamps[shownCrash]; st.gameObject.SetActive(true);
                pops.Add(new Pop { t = st.transform, s = st.transform.localScale, k = 0 });
                st.transform.localScale *= 0.0001f;
                Sfx("sfx_drop", 0.5f, 0.8f);
                shownCrash++;
            }
            // 拎车
            if (s.lifts != lastLifts || liftsText == null) { lastLifts = s.lifts; liftsText = $"x{s.lifts}"; }
            if (s.honks != lastHonks || honksText == null) { lastHonks = s.honks; honksText = $"x{s.honks}"; }
            if (lifts != null) lifts.Set(liftsText, Yellow);
            if (honks != null) honks.Set(honksText, s.honks > 2 ? Hot : Pink);
            timer.Tick(dt); passed.Tick(dt); lifts?.Tick(dt);
        }

        void Update() { if (Application.isPlaying && game != null) Tick(Time.deltaTime, game.sim); }

        static float BackOut(float x) { const float s = 1.9f; x -= 1; return 1 + x * x * ((s + 1) * x + s); }
        static float Smooth(float x) => x * x * (3 - 2 * x);

        void Sfx(string n, float v, float p = 1) { if (game && game.audioFx) game.audioFx.Play(n, transform.position, v, p); }

        // ---------------- 手写数字（每个字符一张贴图，随机歪一点、互相压一点，像手写）----------------
        class Digits
        {
            readonly CCHud hud; readonly Transform root; readonly Vector2 at; readonly int layer; readonly float h;
            readonly List<MeshRenderer> glyphs = new List<MeshRenderer>(); readonly List<float> bump = new List<float>();
            string text = ""; Color col;
            public Digits(CCHud hud, Transform parent, Vector2 at, int layer, float height, Color c)
            {
                this.hud = hud; this.at = at; this.layer = layer; h = height; col = c;
                root = new GameObject("Digits").transform; root.SetParent(parent, false);
            }
            static string Key(char ch) => ch == ':' ? "colon" : ch == '/' ? "slash" : (ch == 'x' || ch == '×') ? "x" : ch.ToString();

            public void Set(string t, Color c)
            {
                bool recolor = c != col; col = c;
                if (t == text) { if (recolor) foreach (var g in glyphs) if (g) g.sharedMaterial.SetColor("_Fill", col); return; }
                // 长度变了就重排；同长度只换变了的那一位（并让它弹一下）
                if (t.Length != text.Length)
                {
                    foreach (var g in glyphs) if (g) { Util.Kill(g.transform.parent.gameObject); }
                    glyphs.Clear(); bump.Clear();
                    float x = 0; var widths = new List<float>();
                    foreach (var ch in t) { var tx = hud.kit.Menu("hud_d_" + Key(ch)); float w = tx ? h * tx.width / tx.height : h * 0.6f; if (ch == ':' || ch == '/' || ch == 'x') w *= 0.9f; widths.Add(w); x += w * 0.78f; }
                    float cur = at.x - x / 2;
                    for (int i = 0; i < t.Length; i++)
                    {
                        var slot = new GameObject("G" + i).transform; slot.SetParent(root, false);
                        float w = widths[i]; float sizeK = (t[i] == ':' || t[i] == '/' || t[i] == 'x') ? 0.8f : 1f;
                        // 每一位固定的“手抖”：按位置和字符取伪随机，数字变了也不会乱跳
                        int hsh = (i * 73 + t.Length * 19) % 97;
                        slot.localPosition = new Vector3(cur + w * 0.39f, at.y + ((hsh % 7) - 3) * 0.0012f, -layer * Layer - i * 0.0006f);
                        slot.localRotation = Quaternion.Euler(0, 0, (hsh % 11) - 5);
                        var r = UIK.Sprite(slot, "Glyph", hud.kit.Menu("hud_d_" + Key(t[i])), Vector3.zero, w * sizeK, null, 3100 + layer * 4 + 2);
                        r.sharedMaterial.SetColor("_Fill", col);
                        glyphs.Add(r); bump.Add(0);
                        cur += w * 0.78f;
                    }
                }
                else
                {
                    for (int i = 0; i < t.Length; i++)
                    {
                        if (t[i] == text[i]) continue;
                        var tx = hud.kit.Menu("hud_d_" + Key(t[i]));
                        if (tx && glyphs[i]) { glyphs[i].sharedMaterial.SetTexture("_BaseMap", tx); var sc = glyphs[i].transform.localScale; glyphs[i].transform.localScale = new Vector3(sc.y * tx.width / tx.height, sc.y, 1); }
                        bump[i] = 1;
                    }
                    if (recolor) foreach (var g in glyphs) if (g) g.sharedMaterial.SetColor("_Fill", col);
                }
                text = t;
            }
            public void Bump() { for (int i = 0; i < bump.Count; i++) bump[i] = Mathf.Max(bump[i], 0.7f); }
            public void Tick(float dt)
            {
                for (int i = 0; i < glyphs.Count; i++)
                {
                    if (!glyphs[i]) continue;
                    bump[i] = Mathf.MoveTowards(bump[i], 0, dt * 4);
                    float k = Mathf.Sin(bump[i] * Mathf.PI) * 0.25f;
                    glyphs[i].transform.parent.localScale = Vector3.one * (1 + k);
                }
            }
        }
    }
}
