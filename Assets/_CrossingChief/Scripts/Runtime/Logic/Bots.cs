// 测试机器人（原型 src/logic/bots.js 移植）：用和玩家一样的接口（两只手 + 捏灯 + 拎车）来玩。
// 用途：自测（堵车必输、正常打法能过）、难度模拟、编辑器里自动演示 / 截图。
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossingChief
{
    public class BotMem
    {
        public float actCd, liftCd;
        public Dictionary<string, float> hold = new Dictionary<string, float>();
        public List<string> holdOrder = new List<string>();
        public (string k, float cd)[] hands = { (null, 0), (null, 0) };
    }

    public static class Bots
    {
        public class Limit { public float act = 0.7f, hand = 0.5f; }

        struct App { public Car c; public string node, arm, conn; public float d, prio; }

        static List<App> Approaching(Sim sim)
        {
            var list = new List<App>();
            foreach (var c in sim.cars)
            {
                if (c.state != "drive") continue;
                var p = sim.net.pieces[c.pieces[c.pi]];
                if (p.kind != "road" || p.toNode == null) continue;
                list.Add(new App { c = c, node = p.toNode, arm = p.toArm, d = p.len - (c.s + c.len / 2), conn = c.pi + 1 < c.pieces.Count ? c.pieces[c.pi + 1] : null });
            }
            return list;
        }

        /// 正常打法：看排队切灯，用两只手挡住会冲突的车；lim != null 时按真人速度限制动作
        public static void Smart(Sim sim, float dt, BotMem mem, Limit lim = null)
        {
            var P = sim.net.pieces;
            var app = Approaching(sim);
            // 1) 灯
            foreach (var kv in sim.lights)
            {
                var L = kv.Value; var id = kv.Key;
                if (L.yellow > 0 || L.clear > 0 || L.green < Rules.MinGreen) continue;
                var dem = new Dictionary<string, float> { ["NS"] = 0, ["EW"] = 0 };
                string amb = null;
                foreach (var a in app)
                {
                    if (a.node != id || a.d > 0.3f) continue;
                    dem[Dir.Axis(a.arm)] += 1 + a.c.wait * 0.3f + (a.c.kind == "taxi" ? 0.5f : 0);
                    if (a.c.kind == "ambulance") amb = Dir.Axis(a.arm);
                }
                string g = L.phase, r = g == "NS" ? "EW" : "NS";
                bool want = (amb != null && amb == r) || (dem[g] == 0 && dem[r] > 0) || (dem[r] > dem[g] * 1.4f + 0.8f && L.green > 3.5f) || (dem[r] > 0 && L.green > 9);
                if (!want) continue;
                if (lim != null) { if (mem.actCd > 0) continue; mem.actCd = lim.act; }
                sim.ToggleLight(id);
            }
            // 2) 手：挡住“会被放进路口、但和别的车冲突”的车
            var goers = new List<(string conn, Car c)>();
            foreach (var c in sim.cars)
            {
                if (c.state != "drive") continue;
                var p = P[c.pieces[c.pi]];
                if (p.kind == "conn") goers.Add((p.id, c));
                else if (p.kind == "road" && p.toNode != null && c.committed && c.pi + 1 < c.pieces.Count) goers.Add((c.pieces[c.pi + 1], c));
            }
            var wants = app.Where(a => !a.c.committed && a.d < 0.13f && (!sim.MustStop(a.c) || sim.IsBlocked(a.node, a.arm)))
                .Select(a => { a.prio = a.c.kind == "ambulance" ? -0.5f : a.d; return a; }).OrderBy(a => a.prio).ToList();
            var chosen = new List<string>();
            foreach (var a in wants)
            {
                if (a.conn == null) continue;
                var conf = sim.net.conflicts.TryGetValue(a.conn, out var cl) ? cl : new List<string>();
                bool lightOk = a.c.kind == "ambulance" || (a.c.kind == "taxi" && a.c.angry) || sim.ArmGreen(a.node, a.arm);
                if (!lightOk) continue;
                bool clash = goers.Any(gg => conf.Contains(gg.conn) && gg.c != a.c);
                if (clash) { var k = a.node + ":" + a.arm; if (!chosen.Contains(k) && chosen.Count < 2) chosen.Add(k); }
                else goers.Add((a.conn, a.c));
            }
            // 3) 快撞上了：拎走一辆
            mem.liftCd -= dt; if (lim != null) mem.actCd -= dt;
            if (sim.lifts > 0 && mem.liftCd <= 0)
            {
                var live = sim.cars.Where(c => c.state == "drive").ToList();
                var fut = live.Select(c => { var q = sim.CarPos(c); return (c, x: q.x + q.hx * c.v * 0.35f, z: q.z + q.hz * c.v * 0.35f); }).ToList();
                bool done = false;
                for (int i = 0; i < fut.Count && !done; i++)
                    for (int j = i + 1; j < fut.Count && !done; j++)
                    {
                        var A = fut[i]; var B = fut[j];
                        if (sim.Stream(A.c) == sim.Stream(B.c)) continue;
                        if (Math.Sqrt((A.x - B.x) * (A.x - B.x) + (A.z - B.z) * (A.z - B.z)) < 0.04f)
                        {
                            var victim = A.c.kind == "ambulance" ? B.c : A.c;
                            var q = sim.CarPos(victim);
                            if ((lim == null || mem.actCd <= 0) && sim.LiftCar(victim.id))
                            {
                                sim.DropCar(victim.id, q.x - q.hx * 0.15f, q.z - q.hz * 0.15f, true);
                                mem.liftCd = lim != null ? 2.5f : 1; if (lim != null) mem.actCd = lim.act * 2;
                            }
                            done = true;
                        }
                    }
            }
            // 手保持一小段时间，避免抖动
            foreach (var k in chosen) { if (!mem.hold.ContainsKey(k)) mem.holdOrder.Add(k); mem.hold[k] = 0.5f; }
            foreach (var k in mem.holdOrder.ToList()) { mem.hold[k] -= dt; if (mem.hold[k] <= 0) { mem.hold.Remove(k); mem.holdOrder.Remove(k); } }
            var keys = mem.holdOrder.OrderByDescending(k => mem.hold[k]).Take(2).ToList();
            if (lim != null)
            {
                for (int i = 0; i < 2; i++) mem.hands[i].cd -= dt;
                var keep = mem.hands.Select(h => h.k).Where(k => k != null && keys.Contains(k)).ToList();
                var fresh = new Queue<string>(keys.Where(k => !keep.Contains(k)));
                for (int i = 0; i < 2; i++)
                {
                    var h = mem.hands[i];
                    if (h.k != null && keys.Contains(h.k)) continue;
                    if (h.cd > 0) continue;
                    string nk = fresh.Count > 0 ? fresh.Dequeue() : null;
                    if (nk != h.k) mem.hands[i] = (nk, lim.hand);
                }
                keys = mem.hands.Select(h => h.k).Where(k => k != null).ToList();
            }
            var inputs = keys.Select(k => { var p = k.Split(':'); var b = sim.BoxOf(p[0], p[1]); return new HandInput { x = b.cx, z = b.cz, h = 0.08f, active = true }; }).ToList();
            while (inputs.Count < 2) inputs.Add(new HandInput { x = 9, z = 9, h = 1, active = false });
            sim.SetHands(inputs.ToArray());
        }

        public static void Human(Sim sim, float dt, BotMem mem) => Smart(sim, dt, mem, new Limit());

        /// 一直堵着：从不换灯，两只手挡住第一个路口绿灯方向的两个入口
        public static void Stall(Sim sim, float dt, BotMem mem)
        {
            var node = sim.net.nodes.Values.First();
            sim.lights.TryGetValue(node.id, out var L);
            var green = node.armList.Where(a => L == null || Dir.Axis(a) == L.phase).Take(2).ToList();
            var inputs = green.Select(arm => { var b = sim.BoxOf(node.id, arm); return new HandInput { x = b.cx, z = b.cz, h = 0.08f, active = true }; }).ToList();
            while (inputs.Count < 2) inputs.Add(new HandInput { x = 9, z = 9, h = 1, active = false });
            sim.SetHands(inputs.ToArray());
        }

        public static void Idle(Sim sim, float dt, BotMem mem) => sim.SetHands();

        public static Sim Run(Level lv, Action<Sim, float, BotMem> bot, uint? seed = null, float dt = 1 / 30f)
        {
            var sim = new Sim(lv, seed);
            var mem = new BotMem();
            int guard = 0;
            while (sim.state == "play" && guard++ < 60 * 60 * 10) { bot(sim, dt, mem); sim.Step(dt); sim.DrainEvents(); }
            return sim;
        }
    }
}
