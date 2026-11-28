// 桌子方案落地（规则见 Logic/TablePlan.cs，原型 src/logic/table.js）：每关开局按这一关的底板大小重新选
//   real  — 真实桌子够大：城市直接放在桌面上，这里什么都不搭
//   board — 真实桌子小一点：桌上铺一块胶合板（每边悬出不超过 25%），城市放在板上
//   stand — 没桌子 / 太小 / 太远：玩家面前搭一张虚拟工作台（胶合板台面 + 两个木马架），台面高度按眼睛高度定
// 凡事有过程（11-26）：
//   搭：等旧城市收完（delay）→ 木马架从地上长起来（0.35 s，一左一右）→ 胶合板在台面高度从中间铺开、回弹一下 → 城市再长（CityWait 交给 CCFlow.cityWait）
//   收：等城市收完 → 板子往中间收拢 → 木马架缩回地里 → 销毁
//   换关时方案 / 尺寸 / 位置都没变：台子留着不重搭
// 板子不从上方落下：落下的路上会扫过已经在台面高度的城市 / 计分 / 纸片天空（11-26 截图看到穿过城市）。
// 编辑器里看效果：CCMenuShot.TableShot / TransitionShot。
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public class CCTableRig : MonoBehaviour
    {
        public CityKit kit;
        public Transform tableTop;                     // 城市原点（桌面中心）：这里会把它挪到方案给的高度

        class Build
        {
            public TablePlan plan; public Vector3 center, fwd;
            public Transform rig, board; public Vector3 boardS;
            public readonly List<Transform> horses = new List<Transform>(); public readonly List<float> horseK = new List<float>();
            public float t, lead;                      // t：搭起来以后的时间；lead：先等多久（旧城市 / 旧台子收完）
        }
        Build cur;
        readonly List<Build> outs = new List<Build>();  // 正在收的旧台子（t 从 -delay 开始）

        public string Mode => cur?.plan?.mode ?? "none";
        public float CityWait { get; private set; }   // 这一关的城市要等多久再长

        const float HorseDur = 0.35f, HorseLag = 0.12f, BoardDur = 0.3f, OutDur = 0.55f;
        static float BoardStart(Build b) => b.horses.Count > 0 ? HorseLag + HorseDur - 0.05f : 0f;

        /// center：城市中心在地面上的投影（世界）；floorY：地面高度；yawFwd：城市正面朝向（离开玩家的方向，水平）；
        /// delay：旧城市还要多久收完（CCGame.LeaveWait）
        public void Apply(TablePlan p, Vector3 center, float floorY, Vector3 yawFwd, float delay = 0)
        {
            var rot = Quaternion.LookRotation(yawFwd, Vector3.up);
            if (cur != null && Same(cur, p, center, yawFwd))
            {
                cur.plan = p; CityWait = delay;        // 台子不动，城市只等旧城市收完
                return;
            }
            float lead = delay;
            if (cur != null) { if (cur.rig) { cur.t = -delay; outs.Add(cur); lead += OutDur; } cur = null; }
            tableTop.position = new Vector3(center.x, floorY + p.top + 0.002f, center.z);
            tableTop.rotation = rot;
            var b = new Build { plan = p, center = center, fwd = yawFwd, lead = lead };
            cur = b;
            if (p.mode == "real") { CityWait = lead; return; }

            b.rig = new GameObject("TableRig").transform; b.rig.SetParent(transform, false);
            b.rig.position = new Vector3(center.x, floorY, center.z); b.rig.rotation = rot;
            var ply = kit ? kit.Prop("plywood") : null; var saw = kit ? kit.Prop("sawhorse") : null;
            float boardY = p.top - TablePlan.BoardThick;
            if (ply)
            {
                b.board = Instantiate(ply, b.rig).transform; b.board.name = "Plywood";
                b.board.localScale = new Vector3(p.w / 1.004f, 1, p.d / 1.004f);       // 板子模型 1.004 m 见方、厚 1.8 cm
                b.board.localPosition = Vector3.zero;
                float b0 = Bottom(b.board) - b.rig.position.y;
                b.board.localPosition = new Vector3(0, boardY - b0, 0);
                b.boardS = b.board.localScale;
            }
            if (p.mode == "stand" && saw)
            {
                // 两个木马架放在左右两头、横梁沿前后方向；高度拉到台面底下
                for (int s = -1; s <= 1; s += 2)
                {
                    var h = Instantiate(saw, b.rig).transform; h.name = "Sawhorse";
                    h.localRotation = Quaternion.Euler(0, 90, 0);
                    h.localPosition = new Vector3(s * (p.w / 2 - 0.12f), 0, 0);
                    h.localScale = Vector3.one;
                    float top = Top(h) - b.rig.position.y, bot = Bottom(h) - b.rig.position.y;
                    float k = Mathf.Max(0.3f, boardY / Mathf.Max(0.01f, top - bot));
                    h.localScale = new Vector3(1, k, 1);
                    h.localPosition += Vector3.up * (-(Bottom(h) - b.rig.position.y));
                    b.horseK.Add(k);
                    b.horses.Add(h);
                }
            }
            CityWait = lead + BoardStart(b) + BoardDur + 0.05f;
            b.t = 0;
            TickIn(b, 0);
        }

        /// 收起（回标题 / 选关）：delay = 城市还要多久收完
        public void Leave(float delay)
        {
            if (cur != null && cur.rig) { cur.t = -delay; outs.Add(cur); }
            cur = null;
        }

        /// 立刻拆掉（编辑器工具用）
        public void Clear()
        {
            if (cur != null && cur.rig) Util.Kill(cur.rig.gameObject);
            foreach (var o in outs) if (o.rig) Util.Kill(o.rig.gameObject);
            cur = null; outs.Clear();
        }

        void Update() { if (Application.isPlaying) Tick(Time.deltaTime); }

        public void Tick(float dt)
        {
            if (cur != null && cur.rig && cur.t <= cur.lead + 1.2f) { cur.t += dt; TickIn(cur, dt); }
            for (int i = outs.Count - 1; i >= 0; i--)
            {
                var o = outs[i]; o.t += dt;
                if (!o.rig || !TickOut(o)) { if (o.rig) Util.Kill(o.rig.gameObject); outs.RemoveAt(i); }
            }
        }

        static void TickIn(Build b, float dt)
        {
            float u = b.t - b.lead;
            for (int i = 0; i < b.horses.Count; i++)
            {
                var h = b.horses[i]; if (!h) continue;
                float k = Mathf.Clamp01((u - i * HorseLag) / HorseDur);
                h.gameObject.SetActive(k > 0);                           // 还没开始长的先藏着（压成 0 会在地上留一个扁片）
                h.localScale = new Vector3(1, Mathf.Max(0.0001f, b.horseK[i] * BackOut(k)), 1);
            }
            if (b.board)
            {
                // 板子从中间往四周铺开，略冲过头再回到原大小
                float k = Mathf.Clamp01((u - BoardStart(b)) / BoardDur);
                b.board.gameObject.SetActive(k > 0);
                float e = Mathf.Max(0.001f, BackOut(k));
                b.board.localScale = new Vector3(b.boardS.x * e, b.boardS.y, b.boardS.z * e);
            }
        }

        /// 收：板子先往中间收拢（0–0.25 s），木马架再缩回地里（0.15–0.5 s，一左一右）；返回 false = 收完
        static bool TickOut(Build b)
        {
            float u = b.t;
            if (u < 0) return true;
            if (b.board)
            {
                float k = Mathf.Clamp01(u / 0.25f);
                float e = Mathf.Max(0.001f, 1 - Ease(k));
                b.board.localScale = new Vector3(b.boardS.x * e, b.boardS.y, b.boardS.z * e);
                if (k >= 1) b.board.gameObject.SetActive(false);
            }
            for (int i = 0; i < b.horses.Count; i++)
            {
                var h = b.horses[i]; if (!h) continue;
                float k = Mathf.Clamp01((u - (b.board ? 0.15f : 0f) - i * 0.08f) / 0.27f);
                h.localScale = new Vector3(1, Mathf.Max(0.0001f, b.horseK[i] * (1 - Ease(k))), 1);
                if (k >= 1) h.gameObject.SetActive(false);
            }
            return u < OutDur;
        }

        static bool Same(Build b, TablePlan p, Vector3 center, Vector3 fwd) =>
            b.plan.mode == p.mode && Mathf.Abs(b.plan.top - p.top) < 0.005f && Mathf.Abs(b.plan.w - p.w) < 0.005f && Mathf.Abs(b.plan.d - p.d) < 0.005f
            && (b.center - center).sqrMagnitude < 0.0004f && Vector3.Angle(b.fwd, fwd) < 2f;

        static float Bottom(Transform tr) { float y = float.MaxValue; foreach (var r in tr.GetComponentsInChildren<Renderer>()) y = Mathf.Min(y, r.bounds.min.y); return y; }
        static float Top(Transform tr) { float y = float.MinValue; foreach (var r in tr.GetComponentsInChildren<Renderer>()) y = Mathf.Max(y, r.bounds.max.y); return y; }
        static float BackOut(float x) { const float s = 1.7f; x -= 1; return 1 + x * x * ((s + 1) * x + s); }
        static float Ease(float x) => 1 - Mathf.Pow(1 - Mathf.Clamp01(x), 3);
    }
}
