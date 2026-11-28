// 手势自测（11-26）：没有头显时，用编辑器假手（CCHandInput.SimHand / SimEye）驱动真实的 PicoHands 判定 + 规则层，逐项检查：
//   挡车：平掌在入口判定盒上方能挡住、手离开会放行；掌心朝上 / 握拳 / 太高 / 桌外都不算；两只手各挡一个入口
//   换灯：灯头旁边 3 cm 捏一下换向；12 cm 外捏不换
//   眼动：看着灯在空中捏会换；看着别处捏不换
//   拎车：捏住车拎起、跟手；放到另一段空路上落在那里；空地上捏不拎任何车
// 只测“手的状态 → 游戏动作”这一层；“PICO 关节 → 捏 / 掌心朝向 / 手指伸直”那层依赖真机数据，在 README 真机清单里测。
// cs.py 'result.Log(CrossingChief.EditorTools.CCHandTest.Run());'
using System.Linq;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCHandTest
    {
        static int pass, fail; static System.Text.StringBuilder log;
        static void Check(bool ok, string what) { if (ok) pass++; else fail++; log.AppendLine((ok ? "通过 " : "失败 ") + what); }

        static CCGame g; static CCHandInput hi; static PicoHands ph;
        static float Hyp(float a, float b) => Mathf.Sqrt(a * a + b * b);
        const float Dt = 1 / 60f;

        static void Step(int frames) { for (int i = 0; i < frames; i++) { hi.Tick(); g.Tick(Dt); } }
        static void Seconds(float s) => Step(Mathf.CeilToInt(s / Dt));
        static void NoHands() { CCHandInput.SimHand[0] = default; CCHandInput.SimHand[1] = default; CCHandInput.SimEye = false; }

        static CCHand Flat(Vector3 palm, Vector3? normal = null, float extend = 0.9f) =>
            new CCHand { tracked = true, pinch = false, palm = palm, palmNormal = normal ?? Vector3.down, extend = extend, pinchPoint = palm + Vector3.forward * 0.08f, rot = Quaternion.identity };
        static CCHand Pinch(Vector3 p, bool on) =>
            new CCHand { tracked = true, pinch = on, pinchPoint = p, palm = p + new Vector3(0, 0.03f, -0.05f), palmNormal = Vector3.left, extend = 0.3f, rot = Quaternion.identity };

        /// 一次捏：捏下 → 保持 3 帧 → 松开 → 2 帧
        static void Tap(int side, Vector3 p) { CCHandInput.SimHand[side] = Pinch(p, false); Step(2); CCHandInput.SimHand[side] = Pinch(p, true); Step(3); CCHandInput.SimHand[side] = Pinch(p, false); Step(2); }

        static string LightSig(string node) { var L = g.sim.lights[node]; return L.phase + "|" + L.next + "|" + (L.yellow > 0) + "|" + (L.clear > 0); }
        static void WaitToggle(string node) { for (int i = 0; i < 600 && !g.sim.CanToggle(node); i++) Step(1); }

        /// lightR / carR > 0：故意改捏灯 / 拎车半径（对照实验：确认测试真能抓出错误）
        public static string Run(int level = 4, float lightR = -1, float carR = -1)
        {
            pass = fail = 0; log = new System.Text.StringBuilder();
            g = CCPlaytest.Setup(level, false);
            g.autoBot = false; g.paused = false;
            hi = new GameObject("TestHands").AddComponent<CCHandInput>();
            var anchor = new GameObject("LiftAnchor").transform;
            ph = new PicoHands { input = hi, liftAnchor = anchor };
            g.hands = ph; g.cars.liftTarget = anchor;
            if (lightR > 0) ph.pinchLightRadius = lightR;
            if (carR > 0) ph.pinchCarRadius = carR;
            NoHands(); Step(2);
            float top = g.city.transform.TransformPoint(new Vector3(0, CityBuilder.Y0, 0)).y;
            Vector3 W(float x, float z, float h) { var p = g.ToWorld(x, z); p.y = top + h; return p; }
            var boxes = g.sim.net.boxes;
            log.AppendLine($"第 {level} 关：判定盒 {boxes.Count} 个，路口 {g.city.lights.Count} 个，可拎 {g.sim.lifts} 次");

            // ---------- 挡车 ----------
            var b0 = boxes[0]; var b1 = boxes.First(b => b.Key != b0.Key);
            CCHandInput.SimHand[0] = Flat(W(b0.cx, b0.cz, 0.08f)); Seconds(0.3f);
            Check(g.sim.hands[0].arm == b0.Key, $"平掌悬在 {b0.Key} 上方 8 cm → 挡住");
            NoHands(); Seconds(0.4f);
            Check(g.sim.hands[0].arm == null, "手拿开 → 放行");
            CCHandInput.SimHand[0] = Flat(W(b0.cx, b0.cz, 0.08f)); Step(4); NoHands(); Seconds(0.3f);
            Check(g.sim.hands[0].arm == null, "只停 0.07 s（短于 0.15 s 滞回）→ 不算挡车");
            foreach (var (name, hand) in new[] {
                ("掌心朝上", Flat(W(b0.cx, b0.cz, 0.08f), Vector3.up)),
                ("握拳（手指伸直 0.2）", Flat(W(b0.cx, b0.cz, 0.08f), null, 0.2f)),
                ("手太高（离桌 30 cm）", Flat(W(b0.cx, b0.cz, 0.30f))),
                ("手在桌子外面", Flat(W(b0.cx + 1.5f, b0.cz, 0.08f))),
                ("正在捏（手是捏着的）", new CCHand { tracked = true, pinch = true, palm = W(b0.cx, b0.cz, 0.08f), palmNormal = Vector3.down, extend = 0.9f, pinchPoint = W(b0.cx, b0.cz, 0.12f), rot = Quaternion.identity }) })
            {
                NoHands(); Seconds(0.4f);
                CCHandInput.SimHand[0] = hand; Seconds(0.4f);
                Check(g.sim.hands[0].arm == null, name + " → 不挡");
            }
            NoHands(); Seconds(0.4f);
            CCHandInput.SimHand[0] = Flat(W(b0.cx, b0.cz, 0.06f)); CCHandInput.SimHand[1] = Flat(W(b1.cx, b1.cz, 0.06f)); Seconds(0.3f);
            Check(g.sim.hands[0].arm == b0.Key && g.sim.hands[1].arm == b1.Key, $"两只手各挡一个入口（{b0.Key} + {b1.Key}）");
            NoHands(); Seconds(0.4f);

            // ---------- 换灯 ----------
            var node = g.city.lights.Keys.First(); var lh = g.city.lights[node];
            var head = lh.root.position + Vector3.up * PicoHands.HeadHeight(lh);
            WaitToggle(node); var before = LightSig(node);
            var others = g.city.lights.Keys.Where(k => k != node).ToDictionary(k => k, LightSig);
            Tap(1, head + new Vector3(0.03f, 0, 0));
            Check(LightSig(node) != before, $"灯头旁 3 cm 捏一下 → 路口 {node} 换向");
            if (others.Count > 0) Check(others.All(kv => LightSig(kv.Key) == kv.Value), $"旁边 {others.Count} 个路口没有跟着换");
            WaitToggle(node); before = LightSig(node);
            Tap(1, head + new Vector3(0.12f, 0, 0));
            Check(LightSig(node) == before, "灯头 12 cm 外捏 → 不换");

            // ---------- 眼动 + 空中捏 ----------
            var air = head + new Vector3(0.25f, 0.25f, -0.25f);          // 手在空中，附近没有灯也没有车
            var eye = head + new Vector3(0, 0.45f, -0.55f);
            WaitToggle(node); before = LightSig(node);
            CCHandInput.SimEye = true; CCHandInput.SimGaze = new Ray(eye, (head - eye).normalized);
            Tap(1, air);
            Check(LightSig(node) != before, "眼睛看着灯 + 空中捏 → 换向");
            WaitToggle(node); before = LightSig(node);
            CCHandInput.SimEye = true; CCHandInput.SimGaze = new Ray(eye, Vector3.up);
            Tap(1, air);
            Check(LightSig(node) == before, "眼睛看着别处 + 空中捏 → 不换");
            NoHands();

            // ---------- 拎车 ----------
            Car car = null;
            if (!g.sim.liftsEnabled) { log.AppendLine("（这一关不能拎车，跳过拎车）"); goto done; }
            for (int i = 0; i < 1200 && car == null; i++)
            {
                Step(1);
                car = g.sim.cars.FirstOrDefault(c => c.state == "drive" && c.age > 0.5f && g.cars.NearestCar(W(g.sim.CarPos(c).x, g.sim.CarPos(c).z, 0.012f), 0.03f) == c);
            }
            Check(car != null, "等到一辆在路上的车");
            if (car != null)
            {
                int liftsBefore = g.sim.lifts;
                var cp = g.sim.CarPos(car); var at = W(cp.x, cp.z, 0.015f);
                CCHandInput.SimHand[0] = Pinch(at, false); Step(1);
                CCHandInput.SimHand[0] = Pinch(at, true); Step(2);
                Check(car.state == "lifted", "在车上方 1.5 cm 捏 → 拎起");
                Check(g.sim.lifts == liftsBefore - 1, $"拎车次数 {liftsBefore} → {g.sim.lifts}");
                // 找一段离这辆车远、附近没有别的车的路
                var target = g.sim.net.pieces.Values.Where(p => p.kind == "road")
                    .Select(p => Net.PointAt(p, p.len / 2))
                    .Where(q => Hyp(q.x - cp.x, q.z - cp.z) > 0.15f && g.sim.cars.All(o => o == car || Hyp(g.sim.CarPos(o).x - q.x, g.sim.CarPos(o).z - q.z) > 0.12f))
                    .Cast<CrossingChief.Pose?>().FirstOrDefault();
                Check(target != null, "找到一段空路");
                if (target != null)
                {
                    var to = W(target.Value.x, target.Value.z, 0.05f);
                    for (int i = 1; i <= 20; i++) { CCHandInput.SimHand[0] = Pinch(Vector3.Lerp(at, to, i / 20f), true); Step(1); }
                    Check((anchor.position - (to + Vector3.down * 0.022f)).magnitude < 0.005f, "拎着时车跟手（拎车锚点在捏合点下方 2.2 cm）");
                    CCHandInput.SimHand[0] = Pinch(to, false); Step(2);
                    var np = g.sim.CarPos(car);
                    Check(car.state == "drive" && Hyp(np.x - target.Value.x, np.z - target.Value.z) < 0.04f, $"松手 → 放到空路上（离目标 {Hyp(np.x - target.Value.x, np.z - target.Value.z) * 100:0.0} cm）");
                }
                NoHands(); Step(2);
                int carsLifted = g.sim.cars.Count(c => c.state == "lifted");
                Tap(0, W(cp.x + 0.6f, cp.z + 0.6f, 0.015f));
                Check(g.sim.cars.Count(c => c.state == "lifted") == carsLifted, "空地上捏 → 不拎任何车");
            }

        done:
            NoHands();
            Object.DestroyImmediate(hi.gameObject); Object.DestroyImmediate(anchor.gameObject);
            return $"手势自测 {pass} 通过 / {fail} 失败\n" + log;
        }
    }
}
