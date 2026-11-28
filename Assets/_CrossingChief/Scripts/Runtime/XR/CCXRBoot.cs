// 头显启动：把头显输入接到游戏和界面上，等头部追踪就绪后再打开开始界面，并把城市放到真实桌面上。
//   · 输入：CCGame 用 PicoHands（平掌挡车 / 捏灯 / 捏车拎起），界面（开始界面 / 选关 / 结算按钮）用同一个 CCHandInput（手碰着捏，或眼睛看着 + 捏）
//   · 开始界面按头的位置摆：头还没追踪到时（启动头几帧位置是 0）不能开，否则菜单会出现在地板上
//   · 桌子：读 PICO 空间扫描（CCRoom.TryFrontTable）里玩家前面最近的一张桌子，记下它的宽 / 深 / 高 / 离人多远；
//     每关开局按这一关的底板大小选方案（TablePlan：真实桌面 / 桌上垫板 / 虚拟工作台，CCTableRig 负责搭出来）；
//     没扫描 / 没桌子 → 虚拟工作台，摆在玩家正前方、台面高度按眼睛高度定
// 编辑器里没有头显：这个组件不做任何事（桌面试玩场景走鼠标）。
using UnityEngine;
using UnityEngine.XR;

namespace CrossingChief
{
    public class CCXRBoot : MonoBehaviour
    {
        public CCGame game;
        public CCFlow flow;
        public CCHandInput input;
        public CCRoom room;
        public Camera cam;
        public Transform tableTop;

        PicoHands picoHands;
        CCTableRig tableRig;
        RealTable? real; Vector3 realCenter, fwdAt, headAt; float floorY;
        Transform liftAnchor;
        bool opened, placed;
        float since;

        static bool Device => CCMRRig.IsHeadset;   // 11-28：按“是不是安卓包”判断，不看某一帧 XR 起没起来（《摘星》11-26 真机：开机头几帧 XR 未就绪 → 被判成电脑 → 头显里什么都点不了）

        void Awake()
        {
            if (!Device)
            {
                // 编辑器里没有头显（11-26 用户在 Unity 里打不开游戏）：相机停在默认高度平视前方，桌上的城市在画面外。
                // 改成和桌面试玩一样坐在桌前俯视城市，鼠标操作照常（界面左键点，游戏里左键挡车 / 右键换灯 / 中键拎车）。
                if (Application.isEditor && cam)
                {
                    var tpd = cam.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>(); if (tpd) tpd.enabled = false;
                    var top = tableTop ? tableTop.position : new Vector3(0, 0.75f, 0);
                    cam.transform.position = top + new Vector3(0, 0.8f, -0.55f);
                    cam.transform.LookAt(top + new Vector3(0, 0, 0.02f));
                    cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.42f, 0.38f, 0.36f);   // 编辑器里没有透视画面，给个底色
                }
                enabled = false; return;
            }
            flow.waitForHead = true;                                     // 开始界面等头追踪到了再开
            liftAnchor = new GameObject("LiftAnchor").transform;
            picoHands = new PicoHands { input = input, liftAnchor = liftAnchor };
            game.hands = picoHands;
            flow.hands = input; flow.eye = cam.transform;
            tableRig = gameObject.AddComponent<CCTableRig>(); tableRig.kit = game.kit; tableRig.tableTop = tableTop;
            flow.onLevel = PlanFor;
            flow.onNoLevel = () => tableRig.Leave(game.LeaveWait);      // 城市收完再收台子
        }

        /// 每关开局：按这一关的底板大小选桌子方案并搭出来（城市跟着挪到台面上）
        void PlanFor(Level lv)
        {
            float eye = Mathf.Clamp(headAt.y - floorY, 1.0f, 2.0f);
            var plan = TablePlan.Choose(real, lv.map.bx, lv.map.bz, eye);
            Vector3 center = plan.mode == "stand" || real == null
                ? new Vector3(headAt.x, 0, headAt.z) + fwdAt * (0.22f + plan.d / 2)      // 工作台前沿离人 22 cm（站着伸手正好够到前半个城）
                : realCenter;
            tableRig.Apply(plan, new Vector3(center.x, floorY, center.z), floorY, fwdAt, game.LeaveWait);   // 旧城市收完再换台子
            flow.cityWait = tableRig.CityWait;
            Debug.Log($"[街口指挥家] 第 {lv.id} 关桌子方案 {plan.mode}：台面 {plan.top:0.00} m，需要 {plan.needW:0.00}×{plan.needD:0.00}" + (real != null ? $"，真实桌 {real.Value.w:0.00}×{real.Value.d:0.00}×{real.Value.h:0.00} 离人 {real.Value.dist:0.00}" : "，没扫到桌子"));
        }

        void Update()
        {
            since += Time.unscaledDeltaTime;
            if (game.cars && game.cars.liftTarget == null) game.cars.liftTarget = liftAnchor;   // 每关重建车辆表现，拎车目标要重新挂
            var head = cam.transform.position;
            bool headReady = head.y > 0.5f || since > 2.5f;
            if (!placed && headReady) TryPlaceTable(head);
            if (headReady) CCPrewarm.Begin(game, cam);                  // 开机预热（着色器管线）：头追踪到了再做（挂在相机前）
            if (!opened && headReady && (placed || since > 6f) && (CCPrewarm.Done || since > 10f))
            {
                if (!placed) PlaceDefault(head);
                opened = true; flow.ToTitle();
            }
        }

        void TryPlaceTable(Vector3 head)
        {
            if (room == null || !room.Done || room.Settling) { if (since > 6f) { PlaceDefault(head); } return; }
            var fwd = cam.transform.forward; fwd.y = 0; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            if (room.TryFrontTable(head, fwd.normalized, out var t))
            {
                var toTable = t.center - head; toTable.y = 0;
                var dir = toTable.sqrMagnitude > 1e-4f ? toTable.normalized : fwd.normalized;
                floorY = room.FloorY;
                // 桌子的“深”= 和玩家视线方向更一致的那根轴；“宽”= 另一根
                bool aDepth = Mathf.Abs(Vector3.Dot(t.axisA, dir)) > Mathf.Abs(Vector3.Dot(t.axisB, dir));
                float halfD = aDepth ? t.halfA : t.halfB, halfW = aDepth ? t.halfB : t.halfA;
                float dist = Mathf.Max(0, Vector3.Dot(t.center - head, dir) - halfD);
                real = new RealTable { w = halfW * 2, d = halfD * 2, h = t.center.y - floorY, dist = dist };
                realCenter = t.center; fwdAt = dir; headAt = head;
                tableTop.position = t.center + Vector3.up * 0.002f;
                tableTop.rotation = Quaternion.LookRotation(dir, Vector3.up);
                placed = true;
            }
            else PlaceDefault(head);
        }

        void PlaceDefault(Vector3 head)
        {
            var fwd = cam.transform.forward; fwd.y = 0; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
            float floor = room ? room.FloorY : 0f;
            floorY = floor; real = null; fwdAt = fwd; headAt = head;
            tableTop.position = new Vector3(head.x, floor + 0.75f, head.z) + fwd * 0.6f;
            tableTop.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            placed = true;
        }
    }
}
