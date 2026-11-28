// 播放模式下模拟鼠标（自查电脑试玩用）：把鼠标放到某个世界坐标在主相机画面上的位置，并设定三个键的按下状态。
// 走 Input System 的状态事件，和真鼠标一样经过 MouseHands。
// cs.py 'CrossingChief.EditorTools.CCMouseSim.At(new Vector3(...), left: true);'
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace CrossingChief.EditorTools
{
    public static class CCMouseSim
    {
        public static string At(Vector3 world, bool left = false, bool right = false, bool middle = false, bool shift = false)
        {
            var cam = Camera.main; var ms = Mouse.current;
            if (cam == null || ms == null) return "没有主相机或鼠标设备";
            var sp = cam.WorldToScreenPoint(world);
            ushort b = 0;
            if (left) b |= 1 << (int)MouseButton.Left;
            if (right) b |= 1 << (int)MouseButton.Right;
            if (middle) b |= 1 << (int)MouseButton.Middle;
            InputSystem.QueueStateEvent(ms, new MouseState { position = new Vector2(sp.x, sp.y), buttons = b });
            var kb = Keyboard.current;
            if (kb != null) InputSystem.QueueStateEvent(kb, shift ? new KeyboardState(Key.LeftShift) : new KeyboardState());
            return $"鼠标 → 屏幕 ({sp.x:0},{sp.y:0}) 键 {b}";
        }

        static int liftId = -1;
        /// 拎车自测第 1 步：鼠标中键按在一辆路上的车上
        public static string LiftBegin()
        {
            var g = Object.FindAnyObjectByType<CCGame>();
            var c = g.sim.cars.FirstOrDefault(x => x.state == "drive" && x.age > 0.6f); if (c == null) return "路上没有车";
            liftId = c.id; var q = g.sim.CarPos(c);
            return $"车 {c.id} 在 ({q.x:0.00},{q.z:0.00})；" + At(g.ToWorld(q.x, q.z, CityBuilder.Y0 + 0.02f), middle: true);
        }
        /// 第 2 步：按着中键把鼠标移到规则平面 (x, z) 上方
        public static string LiftMove(float x, float z) { var g = Object.FindAnyObjectByType<CCGame>(); return At(g.ToWorld(x, z, CityBuilder.Y0), middle: true); }
        /// 第 3 步：松开中键
        public static string LiftEnd(float x, float z) { var g = Object.FindAnyObjectByType<CCGame>(); return At(g.ToWorld(x, z, CityBuilder.Y0)); }
        /// 查询：被拎的车现在的状态 / 位置 / 离锚点 / 离地
        public static string LiftState()
        {
            var g = Object.FindAnyObjectByType<CCGame>();
            var c = g.sim.cars.FirstOrDefault(x => x.id == liftId); if (c == null) return $"车 {liftId} 已不在规则层";
            var go = g.cars.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith($"Car{liftId}_"));
            var ag = GameObject.Find("MouseLiftAnchor"); var a = ag ? ag.transform : null;
            float y0 = g.city.transform.TransformPoint(new Vector3(0, CityBuilder.Y0, 0)).y;
            var q = g.sim.CarPos(c);
            string pos = go ? $"画面位置 {g.ToRule(go.position)} 离地 {(go.position.y - y0) * 100:0.0} cm" : "画面上没有这辆车";
            string an = go && a ? $" 离锚点 {Vector3.Distance(go.position, a.position) * 100:0.0} cm" : "";
            return $"车 {liftId} 状态 {c.state} 规则位置 ({q.x:0.00},{q.z:0.00}) {pos}{an}；剩余拎车 {g.sim.lifts}";
        }

        /// 当前关里：第 i 个挡车判定盒中心、第 i 个红绿灯灯头、第 i 辆在路上的车（世界坐标）
        public static Vector3 Box(int i)
        {
            var g = Object.FindAnyObjectByType<CCGame>(); var b = g.sim.net.boxes[i % g.sim.net.boxes.Count];
            return g.ToWorld(b.cx, b.cz, CityBuilder.Y0);
        }
        public static Vector3 Light(int i)
        {
            var g = Object.FindAnyObjectByType<CCGame>(); var n = 0;
            foreach (var kv in g.city.lights)
                if (n++ == i) return kv.Value.root.position + g.city.transform.up * PicoHands.HeadHeight(kv.Value);
            return g.city.transform.position;
        }
        public static Vector3 Car(int i)
        {
            var g = Object.FindAnyObjectByType<CCGame>(); int n = 0;
            foreach (var c in g.sim.cars)
                if (c.state == "drive" && n++ == i) { var q = g.sim.CarPos(c); return g.ToWorld(q.x, q.z, CityBuilder.Y0 + 0.02f); }
            return g.city.transform.position;
        }
    }
}
