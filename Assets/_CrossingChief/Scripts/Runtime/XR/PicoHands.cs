// 头显手势 → 规则层（方案 v2 / v3 定稿的三个动作，全部单手、不需要眼动）：
//   挡车：手掌平着按在路上方（掌心朝下、四指伸直、掌心离桌面 ≤ 22 cm）→ 掌心投影到桌面的那个入口被挡住（判定盒 + 0.15 s 滞回在规则层）
//   换灯：在红绿灯附近捏一下（捏合点离灯头 ≤ 7 cm）→ 整个路口换向
//   拎车：在车上方捏住（捏合点离车 ≤ 4 cm）→ 车被拎起跟着手走；松手 → 放到手下方最近的车道空位（找不到就放回附近空位）
// 眼动只做辅助：在空中捏一下但手附近没有灯 / 车时，看着哪个红绿灯（注视射线离灯头 ≤ 10 cm）就换哪个。识别不到眼动就只按手的位置。
using UnityEngine;

namespace CrossingChief
{
    public class PicoHands : IHands
    {
        public CCHandInput input;
        public Transform liftAnchor;                        // CarView.liftTarget：被拎的车跟着它
        readonly Car[] holding = new Car[2];
        readonly HandInput[] handList = new HandInput[2];
        public float pinchLightRadius = 0.07f, pinchCarRadius = 0.04f, gazeLightRadius = 0.10f;

        public void Poll(CCGame g, float dt)
        {
            if (input == null) return;
            var table = g.city.transform;
            float topY = table.TransformPoint(new Vector3(0, CityBuilder.Y0, 0)).y;
            var list = handList;                                   // 复用（11-27 掉帧巡检）
            for (int s = 0; s < 2; s++)
            {
                var h = input.hands[s];
                // 挡车：平掌朝下、四指伸直、没在捏、没拎着车
                bool flat = h.tracked && !h.pinch && holding[s] == null && h.palmNormal.y < -0.55f && h.extend > 0.55f;
                var (x, z) = g.ToRule(h.palm);
                list[s] = new HandInput { x = x, z = z, h = h.palm.y - topY, active = flat };

                if (input.pinchDown[s])
                {
                    var p = h.pinchPoint;
                    // 1) 车：拎起
                    var car = g.sim.liftsEnabled || g.sim.lifts > 0 ? g.cars.NearestCar(p, pinchCarRadius) : null;
                    if (car != null && g.sim.LiftCar(car.id)) { holding[s] = car; continue; }
                    // 2) 红绿灯：手附近
                    string best = null; float bd = pinchLightRadius;
                    foreach (var kv in g.city.lights) { float d = Vector3.Distance(kv.Value.root.position + Vector3.up * HeadHeight(kv.Value), p); if (d < bd) { bd = d; best = kv.Key; } }
                    // 3) 眼动辅助：手附近没东西，看着哪个灯就换哪个
                    if (best == null && input.EyeTracked)
                    {
                        var ray = input.Gaze; bd = gazeLightRadius;
                        foreach (var kv in g.city.lights)
                        {
                            var c = kv.Value.root.position + Vector3.up * HeadHeight(kv.Value);
                            float d = Vector3.Cross(ray.direction, c - ray.origin).magnitude;
                            if (Vector3.Dot(c - ray.origin, ray.direction) > 0 && d < bd) { bd = d; best = kv.Key; }
                        }
                    }
                    if (best != null) g.sim.ToggleLight(best);
                }
                // 拎着车：跟手；松手放下
                if (holding[s] != null)
                {
                    if (liftAnchor) liftAnchor.position = h.pinchPoint + Vector3.down * 0.022f;   // 车挂在捏合点下方 2.2 cm（手套半透明能看见）
                    if (input.released[s] != CCReleaseKind.None)
                    {
                        var (dx, dz) = g.ToRule(h.pinchPoint);
                        if (!g.sim.DropCar(holding[s].id, dx, dz)) g.sim.DropCar(holding[s].id, dx, dz, true);
                        holding[s] = null;
                    }
                }
            }
            g.sim.SetHands(list);
        }

        public static float HeadHeight(CityView.LightHead h)
        {
            // 灯头中心离灯杆底部的高度（红绿灯放大了 LightScale 倍；模型里灯头中心约在 0.08 m 游戏尺寸）
            var rs = h.root.GetComponentsInChildren<Renderer>();
            float top = float.MinValue; foreach (var r in rs) top = Mathf.Max(top, r.bounds.max.y);
            return Mathf.Max(0.02f, top - h.root.position.y - 0.02f);
        }
    }
}
