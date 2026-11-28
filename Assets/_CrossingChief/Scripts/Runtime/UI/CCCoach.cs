// 手势教学（玩中学，不暂停）：新手势第一次出现的那一关，在该做动作的地方放一只会动的手势贴纸 + 黄色圈注 + 胶带便条。
//   第 1 关 平掌挡车：平掌贴纸悬在北入口（每对车里第二辆从这里来）上方、一下下往路面按 → 规则层出 "block" 就算学会
//   第 2 关 捏红绿灯：捏合手贴纸在灯头旁边一捏一松 + 圈住灯头 → "toggle"
//   第 4 关 拎车：捏合手跟着一辆停着的车 + 粉色虚线箭头指向空路 → "lift"；拎起来以后便条换成“放到空路上再松手” → "drop"
// 凡事有过程：贴纸弹出来 → 循环示范 → 做对了：便条换成“对！”，整组往上飘着缩没。
// 学会一次就记下（PlayerPrefs），之后再玩这一关不再出；重置进度时一起清。
// 贴纸和便条都面朝玩家（只绕竖轴转）；渲染在最前（不被楼 / 车挡住）。
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace CrossingChief
{
    public class CCCoach : MonoBehaviour
    {
        public CCGame game;
        public CityKit kit;
        public Transform eye;

        enum Kind { None, Palm, Pinch, Lift }
        Kind kind; int stage; float t, doneT = -1, inT;
        Transform root, hand, ring, arrow, noteRoot; TextMeshPro note; MeshRenderer tape;
        Car liftCar;
        string boxKey;

        static readonly System.Collections.Generic.HashSet<string> memLearned = new System.Collections.Generic.HashSet<string>();   // 编辑器工具跑的时候只记内存（见 Progress.Volatile）
        public static bool Learned(string k) { if (memLearned.Contains(k)) return true; try { return PlayerPrefs.GetInt("cc_coach_" + k, 0) == 1; } catch { return false; } }
        static void Learn(string k) { if (Progress.Volatile) { memLearned.Add(k); return; } try { PlayerPrefs.SetInt("cc_coach_" + k, 1); PlayerPrefs.Save(); } catch { } }
        public static void ResetAll() { memLearned.Clear(); try { foreach (var k in new[] { "palm", "pinch", "lift" }) PlayerPrefs.DeleteKey("cc_coach_" + k); PlayerPrefs.Save(); } catch { } }

        public bool Active => kind != Kind.None;

        /// 开局演出结束、进入游戏时调用
        public void Begin(Level lv)
        {
            Clear();
            var k = lv.id == 1 ? Kind.Palm : lv.id == 2 ? Kind.Pinch : lv.id == 4 ? Kind.Lift : Kind.None;
            if (k == Kind.None || Learned(Key(k)) || game == null || game.sim == null) return;
            kind = k; stage = 0; t = 0; inT = 0; doneT = -1;
            root = new GameObject("Coach").transform; root.SetParent(transform, false);
            hand = Sticker(k == Kind.Palm ? "hud_coach_palm" : "hud_coach_pinch", k == Kind.Palm ? 0.1f : 0.07f);
            ring = Sticker("hud_coach_ring", k == Kind.Palm ? 0.1f : 0.08f);
            if (k == Kind.Lift) arrow = Sticker("hud_coach_arrow", 0.1f);
            // 便条：胶带纸 + 手写字，跟在手势旁边
            noteRoot = new GameObject("Note").transform; noteRoot.SetParent(root, false);
            var tx = kit.Menu("hud_p_tape");
            const float tw = 0.26f;
            tape = UIK.Sprite(noteRoot, "Tape", tx, Vector3.zero, tw, null, 3160);
            tape.sharedMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            float th = tape.transform.localScale.y;
            note = UIK.Note(noteRoot, "Ink", "", new Vector3(0, 0, -0.0008f), 0.3f, tw * 0.8f, th * 0.66f, 0);
            note.alignment = TextAlignmentOptions.Center; note.fontMaterial.renderQueue = 3170;
            note.fontMaterial.SetFloat("unity_GUIZTestMode", (float)UnityEngine.Rendering.CompareFunction.Always);
            SetNote(Text(k, 0));
            root.localScale = Vector3.one * 0.0001f;
            Place(0);
        }

        static string Key(Kind k) => k == Kind.Palm ? "palm" : k == Kind.Pinch ? "pinch" : "lift";
        static string Text(Kind k, int stage) => k switch
        {
            Kind.Palm => CCLang.T("手掌平放在这儿，\n挡住这边的车", "Lay your palm flat here to hold this lane"),
            Kind.Pinch => CCLang.T("在红绿灯旁边\n捏一下", "Pinch next to the light"),
            _ => stage == 0 ? CCLang.T("捏住一辆车，\n把它拎起来", "Pinch a car to lift it") : CCLang.T("放到空路上，\n再松手", "Drop it on an empty road"),
        };

        // 11-27：每次换字都按胶带的可写区域重新排（整块居中、四周留边距；中文两行、英文一行都能放下）
        void SetNote(string s) { if (!note) return; note.text = s; UIK.FitPaper(note, tape, "hud_p_tape", 0.3f, false, 0, 0.16f, null, wrap: true); }

        Transform Sticker(string tex, float width)
        {
            var tx = kit.Menu(tex); var holder = new GameObject(tex).transform; holder.SetParent(root, false);
            if (tx == null) { Debug.LogWarning("缺少教学贴图 " + tex); return holder; }
            var r = UIK.Sprite(holder, "S", tx, Vector3.zero, width, null, 3160);
            r.sharedMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            return holder;
        }

        public void Clear()
        {
            if (root) Util.Kill(root.gameObject);
            root = hand = ring = arrow = noteRoot = null; note = null; tape = null;
            kind = Kind.None; liftCar = null; boxKey = null;
        }

        /// 规则事件：做对了就收
        public void OnEvents(List<SimEvent> evs)
        {
            if (kind == Kind.None || doneT >= 0) return;
            foreach (var e in evs)
            {
                if (kind == Kind.Palm && e.t == "block") Done();
                else if (kind == Kind.Pinch && e.t == "toggle") Done();
                else if (kind == Kind.Lift && e.t == "lift" && stage == 0) { stage = 1; SetNote(Text(kind, 1)); Bump(); }
                else if (kind == Kind.Lift && e.t == "drop" && stage == 1) Done();
            }
        }

        void Done()
        {
            Learn(Key(kind)); doneT = 0; SetNote(CCLang.T("对！就这样", "That's it!"));
            game.audioFx?.Play("sfx_pass", root ? root.position : transform.position, 0.6f, 1.3f);
        }
        float bump;
        void Bump() { bump = 1; game.audioFx?.Play("sfx_tick", root ? root.position : transform.position, 0.5f, 1.2f); }

        void Update() { if (Application.isPlaying) Tick(Time.deltaTime); }

        public void Tick(float dt)
        {
            if (kind == Kind.None || root == null) return;
            if (game == null || game.sim == null || game.city == null) { Clear(); return; }
            t += dt; inT = Mathf.Min(1, inT + dt / 0.35f); bump = Mathf.MoveTowards(bump, 0, dt * 3);
            float s = BackOut(inT) * (1 + Mathf.Sin(bump * Mathf.PI) * 0.15f);
            if (doneT >= 0)
            {
                doneT += dt;
                // “对！”停 0.8 秒，再往上飘着缩没（0.4 秒）
                float k = Mathf.Clamp01((doneT - 0.8f) / 0.4f);
                s *= 1 - k * k;
                root.position += Vector3.up * dt * 0.08f * (doneT > 0.8f ? 1 : 0);
                if (doneT > 1.25f) { Clear(); return; }
            }
            root.localScale = Vector3.one * Mathf.Max(0.0001f, s);
            if (doneT < 0) Place(dt);
            FaceEye();
        }

        // ---------------- 每帧摆位 + 示范动作 ----------------
        void Place(float dt)
        {
            var sim = game.sim;
            Vector3 target; float cyc = Mathf.Repeat(t, 1.4f) / 1.4f;
            switch (kind)
            {
                case Kind.Palm:
                {
                    // 北入口的挡车判定盒（教学关每对车里第二辆从北边来，挡住它就不会撞）
                    if (boxKey == null) boxKey = sim.net.boxes.Any(b => b.Key == "A:N") ? "A:N" : sim.net.boxes[0].Key;
                    var box = sim.net.boxes.First(b => b.Key == boxKey);
                    target = game.ToWorld(box.cx, box.cz, CityBuilder.Y0 + 0.004f);
                    root.position = target;
                    // 手：从 9 cm 高处往下按到 4 cm，停一下再抬起（判定高度 0–22 cm，按低一点看得清是“压住这条路”）
                    float press = cyc < 0.45f ? Smooth(cyc / 0.45f) : cyc < 0.7f ? 1 : 1 - Smooth((cyc - 0.7f) / 0.3f);
                    hand.localPosition = new Vector3(0, Mathf.Lerp(0.09f, 0.045f, press), 0);
                    ring.localPosition = new Vector3(0, 0.006f, 0);
                    noteRoot.localPosition = new Vector3(0, 0.17f, 0);
                    break;
                }
                case Kind.Pinch:
                {
                    var head = game.city.lights.Values.FirstOrDefault();
                    if (head == null) return;
                    target = HeadTop(head);
                    root.position = target;
                    // 手在灯头侧前方，一捏一松（缩放模拟捏紧）
                    float pinch = cyc < 0.3f ? Smooth(cyc / 0.3f) : cyc < 0.55f ? 1 : 1 - Smooth((cyc - 0.55f) / 0.25f);
                    hand.localPosition = SideOffset(0.06f) + Vector3.up * (0.01f - pinch * 0.008f);
                    hand.localScale = Vector3.one * (1 - pinch * 0.12f);
                    ring.localPosition = Vector3.zero;
                    ring.localScale = Vector3.one * (1 + Mathf.Sin(t * 4) * 0.05f);
                    noteRoot.localPosition = new Vector3(0, 0.12f, 0);
                    break;
                }
                default:
                {
                    // 已经拎起来了：示范手和箭头收起，便条留在原处提示“放到空路上再松手”
                    if (stage == 1) { root.gameObject.SetActive(true); hand.gameObject.SetActive(false); ring.gameObject.SetActive(false); if (arrow) arrow.gameObject.SetActive(false); return; }
                    // 选一辆停着（或最慢）的车示范；它没了就换一辆
                    if (liftCar == null || !sim.cars.Contains(liftCar) || liftCar.state != "drive")
                        liftCar = sim.cars.Where(c => c.state == "drive").OrderBy(c => c.v).FirstOrDefault();
                    if (liftCar == null) { root.gameObject.SetActive(false); return; }
                    root.gameObject.SetActive(true);
                    var q = sim.CarPos(liftCar);
                    target = game.ToWorld(q.x, q.z, CityBuilder.Y0 + 0.02f);
                    root.position = Vector3.Lerp(root.position == Vector3.zero ? target : root.position, target, dt <= 0 ? 1 : 1 - Mathf.Exp(-dt * 10));
                    float pinch = cyc < 0.3f ? Smooth(cyc / 0.3f) : cyc < 0.55f ? 1 : 1 - Smooth((cyc - 0.55f) / 0.25f);
                    hand.localPosition = new Vector3(0, 0.07f - pinch * 0.02f, 0);
                    hand.localScale = Vector3.one * (1 - pinch * 0.12f);
                    ring.localPosition = new Vector3(0, 0.01f, 0);
                    ring.gameObject.SetActive(stage == 0);
                    if (arrow)
                    {
                        arrow.gameObject.SetActive(stage == 0);
                        arrow.localPosition = SideOffset(0.08f) + Vector3.up * 0.07f;
                    }
                    noteRoot.localPosition = new Vector3(0, 0.15f, 0);
                    break;
                }
            }
        }

        /// 灯头顶上（红绿灯放大过；按实际包围盒取）
        static Vector3 HeadTop(CityView.LightHead h)
        {
            var rs = h.root.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return h.root.position;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            return new Vector3(h.root.position.x, b.max.y - 0.015f, h.root.position.z);
        }

        /// 在玩家看来“右边”的偏移（世界坐标里的水平向右）
        Vector3 SideOffset(float d)
        {
            var e = eye ? eye.position : game.tableTop.position + new Vector3(0, 0.62f, -0.78f);
            var f = root.position - e; f.y = 0; if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, f.normalized);
            return root.InverseTransformVector(right * d);
        }

        void FaceEye()
        {
            var e = eye ? eye.position : game.tableTop.position + new Vector3(0, 0.62f, -0.78f);
            foreach (var tr in new[] { hand, ring, arrow, noteRoot })
            {
                if (!tr) continue;
                var d = tr.position - e;
                if (tr == hand && kind == Kind.Palm)
                {
                    // 平掌：几乎平躺（掌心朝下压着路），稍微朝玩家立起一点，看得出是一只手
                    d.y = 0; if (d.sqrMagnitude < 1e-6f) continue;
                    tr.rotation = Quaternion.LookRotation(d.normalized, Vector3.up) * Quaternion.Euler(62, 0, 0);
                    continue;
                }
                if (tr == ring && kind != Kind.Pinch)
                {
                    // 圈注平铺在路面 / 车下，慢慢转
                    tr.rotation = Quaternion.Euler(90, t * 40, 0);
                    continue;
                }
                d.y *= 0.5f; if (d.sqrMagnitude < 1e-6f) continue;
                tr.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
        }

        static float BackOut(float x) { const float s = 1.9f; x -= 1; return 1 + x * x * ((s + 1) * x + s); }
        static float Smooth(float x) => x * x * (3 - 2 * x);
    }
}
