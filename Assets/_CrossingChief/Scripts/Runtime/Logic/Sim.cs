// 街口指挥家（原路口指挥官）：规则核心。从 Three.js 原型 src/logic/sim.js 逐行移植（纯 C#，可在编辑器里跑自测和难度模拟）。
// 核心规则：车只认红绿灯和手，不会主动让车；只在路口冲突区撞。
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossingChief
{
    public class CarType { public float len, wid, v0, patienceTime; }

    public static class CarTypes
    {
        public static readonly Dictionary<string, CarType> All = new Dictionary<string, CarType>
        {
            ["sedan"] = new CarType { len = 0.055f, wid = 0.030f, v0 = 0.100f, patienceTime = 14 },
            ["lowrider"] = new CarType { len = 0.062f, wid = 0.030f, v0 = 0.095f, patienceTime = 14 },
            ["hotrod"] = new CarType { len = 0.050f, wid = 0.030f, v0 = 0.115f, patienceTime = 12 },
            ["icecream"] = new CarType { len = 0.060f, wid = 0.032f, v0 = 0.080f, patienceTime = 16 },
            ["taxi"] = new CarType { len = 0.055f, wid = 0.030f, v0 = 0.105f, patienceTime = 8 },
            ["truck"] = new CarType { len = 0.100f, wid = 0.034f, v0 = 0.075f, patienceTime = 16 },
            ["ambulance"] = new CarType { len = 0.065f, wid = 0.032f, v0 = 0.140f, patienceTime = 99 },
        };
    }

    public static class Rules
    {
        public const float MinGreen = 2.0f;   // 换向后新绿灯至少保持的秒数（防止狂捏卡黄灯）
        public const float Yellow = 1.2f;     // 黄灯
        public const float Clear = 0.8f;      // 黄灯后的自动清空（只在换向过程中出现）
        public const float HandDwell = 0.15f; // 手进入 / 离开判定盒要持续多久才算（滞回）
        public const float HandMinH = 0f, HandMaxH = 0.22f;
        public const float LongBlock = 8;     // 同一入口挡超过这么久 → 那里耐心消耗 ×2 + 提示
        public const int JamPending = 3;      // 入口外排队车数达到这个数开始算堵死
        public const float JamTime = 5;
        public const float HonkEvery = 3;
        public const int MaxLifts = 3;
        public const int LiftRecharge = 10;   // 连续顺利放行多少辆回复一次拎车
        public const int MaxCrashes = 3;
        public const float AmbLate = 10, AmbWarn = 2.5f;
        public const float IdmA = 0.25f, IdmB = 0.4f, IdmS0 = 0.014f, IdmT = 0.45f, IdmBMax = 2.0f;
        public const float TapeOff = 0.012f, TapeGap = 0.02f;   // 警戒胶带在停车线外 1.2 cm；被手挡时车头停在胶带外 2 cm
    }

    public class Car
    {
        public int id; public string kind; public float len, wid, v0, patienceTime;
        public List<string> pieces; public int pi; public float s, v;
        public string state = "drive"; // drive / lifted
        public float patience = 1; public bool angry, committed, exited, late;
        public string dest, entry; public float age, wait, honkT, hue, showWait; public int nodes;
    }

    public class Light { public string phase; public float yellow, clear, green; public string next; }
    public class HandState { public string arm, cand; public float enterT, exitT; }
    public struct HandInput { public float x, z, h; public bool active; }

    public class Spawner { public string id, node, arm, piece; public float rate, next; public int pending; }

    public class SimEvent
    {
        public string t; public Car car, a, b; public Pose pa, pb; public float x, z;
        public string node, arm, entry, reason, phase; public int stars, nodes; public bool first;
    }

    public class Mulberry32
    {
        uint a;
        public Mulberry32(uint seed) { a = seed; }
        public double Next()
        {
            unchecked
            {
                a += 0x6D2B79F5;
                uint t = a;
                t = (uint)((t ^ (t >> 15)) * (t | 1));
                t ^= t + (uint)((t ^ (t >> 7)) * (t | 61));
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
        public string PickWeighted(Dictionary<string, float> table)
        {
            float sum = table.Values.Sum();
            double r = Next() * sum;
            foreach (var kv in table) { r -= kv.Value; if (r <= 0) return kv.Key; }
            return table.Keys.First();
        }
    }

    public class Sim
    {
        public readonly Level level; public readonly Net net; readonly Mulberry32 rnd;
        public float t; public List<Car> cars = new List<Car>(); List<SimEvent> events = new List<SimEvent>();
        public string state = "play", loseReason; // play / won / lost
        public int passed, crashes, honks, score, waves, combo, bestCombo, streak, lifts; public bool liftsEnabled;
        public float totalWait; public int waitSamples;
        public Dictionary<string, Light> lights = new Dictionary<string, Light>();
        public HandState[] hands = { new HandState(), new HandState() };
        public Dictionary<string, float> armBlock = new Dictionary<string, float>();
        public List<Spawner> spawners;
        public float jamTimer; public string jamEntry;
        class Sched { public Level.Spawn s; public bool warned, done; }
        readonly List<Sched> schedule, script;
        HandInput[] handsIn = new HandInput[0];
        static int NextId = 1;

        public Sim(Level lv, uint? seed = null)
        {
            level = lv; net = Net.Build(lv.map); rnd = new Mulberry32(seed ?? lv.seed);
            lifts = lv.lifts; liftsEnabled = lv.lifts > 0;
            foreach (var n in net.nodes.Values) if (n.light) lights[n.id] = new Light { phase = n.phase ?? "NS", green = Rules.MinGreen };
            spawners = net.entries.Select(e => new Spawner { id = e.id, node = e.node, arm = e.arm, piece = e.piece, rate = lv.RateFor(e.id) }).ToList();
            foreach (var sp in spawners) sp.next = NextGap(sp) * (float)rnd.Next();
            schedule = lv.ambulances.Select(a => new Sched { s = a }).ToList();
            script = lv.script.Select(a => new Sched { s = a }).ToList();
        }

        float NextGap(Spawner sp)
        {
            if (sp.rate <= 0) return 1e9f;
            float mean = 60 / sp.rate * (show ? 0.4f : 1f);                  // 结局表演：车多一点才热闹（路口智能放行，车多了自动暂停出车，不会堵）
            return Math.Max(1.1f, -(float)Math.Log(1 - rnd.Next()) * mean);
        }

        void Emit(SimEvent e) => events.Add(e);
        // 双缓冲（11-27 掉帧巡检：原来每步 new 一个 List，一秒 60 个）。返回的列表在下一次 DrainEvents 之前有效
        List<SimEvent> eventsSpare = new List<SimEvent>();
        public List<SimEvent> DrainEvents() { var e = events; events = eventsSpare; events.Clear(); eventsSpare = e; return e; }

        // ---------------- 玩家操作 ----------------
        public void SetHands(params HandInput[] list) => handsIn = list;

        public bool ToggleLight(string nodeId)
        {
            if (!lights.TryGetValue(nodeId, out var L) || state != "play") return false;
            if (L.yellow > 0 || L.clear > 0 || L.green < Rules.MinGreen) { Emit(new SimEvent { t = "denied", node = nodeId }); return false; }
            L.yellow = Rules.Yellow; L.next = L.phase == "NS" ? "EW" : "NS";
            Emit(new SimEvent { t = "toggle", node = nodeId, phase = L.next });
            return true;
        }
        public bool CanToggle(string nodeId) => lights.TryGetValue(nodeId, out var L) && L.yellow <= 0 && L.clear <= 0 && L.green >= Rules.MinGreen;

        public bool LiftCar(int id)
        {
            if (state != "play" || lifts <= 0) return false;
            var c = cars.FirstOrDefault(k => k.id == id);
            if (c == null || c.state != "drive") return false;
            c.state = "lifted"; lifts--;
            Emit(new SimEvent { t = "lift", car = c });
            return true;
        }

        /// 把拎着的车放到 (x,z)；force 时找最近的空位强制放下
        public bool DropCar(int id, float x, float z, bool force = false)
        {
            var c = cars.FirstOrDefault(k => k.id == id);
            if (c == null || c.state != "lifted") return false;
            Piece bestP = null; float bestS = 0, bestScore = float.MaxValue;
            foreach (var p in net.pieces.Values)
            {
                if (p.kind != "road") continue;
                var pr = Net.Project(p, x, z);
                if (pr.d > (force ? 1 : 0.04f)) continue;
                float s = Math.Max(c.len / 2 + 0.005f, Math.Min(p.len - c.len / 2 - 0.005f, pr.s));
                float? spot = force ? FreeSpotNear(p, s, c) : (IsFree(p.id, s, c) ? s : (float?)null);
                if (spot == null) continue;
                float sc = pr.d + (force ? Math.Abs(spot.Value - pr.s) : 0);
                if (sc < bestScore) { bestScore = sc; bestP = p; bestS = spot.Value; }
            }
            if (bestP == null) return false;
            var route = RouteFromPiece(bestP, c);
            if (route == null) return false;
            c.pieces = route; c.pi = 0; c.s = bestS; c.v = 0; c.committed = false;
            c.state = "drive"; c.patience = Math.Max(c.patience, 0.6f); c.angry = false;
            Emit(new SimEvent { t = "drop", car = c });
            return true;
        }

        bool IsFree(string pid, float s, Car me)
        {
            foreach (var k in cars)
            {
                if (k == me || k.state != "drive" || k.pieces[k.pi] != pid) continue;
                if (Math.Abs(k.s - s) < (k.len + me.len) / 2 + 0.012f) return false;
            }
            return true;
        }
        float? FreeSpotNear(Piece p, float s, Car me)
        {
            for (float d = 0; d < p.len; d += 0.01f)
                foreach (var q in new[] { s + d, s - d })
                {
                    if (q < me.len / 2 || q > p.len - me.len / 2) continue;
                    if (IsFree(p.id, q, me)) return q;
                }
            return null;
        }
        List<string> RouteFromPiece(Piece p, Car c)
        {
            if (p.toEdge) return new List<string> { p.id };
            var rest = net.RouteFrom(p.toNode, p.toArm, c.dest);
            if (rest == null)
            {
                var opts = net.exits.Where(e => net.RouteFrom(p.toNode, p.toArm, e.id) != null).ToList();
                if (opts.Count == 0) return null;
                c.dest = opts[(int)(rnd.Next() * opts.Count)].id;
                rest = net.RouteFrom(p.toNode, p.toArm, c.dest);
            }
            var r = new List<string> { p.id }; r.AddRange(rest); return r;
        }

        // ---------------- 查询 ----------------
        public bool ArmGreen(string nodeId, string arm)
        {
            if (!lights.TryGetValue(nodeId, out var L)) return true;
            if (L.yellow > 0 || L.clear > 0) return false;
            return Dir.Axis(arm) == L.phase;
        }
        /// none / green / yellow / red
        public string ArmState(string nodeId, string arm)
        {
            if (!lights.TryGetValue(nodeId, out var L)) return "none";
            if (L.yellow > 0) return Dir.Axis(arm) == L.phase ? "yellow" : "red";
            if (L.clear > 0) return "red";
            return Dir.Axis(arm) == L.phase ? "green" : "red";
        }
        public bool IsBlocked(string nodeId, string arm)
        {
            // 不拼字符串、不用 LINQ（每步每辆车都要问）：hands[i].arm 形如 "节点:方向"
            foreach (var h in hands)
            {
                var a = h.arm; int n = nodeId.Length;
                if (a != null && a.Length == n + 1 + arm.Length && a[n] == ':' && string.CompareOrdinal(a, 0, nodeId, 0, n) == 0 && string.CompareOrdinal(a, n + 1, arm, 0, arm.Length) == 0) return true;
            }
            return false;
        }
        public Pose CarPos(Car c) => Net.PointAt(net.pieces[c.pieces[c.pi]], c.s);
        public string NextTurn(Car c)
        {
            for (int i = c.pi; i < c.pieces.Count; i++)
            {
                var p = net.pieces[c.pieces[i]];
                if (p.kind == "conn") return i == c.pi && c.s > p.len * 0.5f ? null : p.turn;
            }
            return null;
        }
        public HandBox BoxOf(string nodeId, string arm) => net.boxes.FirstOrDefault(b => b.node == nodeId && b.arm == arm);

        // ---------------- 每帧推进 ----------------
        /// 结局“全城畅通”表演模式（11-27 用户：结局里车停在路口原地跳、按喇叭，像堵车在催 → 要真的畅通）：
        /// 赢了之后规则层接着走，但不看红绿灯和手，路口改“智能放行”（横穿的车清空了才进，不会撞、也不用等灯）；
        /// 不耗耐心、不按喇叭、不判撞车、不判输赢。出车照常，车一直在城里开。
        public bool show;
        public void StartShow()
        {
            show = true;
            foreach (var c in cars) { c.angry = false; c.patience = 1; }
            // 还没进路口的车改成一路直行出城（不用等原来要转弯的车慢慢清走）
            foreach (var c in cars)
            {
                if (c.state != "drive") continue;
                var p = net.pieces[c.pieces[c.pi]];
                if (p.kind != "road" || p.toEdge || p.toNode == null || c.committed) continue;
                var ex = net.exits.FirstOrDefault(e => net.RouteFrom(p.toNode, p.toArm, e.id) is List<string> r && r.All(pid => net.pieces[pid].kind != "conn" || net.pieces[pid].turn == "S"));
                if (ex == null) continue;
                var rest = net.RouteFrom(p.toNode, p.toArm, ex.id);
                var route = new List<string> { p.id }; route.AddRange(rest);
                c.pieces = route; c.pi = 0; c.dest = ex.id;
            }
            foreach (var sp in spawners) { sp.pending = 0; sp.next = (float)rnd.Next() * 0.6f; }
            foreach (var h in hands) { h.arm = null; h.cand = null; }
        }

        public void Step(float dt)
        {
            if (show)
            {
                // 结局表演：路上车太多就先不出新车（满街车进结局时先让车开走、腾出路），少了再出
                t += dt;
                int driving = 0; foreach (var k in cars) if (k.state == "drive") driving++;
                if (driving < spawners.Count * 1.2f) Spawn(dt);
                else foreach (var sp in spawners) sp.pending = 0;
                Grant(); Drive(dt); return;
            }
            if (state != "play") return;
            t += dt;
            UpdateHands(dt); UpdateLights(dt); Spawn(dt); Drive(dt); Collide(); CheckEnd(dt);
        }

        // 每个路口这一帧的“通行证”：停车线前等着、而且前方出口有空位的车里，等得最久的那辆（一样久按编号）。
        // 横向的车只让拿通行证的那辆 —— 不会因为让一辆“出口满了、根本进不去”的车而全城互等（11-27 实测满街车时死锁）。
        readonly Dictionary<string, Car> grant = new Dictionary<string, Car>();
        void Grant()
        {
            grant.Clear();
            var occ = Occupancy();
            foreach (var k in cars)
            {
                if (k.state != "drive" || k.committed || k.pi + 1 >= k.pieces.Count) continue;
                var kp = net.pieces[k.pieces[k.pi]]; if (kp.kind != "road" || kp.toNode == null) continue;
                if (kp.len - (k.s + k.len / 2) > 0.03f || k.v > 0.02f) continue;          // 不在停车线前等
                if (!ExitRoom(k, occ)) continue;                                           // 出口满了，给它也进不去
                if (!grant.TryGetValue(kp.toNode, out var g) || k.showWait > g.showWait + 0.05f || (Math.Abs(k.showWait - g.showWait) <= 0.05f && k.id < g.id)) grant[kp.toNode] = k;
            }
        }

        bool ExitRoom(Car c, Dictionary<string, List<Car>> occ)
        {
            if (c.pi + 2 < c.pieces.Count && occ.TryGetValue(c.pieces[c.pi + 2], out var outCars))
            {
                float rear = float.MaxValue;
                foreach (var k in outCars) rear = Math.Min(rear, k.s - k.len / 2);
                if (rear < c.len + 0.02f) return false;
            }
            return true;
        }

        /// 表演模式的路口放行：c 前面那个路口里（或马上要进去）有没有和它路线冲突的车。
        /// 同一个入口进来的、正对面直行的不冲突；其余都冲突（等它们过完再进）。
        bool CrossBusy(Car c, Dictionary<string, List<Car>> occ)
        {
            if (c.pi + 1 >= c.pieces.Count) return false;
            var mine = net.pieces[c.pieces[c.pi + 1]]; if (mine.kind != "conn") return false;
            bool Conflict(Piece other) => other.inArm != mine.inArm && !(mine.turn == "S" && other.turn == "S" && other.inArm == Dir.Opp(mine.inArm));
            // 用每辆车的实时位置（不用帧开头的占用表：车在这一帧里刚从路段进到路口时，“占路口”标记会被清掉、占用表还没更新 → 横向的车以为路口空着，11-27 实测撞在一起）
            foreach (var k in cars)
            {
                if (k == c || k.state != "drive") continue;
                var kp = net.pieces[k.pieces[k.pi]];
                if (kp.kind == "conn") { if (kp.node == mine.node && Conflict(kp)) return true; continue; }   // 已经在路口里
                if (k.committed && k.pi + 1 < k.pieces.Count)                                                  // 马上要进
                {
                    var next = net.pieces[k.pieces[k.pi + 1]];
                    if (next.kind == "conn" && next.node == mine.node && Conflict(next)) return true;
                }
                if (k.pi >= 1)                                                                                  // 刚转出去、车尾还在路口里
                {
                    var prev = net.pieces[k.pieces[k.pi - 1]];
                    if (prev.kind == "conn" && prev.node == mine.node && k.s - k.len / 2 < 0.012f && Conflict(prev)) return true;
                }
            }
            // 先到先走：这个路口的通行证在横向的车手里，我让它
            if (grant.TryGetValue(mine.node, out var gk) && gk != c && gk.pi + 1 < gk.pieces.Count && Conflict(net.pieces[gk.pieces[gk.pi + 1]])) return true;
            return false;
        }

        void UpdateHands(float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                var h = hands[i];
                string cand = null;
                if (i < handsIn.Length)
                {
                    var inp = handsIn[i];
                    if (inp.active && inp.h >= Rules.HandMinH && inp.h <= Rules.HandMaxH)
                    {
                        var b = net.BoxAt(inp.x, inp.z, h.arm != null ? 0.01f : 0);
                        if (b != null) cand = b.Key;
                    }
                }
                if (cand == h.arm) { h.exitT = 0; h.enterT = 0; h.cand = cand; continue; }
                if (cand != h.cand) { h.cand = cand; h.enterT = 0; }
                h.enterT += dt; h.exitT += dt;
                if (cand != null && h.enterT >= Rules.HandDwell) { h.arm = cand; h.exitT = 0; Emit(new SimEvent { t = "block", arm = cand }); }
                else if (cand == null && h.arm != null && h.exitT >= Rules.HandDwell) { Emit(new SimEvent { t = "unblock", arm = h.arm }); h.arm = null; }
            }
            // 挡着的入口累计时长（去 LINQ：原来每步建一个 HashSet + 一个 List）
            tmpKeys.Clear();
            foreach (var k in armBlock.Keys) { bool on = false; foreach (var h in hands) if (h.arm == k) on = true; if (!on) tmpKeys.Add(k); }
            foreach (var k in tmpKeys) armBlock.Remove(k);
            for (int i = 0; i < hands.Length; i++)
            {
                var k = hands[i].arm; if (k == null) continue;
                bool dup = false; for (int j = 0; j < i; j++) if (hands[j].arm == k) dup = true;
                if (dup) continue;
                armBlock.TryGetValue(k, out float before);
                armBlock[k] = before + dt;
                if (before < Rules.LongBlock && armBlock[k] >= Rules.LongBlock) Emit(new SimEvent { t = "hint", arm = k });
            }
        }

        void UpdateLights(float dt)
        {
            foreach (var kv in lights)
            {
                var L = kv.Value;
                if (L.yellow > 0) { L.yellow -= dt; if (L.yellow <= 0) { L.yellow = 0; L.clear = Rules.Clear; } }
                else if (L.clear > 0) { L.clear -= dt; if (L.clear <= 0) { L.clear = 0; L.phase = L.next; L.green = 0; Emit(new SimEvent { t = "phase", node = kv.Key, phase = L.phase }); } }
                else L.green += dt;
            }
        }

        void Spawn(float dt)
        {
            foreach (var a in schedule)
            {
                if (!a.warned && t >= a.s.t - Rules.AmbWarn) { a.warned = true; Emit(new SimEvent { t = "ambWarn", entry = a.s.entry }); }
                if (!a.done && t >= a.s.t)
                {
                    var sp = spawners.FirstOrDefault(s => s.id == a.s.entry);
                    if (sp != null && RoomAt(sp)) { a.done = true; MakeCar(sp, "ambulance", a.s.dest); }
                }
            }
            foreach (var a in script)
                if (!a.done && t >= a.s.t)
                {
                    var sp = spawners.FirstOrDefault(s => s.id == a.s.entry);
                    if (sp != null && RoomAt(sp)) { a.done = true; MakeCar(sp, a.s.kind ?? "sedan", a.s.dest); }
                }
            foreach (var sp in spawners)
            {
                sp.next -= dt;
                if (sp.next <= 0) { sp.pending++; sp.next = NextGap(sp); }
                if (sp.pending > 0 && RoomAt(sp)) { sp.pending--; MakeCar(sp, rnd.PickWeighted(level.mix)); }
            }
        }

        bool RoomAt(Spawner sp)
        {
            float rear = float.MaxValue;
            foreach (var k in cars) if (k.state == "drive" && k.pieces[k.pi] == sp.piece) rear = Math.Min(rear, k.s - k.len / 2);
            return rear > 0.11f;
        }

        string PickDest(Spawner sp)
        {
            // 结局表演：八成的车一路直行穿过全城（直行和对向直行不冲突，路口过得最快，看起来最“畅通”）
            if (show && rnd.Next() < 0.8f)
            {
                var straight = net.exits.Where(e => e.id != sp.id && net.RouteFrom(sp.node, sp.arm, e.id) is List<string> r && r.All(pid => net.pieces[pid].kind != "conn" || net.pieces[pid].turn == "S")).ToList();
                if (straight.Count > 0) return straight[(int)(rnd.Next() * straight.Count)].id;
            }
            if (level.turns != null)
            {
                for (int tries = 0; tries < 8; tries++)
                {
                    string turn = rnd.PickWeighted(level.turns);
                    var n = net.nodes[sp.node];
                    string outArm = n.armList.FirstOrDefault(b => b != sp.arm && net.pieces.TryGetValue($"c:{n.id}:{sp.arm}:{b}", out var cp) && cp.turn == turn);
                    if (outArm == null) continue;
                    if (n.arms[outArm] == "edge") return $"{n.id}:{outArm}";
                    var opts = net.exits.Where(e => e.id != sp.id && net.RouteFrom(sp.node, sp.arm, e.id) is List<string> r && r[0] == $"c:{n.id}:{sp.arm}:{outArm}").ToList();
                    if (opts.Count > 0) return opts[(int)(rnd.Next() * opts.Count)].id;
                }
            }
            var all = net.exits.Where(e => e.id != sp.id && net.RouteFrom(sp.node, sp.arm, e.id) != null).ToList();
            return all[(int)(rnd.Next() * all.Count)].id;
        }

        Car MakeCar(Spawner sp, string kind, string dest = null)
        {
            var T = CarTypes.All[kind];
            dest ??= PickDest(sp);
            var rest = net.RouteFrom(sp.node, sp.arm, dest);
            var pieces = new List<string> { sp.piece }; pieces.AddRange(rest);
            var c = new Car
            {
                id = NextId++, kind = kind, len = T.len, wid = T.wid, v0 = T.v0, patienceTime = T.patienceTime,
                pieces = pieces, pi = 0, s = T.len / 2 + 0.002f, v = T.v0 * 0.8f, dest = dest, entry = sp.id, hue = (float)rnd.Next(),
            };
            cars.Add(c);
            Emit(new SimEvent { t = "spawn", car = c });
            return c;
        }

        // 复用（11-27 掉帧巡检：原来每步 new 一个字典 + 每段路一个 List）。返回的表在下一次 Occupancy() 之前有效
        readonly Dictionary<string, List<Car>> occMap = new Dictionary<string, List<Car>>();
        readonly Stack<List<Car>> occPool = new Stack<List<Car>>();
        Dictionary<string, List<Car>> Occupancy()
        {
            foreach (var l in occMap.Values) { l.Clear(); occPool.Push(l); }
            occMap.Clear();
            foreach (var c in cars)
            {
                if (c.state != "drive") continue;
                var pid = c.pieces[c.pi];
                if (!occMap.TryGetValue(pid, out var l)) { l = occPool.Count > 0 ? occPool.Pop() : new List<Car>(); occMap[pid] = l; }
                l.Add(c);
            }
            return occMap;
        }
        readonly List<Car> leaderCands = new List<Car>(), goneTmp = new List<Car>(), liveTmp = new List<Car>();
        readonly List<string> tmpKeys = new List<string>();
        readonly HashSet<string> longBlockedTmp = new HashSet<string>();
        readonly HashSet<Car> hitTmp = new HashSet<Car>();

        (float gap, float v) Leader(Car c, Dictionary<string, List<Car>> occ)
        {
            var P = net.pieces;
            float bestGap = float.MaxValue, bestV = 0;
            string pid = c.pieces[c.pi];
            float front = c.s + c.len / 2;
            if (occ.TryGetValue(pid, out var same))
                foreach (var k in same)
                {
                    if (k == c || k.s <= c.s) continue;
                    float g = k.s - k.len / 2 - front;
                    if (g < bestGap) { bestGap = g; bestV = k.v; }
                }
            var cur = P[pid];
            if (cur.kind == "conn")
                foreach (var kv in occ)
                {
                    var sp = P[kv.Key];
                    if (kv.Key == pid || sp.kind != "conn" || sp.node != cur.node || sp.inArm != cur.inArm) continue;
                    foreach (var k in kv.Value)
                    {
                        if (k.s <= c.s || k.s - c.s > 0.08f) continue;
                        float g = k.s - k.len / 2 - front;
                        if (g < bestGap) { bestGap = g; bestV = k.v; }
                    }
                }
            if (bestGap < float.MaxValue) return (bestGap, bestV);
            float dist = P[pid].len - front;
            for (int i = c.pi + 1; i < c.pieces.Count && dist < 0.5f; i++)
            {
                var p = P[c.pieces[i]];
                var cands = leaderCands; cands.Clear();
                if (p.kind == "conn")
                {
                    foreach (var kv in occ)
                    {
                        var sp = P[kv.Key];
                        if (sp.kind == "conn" && sp.node == p.node && sp.inArm == p.inArm) foreach (var k in kv.Value) if (k.s < 0.08f) cands.Add(k);
                    }
                    if (occ.TryGetValue(p.id, out var own)) cands.AddRange(own);
                }
                else if (occ.TryGetValue(p.id, out var on)) cands.AddRange(on);
                foreach (var k in cands)
                {
                    float g = dist + k.s - k.len / 2;
                    if (g < bestGap) { bestGap = g; bestV = k.v; }
                }
                if (bestGap < float.MaxValue) return (bestGap, bestV);
                dist += p.len;
            }
            return (bestGap, bestV);
        }

        public bool MustStop(Car c, Dictionary<string, List<Car>> occ = null)
        {
            occ ??= Occupancy();
            var p = net.pieces[c.pieces[c.pi]];
            if (p.kind != "road" || p.toNode == null) return false;
            if (show)
            {
                if (CrossBusy(c, occ)) return true;                 // 结局表演：路口智能放行，不看灯和手
            }
            else
            {
                if (IsBlocked(p.toNode, p.toArm)) return true;
                bool ignoresLight = c.kind == "ambulance" || (c.kind == "taxi" && c.angry);
                if (!ignoresLight && !ArmGreen(p.toNode, p.toArm)) return true;
            }
            // 不堵路口：出口车道没有空位就不进
            if (c.pi + 2 < c.pieces.Count && occ.TryGetValue(c.pieces[c.pi + 2], out var outCars))
            {
                float rear = float.MaxValue;
                foreach (var k in outCars) rear = Math.Min(rear, k.s - k.len / 2);
                if (rear < c.len + 0.02f) return true;
            }
            return false;
        }

        void Drive(float dt)
        {
            var P = net.pieces;
            var occ = Occupancy();
            var longBlocked = longBlockedTmp; longBlocked.Clear();
            foreach (var kv in armBlock) if (kv.Value >= Rules.LongBlock) longBlocked.Add(kv.Key);
            foreach (var c in cars)
            {
                if (c.state != "drive") continue;
                c.age += dt;
                var p = P[c.pieces[c.pi]];
                float front = c.s + c.len / 2;
                float lineGap = float.MaxValue;
                if (p.kind == "road" && p.toNode != null)
                {
                    float dLine = p.len - front;
                    if (!c.committed)
                    {
                        bool stop = MustStop(c, occ);
                        if (!stop && dLine < (show ? 0.05f : 0.012f)) c.committed = true;    // 表演模式提前 5 cm 占路口，横向来车早点看见、早点减速
                        else if (stop)
                        {
                            bool canStop = c.v * c.v / (2 * 0.9f) <= dLine + 0.004f;
                            if (!canStop && dLine < 0.03f && !show) c.committed = true;     // 表演模式：来不及也不硬闯（急刹）
                            else
                            {
                                lineGap = Math.Max(0.0005f, dLine + Rules.IdmS0 - 0.004f);
                                // 被手挡（警戒胶带拉起来了）：车头停在胶带外 2 cm（11-27 用户：别紧贴胶带，留跟车距离）。
                                // 胶带在停车线外 1.2 cm（CityFx.BuildTapes）；来不及在胶带外停住就照旧停在停车线
                                float back = Rules.TapeOff + Rules.TapeGap;
                                if (!show && IsBlocked(p.toNode, p.toArm) && c.v * c.v / (2 * 0.9f) <= dLine - back + 0.004f)
                                    lineGap = Math.Max(0.0005f, dLine - back + Rules.IdmS0 - 0.004f);
                            }
                        }
                    }
                }
                var (gap, lv) = Leader(c, occ);
                if (lineGap < gap) { gap = lineGap; lv = 0; }
                float dv = c.v - lv;
                float sStar = Rules.IdmS0 + Math.Max(0, c.v * Rules.IdmT + c.v * dv / (2 * (float)Math.Sqrt(Rules.IdmA * Rules.IdmB)));
                float acc = Rules.IdmA * (1 - (float)Math.Pow(c.v / c.v0, 4) - (gap < float.MaxValue ? (float)Math.Pow(sStar / Math.Max(gap, 0.0005f), 2) : 0));
                acc = Math.Max(-Rules.IdmBMax, acc);
                c.v = Math.Max(0, c.v + acc * dt);
                if (gap < 0.002f && lv < 0.01f) c.v = 0;
                c.s += c.v * dt;
                while (c.s > P[c.pieces[c.pi]].len)
                {
                    float L0 = P[c.pieces[c.pi]].len;
                    if (c.pi == c.pieces.Count - 1) { c.exited = true; break; }
                    c.s -= L0; c.pi++; c.committed = false; c.angry = false;
                    if (P[c.pieces[c.pi]].kind == "conn") c.nodes++;
                }
                if (show) c.showWait = c.v < 0.012f ? c.showWait + dt : 0;
                if (c.v < 0.012f && !show)
                {
                    c.wait += dt;
                    bool inLong = p.kind == "road" && p.toNode != null && longBlocked.Contains(p.toNode + ":" + p.toArm);
                    c.patience -= dt / c.patienceTime * (inLong ? 2 : 1);
                    if (c.patience <= 0)
                    {
                        c.patience = 0;
                        if (!c.angry) { c.angry = true; c.honkT = 0; honks++; score = Math.Max(0, score - 5); combo = 0; Emit(new SimEvent { t = "honk", car = c, first = true }); }
                        else { c.honkT += dt; if (c.honkT >= Rules.HonkEvery) { c.honkT = 0; Emit(new SimEvent { t = "honk", car = c }); } }
                    }
                }
                else if (c.v > 0.04f) c.patience = Math.Min(1, c.patience + dt / 20);
                if (c.kind == "ambulance" && !c.late && c.age > Rules.AmbLate)
                {
                    c.late = true; score = Math.Max(0, score - 50); combo = 0;
                    Emit(new SimEvent { t = "ambLate", car = c });
                }
            }
            var gone = goneTmp; gone.Clear(); foreach (var c in cars) if (c.exited) gone.Add(c);
            foreach (var c in gone)
            {
                passed++; combo++; streak++;
                bestCombo = Math.Max(bestCombo, combo);
                totalWait += c.wait; waitSamples++;
                score += (int)Math.Round(10 * (1 + Math.Floor(combo / 10.0) * 0.5));
                if (c.nodes >= 2 && c.wait < 0.3f) { waves++; score += 15; Emit(new SimEvent { t = "wave", car = c, nodes = c.nodes }); }
                if (liftsEnabled && streak % Rules.LiftRecharge == 0 && lifts < Rules.MaxLifts) { lifts++; Emit(new SimEvent { t = "liftGain" }); }
                Emit(new SimEvent { t = "pass", car = c });
            }
            if (gone.Count > 0) cars.RemoveAll(c => c.exited);
        }

        public string Stream(Car c)
        {
            var p = net.pieces[c.pieces[c.pi]];
            if (p.kind == "conn") return p.node + ":" + p.inArm;
            if (p.kind == "road" && p.toNode != null) return p.toNode + ":" + p.toArm;
            return "piece:" + p.id;
        }

        // 碰撞（11-27 掉帧巡检：去掉 LINQ、每辆车的 List、每对车拼两个字符串比“车流”；逻辑不变）
        struct Geo3 { public float ax, az, bx, bz, cx, cz, r; public bool three; public Pose q; }
        Geo3[] geoTmp = new Geo3[32];
        static bool SameStream(Net net, Car a, Car b)
        {
            var pa = net.pieces[a.pieces[a.pi]]; var pb = net.pieces[b.pieces[b.pi]];
            string a1, a2, b1, b2;
            if (pa.kind == "conn") { a1 = pa.node; a2 = pa.inArm; } else if (pa.kind == "road" && pa.toNode != null) { a1 = pa.toNode; a2 = pa.toArm; } else { a1 = "piece:"; a2 = pa.id; }
            if (pb.kind == "conn") { b1 = pb.node; b2 = pb.inArm; } else if (pb.kind == "road" && pb.toNode != null) { b1 = pb.toNode; b2 = pb.toArm; } else { b1 = "piece:"; b2 = pb.id; }
            return a1 == b1 && a2 == b2;
        }
        void Collide()
        {
            var live = liveTmp; live.Clear(); foreach (var c in cars) if (c.state == "drive") live.Add(c);
            if (geoTmp.Length < live.Count) geoTmp = new Geo3[live.Count * 2];
            for (int i = 0; i < live.Count; i++)
            {
                var c = live[i]; var q = CarPos(c); float r = c.wid / 2, off = c.len / 2 - r;
                geoTmp[i] = new Geo3 { ax = q.x + q.hx * off, az = q.z + q.hz * off, bx = q.x - q.hx * off, bz = q.z - q.hz * off, cx = q.x, cz = q.z, three = c.len > 0.08f, r = r, q = q };
            }
            var hit = hitTmp; hit.Clear();
            for (int i = 0; i < live.Count; i++)
                for (int j = i + 1; j < live.Count; j++)
                {
                    var A = live[i]; var B = live[j];
                    if (hit.Contains(A) || hit.Contains(B)) continue;
                    if (A.pieces[A.pi] == B.pieces[B.pi] && net.pieces[A.pieces[A.pi]].kind == "road") continue;
                    if (SameStream(net, A, B)) continue;
                    var ga = geoTmp[i]; var gb = geoTmp[j];
                    if (Math.Abs(ga.q.x - gb.q.x) > 0.12f || Math.Abs(ga.q.z - gb.q.z) > 0.12f) continue;
                    float lim = (ga.r + gb.r) * 0.92f, lim2 = lim * lim;
                    bool touch = false;
                    for (int p = 0; p < (ga.three ? 3 : 2) && !touch; p++)
                    {
                        float px = p == 0 ? ga.ax : p == 1 ? ga.bx : ga.cx, pz = p == 0 ? ga.az : p == 1 ? ga.bz : ga.cz;
                        for (int k = 0; k < (gb.three ? 3 : 2); k++)
                        {
                            float qx = k == 0 ? gb.ax : k == 1 ? gb.bx : gb.cx, qz = k == 0 ? gb.az : k == 1 ? gb.bz : gb.cz;
                            if ((px - qx) * (px - qx) + (pz - qz) * (pz - qz) < lim2) { touch = true; break; }
                        }
                    }
                    if (!touch) continue;
                    hit.Add(A); hit.Add(B);
                    crashes++; combo = 0; streak = 0;
                    Emit(new SimEvent { t = "crash", a = A, b = B, pa = ga.q, pb = gb.q, x = (ga.q.x + gb.q.x) / 2, z = (ga.q.z + gb.q.z) / 2 });
                }
            if (hit.Count > 0) cars.RemoveAll(c => hitTmp.Contains(c));
        }

        void CheckEnd(float dt)
        {
            Spawner worst = null;
            foreach (var sp in spawners) if (sp.pending >= Rules.JamPending && (worst == null || sp.pending > worst.pending)) worst = sp;
            if (worst != null)
            {
                if (jamTimer == 0) Emit(new SimEvent { t = "jamWarn", entry = worst.id });
                jamTimer += dt; jamEntry = worst.id;
            }
            else { jamTimer = Math.Max(0, jamTimer - dt * 2); if (jamTimer == 0) jamEntry = null; }
            if (crashes >= Rules.MaxCrashes) End("lost", "crash");
            else if (jamTimer >= Rules.JamTime) End("lost", "jam");
            else if (passed >= level.quota) End("won");
            else if (t >= level.time) End("lost", "timeout");
        }

        /// 平均等待：已放行的车 + 还在路上的车（只算放行的话，堵死那局排着的车一辆都没出去，结算会显示“平均等 0 秒”）
        public float AvgWait() { float sum = totalWait; int n = waitSamples; foreach (var c in cars) { sum += c.wait; n++; } return n > 0 ? sum / n : 0; }
        public int Stars() => state != "won" ? 0 : crashes == 0 && honks <= 2 ? 3 : crashes <= 1 ? 2 : 1;
        void End(string st, string reason = null) { state = st; loseReason = reason; Emit(new SimEvent { t = st == "won" ? "win" : "lose", reason = reason, stars = Stars() }); }
    }
}
