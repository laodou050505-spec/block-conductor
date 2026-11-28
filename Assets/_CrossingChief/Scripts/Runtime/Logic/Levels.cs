// 关卡表：三章 12 关（原型 src/logic/levels.js 移植）。每关只引入一样新东西。
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossingChief
{
    public class Level
    {
        public class Spawn { public float t; public string entry, dest, kind; }
        public int id; public string[] name, tip; public MapSpec map;
        public Dictionary<string, float> rates = new Dictionary<string, float>(); public float rateDefault = 6;
        public Dictionary<string, float> turns, mix;
        public int quota, lifts; public float time, night; public uint seed = 1;
        public List<Spawn> ambulances = new List<Spawn>(), script = new List<Spawn>();
        public int chapter;
        public float RateFor(string entry) => rates.TryGetValue(entry, out var r) ? r : rateDefault;
    }

    public static class Levels
    {
        static NodeSpec N(string id, float x, float z, bool light, string phase, params (string arm, string to)[] arms)
        {
            var n = new NodeSpec { id = id, x = x, z = z, light = light, phase = phase };
            foreach (var (a, to) in arms) n.arms[a] = to;
            return n;
        }
        static MapSpec Cross(bool light = true) => new MapSpec { nodes = { N("A", 0, 0, light, "NS", ("N", "edge"), ("E", "edge"), ("S", "edge"), ("W", "edge")) } };
        static MapSpec Tee() => new MapSpec { nodes = { N("A", 0, -0.04f, true, "EW", ("E", "edge"), ("S", "edge"), ("W", "edge")) } };
        static MapSpec Two() => new MapSpec
        {
            nodes = {
                N("A", -0.22f, 0, true, "NS", ("N", "edge"), ("S", "edge"), ("W", "edge"), ("E", "B")),
                N("B", 0.22f, 0, true, "EW", ("N", "edge"), ("S", "edge"), ("E", "edge"), ("W", "A")),
            }
        };
        static MapSpec Three() => new MapSpec
        {
            nodes = {
                N("A", -0.31f, 0, true, "NS", ("N", "edge"), ("S", "edge"), ("W", "edge"), ("E", "B")),
                N("B", 0, 0, true, "EW", ("N", "edge"), ("S", "edge"), ("W", "A"), ("E", "C")),
                N("C", 0.31f, 0, true, "NS", ("N", "edge"), ("S", "edge"), ("W", "B"), ("E", "edge")),
            }
        };
        /// 网格：外圈都通到桌边；棋盘格交错的初始相位
        static MapSpec Grid(float[] xs, float[] zs, float bx, float bz)
        {
            string Id(int i, int j) => ((char)('A' + j * xs.Length + i)).ToString();
            var m = new MapSpec { bx = bx, bz = bz };
            for (int j = 0; j < zs.Length; j++)
                for (int i = 0; i < xs.Length; i++)
                    m.nodes.Add(N(Id(i, j), xs[i], zs[j], true, (i + j) % 2 == 1 ? "EW" : "NS",
                        ("N", j == 0 ? "edge" : Id(i, j - 1)), ("S", j == zs.Length - 1 ? "edge" : Id(i, j + 1)),
                        ("W", i == 0 ? "edge" : Id(i - 1, j)), ("E", i == xs.Length - 1 ? "edge" : Id(i + 1, j))));
            return m;
        }

        static Dictionary<string, float> D(params (string k, float v)[] kv) => kv.ToDictionary(p => p.k, p => p.v);

        /// 从路边出生到车身中心开到路口中心要多久（和规则里的跟车公式一致，不受前车影响时）
        static float Arrive(string kind, float edgeDist)
        {
            var T = CarTypes.All[kind];
            float v = T.v0 * 0.8f, x = T.len / 2 + 0.002f, t = 0;
            while (x < edgeDist) { v += 0.25f * (1 - (float)Math.Pow(v / T.v0, 4)) / 120; x += v / 120; t += 1 / 120f; }
            return t;
        }

        static List<Level> all;
        public static List<Level> All => all ??= Build();

        static List<Level> Build()
        {
            var L = new List<Level>();
            var mix3 = D(("sedan", 3), ("lowrider", 1), ("hotrod", 1));
            var turnsLR = D(("S", 0.55f), ("L", 0.3f), ("R", 0.15f));
            // —— 第一章：单路口 ——
            var l1 = new Level
            {
                id = 1, chapter = 1, name = new[] { "手挡", "Hand Stop" },
                tip = new[] { "车不会让车！把手放到路口入口上方，挡住一边，让另一边先过。", "Cars never yield! Hover your hand over a lane entrance to hold one side back." },
                map = Cross(false), rateDefault = 0, turns = D(("S", 1)), mix = D(("sedan", 1)), quota = 12, time = 80, lifts = 0, seed = 11, night = 0.2f,
            };
            // 教学关：每一对车按实际车速算好时间差，恰好在路口中心相遇——不管就一定撞
            for (int k = 0; k < 9; k++)
            {
                float t = 2 + k * 6.5f;
                string kw = new[] { "sedan", "lowrider", "hotrod" }[k % 3], kn = new[] { "lowrider", "sedan", "sedan" }[k % 3];
                l1.script.Add(new Level.Spawn { t = t, entry = "A:W", dest = "A:E", kind = kw });
                l1.script.Add(new Level.Spawn { t = t + Arrive(kw, 0.5f) - Arrive(kn, 0.3f), entry = "A:N", dest = "A:S", kind = kn });
            }
            L.Add(l1);
            L.Add(new Level { id = 2, chapter = 1, name = new[] { "红绿灯", "Lights" }, tip = new[] { "捏一下红绿灯，整个路口换向。换完要等一会儿才能再换。", "Pinch the light to flip the whole crossing. It needs a moment before it can flip again." },
                map = Cross(), rateDefault = 6, turns = D(("S", 1)), mix = mix3, quota = 22, time = 120, lifts = 0, seed = 21, night = 0.3f });
            L.Add(new Level { id = 3, chapter = 1, name = new[] { "左转", "Left Turns" }, tip = new[] { "绿灯里也会撞：左转的车会撞上对面直行的车。灯管大方向，手管冲突。", "Green is not safe: left-turners hit oncoming traffic. Lights for direction, hands for conflicts." },
                map = Cross(), rateDefault = 6, turns = turnsLR, mix = mix3, quota = 20, time = 120, lifts = 0, seed = 31, night = 0.4f });
            L.Add(new Level { id = 4, chapter = 1, name = new[] { "拎车", "Lift It" }, tip = new[] { "来不及了？捏住一辆车把它拎起来，放到别的空路上。每关 3 次。", "Too late? Pinch a car, lift it out and drop it on an empty road. 3 per level." },
                map = Cross(), rateDefault = 7.5f, turns = turnsLR, mix = D(("sedan", 3), ("lowrider", 1), ("hotrod", 1), ("icecream", 1)), quota = 26, time = 125, lifts = 3, seed = 41, night = 0.5f });
            L.Add(new Level { id = 5, chapter = 1, name = new[] { "出租车", "Taxis" }, tip = new[] { "出租车等急了会闯红灯，但手挡得住它。", "Impatient taxis run red lights — but not your hand." },
                map = Cross(), rateDefault = 7.5f, turns = turnsLR, mix = D(("sedan", 2), ("lowrider", 1), ("taxi", 2), ("hotrod", 1)), quota = 28, time = 130, lifts = 3, seed = 71, night = 0.45f });
            var l6 = new Level { id = 6, chapter = 1, name = new[] { "救护车", "Ambulance" }, tip = new[] { "听到警笛就给它清出一条路——它不看红绿灯。", "Hear the siren? Clear a path. It ignores the lights." },
                map = Tee(), rateDefault = 7, turns = D(("S", 0.5f), ("L", 0.3f), ("R", 0.2f)), mix = D(("sedan", 3), ("lowrider", 1), ("hotrod", 1), ("icecream", 1), ("taxi", 1)), quota = 26, time = 130, lifts = 3, seed = 51, night = 0.5f };
            l6.ambulances.Add(new Level.Spawn { t = 25, entry = "A:W", dest = "A:E" }); l6.ambulances.Add(new Level.Spawn { t = 70, entry = "A:S", dest = "A:W" });
            L.Add(l6);
            // —— 第二章：一条街 ——
            L.Add(new Level { id = 7, chapter = 2, name = new[] { "两个路口", "Two Crossings" }, tip = new[] { "两个路口，两只手。车连续穿过两个路口一次都不停，就是“绿波”，有额外加分。", "Two crossings, two hands. A car that rolls through both without stopping is a GREEN WAVE bonus." },
                map = Two(), rateDefault = 4.5f, mix = D(("sedan", 3), ("lowrider", 1), ("hotrod", 1), ("icecream", 1)), quota = 30, time = 150, lifts = 3, seed = 61, night = 0.55f });
            L.Add(new Level { id = 8, chapter = 2, name = new[] { "大货车", "Big Rigs" }, tip = new[] { "大货车车身长，占着路口的时间更久，要提前挡。", "Trucks are long and hog the crossing. Hold traffic early." },
                map = Two(), rateDefault = 4.5f, mix = D(("sedan", 3), ("lowrider", 1), ("truck", 2), ("taxi", 1)), quota = 30, time = 160, lifts = 3, seed = 81, night = 0.6f });
            L.Add(new Level { id = 9, chapter = 2, name = new[] { "三个路口", "Three Crossings" }, tip = new[] { "三个路口一条街。前面堵住了，后面的车就算绿灯也不会进路口。", "Three crossings on one street. If the road ahead is full, cars wait even on green." },
                map = Three(), rateDefault = 3.6f, mix = D(("sedan", 3), ("lowrider", 1), ("taxi", 1), ("hotrod", 1), ("icecream", 1)), quota = 36, time = 175, lifts = 3, seed = 91, night = 0.7f });
            // —— 第三章：街区网格 ——
            L.Add(new Level { id = 10, chapter = 3, name = new[] { "街区", "The Block" }, tip = new[] { "四个路口连成一片。把相邻路口的灯错开，让车一路绿波开过去。", "Four crossings in a block. Stagger the lights so cars ride a green wave." },
                map = Grid(new[] { -0.2f, 0.2f }, new[] { -0.14f, 0.14f }, 0.5f, 0.38f), rateDefault = 2.8f, mix = D(("sedan", 3), ("lowrider", 1), ("hotrod", 1), ("icecream", 1)), quota = 34, time = 180, lifts = 3, seed = 111, night = 0.75f });
            var l11 = new Level { id = 11, chapter = 3, name = new[] { "早高峰", "Rush Hour" }, tip = new[] { "全城都在路上：出租车、货车、救护车，一起来。", "Everyone is out: taxis, trucks and an ambulance, all at once." },
                map = Grid(new[] { -0.2f, 0.2f }, new[] { -0.14f, 0.14f }, 0.5f, 0.38f), rateDefault = 3.3f, mix = D(("sedan", 3), ("lowrider", 1), ("taxi", 2), ("truck", 1), ("icecream", 1)), quota = 40, time = 185, lifts = 3, seed = 121, night = 0.85f };
            l11.ambulances.Add(new Level.Spawn { t = 40, entry = "A:W", dest = "D:E" }); l11.ambulances.Add(new Level.Spawn { t = 115, entry = "B:N", dest = "C:S" });
            L.Add(l11);
            var l12 = new Level { id = 12, chapter = 3, name = new[] { "大城", "Big City" }, tip = new[] { "六个路口，最后一关。灯管大局，手去救急，把整座城喷满。", "Six crossings, the finale. Lights for the big picture, hands for emergencies. Paint the whole town." },
                map = Grid(new[] { -0.32f, 0, 0.32f }, new[] { -0.14f, 0.14f }, 0.55f, 0.38f), rateDefault = 2.5f, mix = D(("sedan", 3), ("lowrider", 1), ("taxi", 2), ("truck", 1), ("icecream", 1), ("hotrod", 1)), quota = 46, time = 210, lifts = 3, seed = 131, night = 1f };
            l12.ambulances.Add(new Level.Spawn { t = 50, entry = "A:W", dest = "F:E" }); l12.ambulances.Add(new Level.Spawn { t = 140, entry = "C:N", dest = "D:S" });
            L.Add(l12);
            return L;
        }
    }
}
