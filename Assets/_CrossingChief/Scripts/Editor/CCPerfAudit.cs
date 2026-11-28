// 掉帧风险巡检（11-27 用户：确保头显里没有掉帧、卡顿）。不进播放模式，逐帧推进游戏，量：
//   · 游戏代码每帧 CPU 时间（CCGame + CCFlow + 车 / 城市表现 + 界面 + 手套），平均 / 99% / 最差
//   · 每帧产生的内存垃圾（GC 分配，字节）—— 垃圾攒多了触发回收，头显上就是一下卡顿
//   · 一次性的尖峰：开局搭城市、结局开始、烟花
// 注意：这台 Mac 的单核比头显（骁龙 XR2 Gen 2）快约 3–4 倍，结论按这个倍数换算。
// cs.py 'result.Log(CrossingChief.EditorTools.CCPerfAudit.Run());'
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCPerfAudit
    {
        class Stat
        {
            public readonly List<double> ms = new List<double>(); public readonly List<long> gc = new List<long>(); public readonly List<string> ev = new List<string>();
            public string Line(string name)
            {
                if (ms.Count == 0) return name + "：没有数据";
                var s = ms.OrderBy(x => x).ToList(); var g = gc.OrderBy(x => x).ToList();
                double p99 = s[Mathf.Min(s.Count - 1, (int)(s.Count * 0.99f))];
                long gp99 = g[Mathf.Min(g.Count - 1, (int)(g.Count * 0.99f))];
                var worst = Enumerable.Range(0, ms.Count).OrderByDescending(i => ms[i]).Take(4).Select(i => $"{ms[i]:0.0}ms[{(ev[i] == "" ? "无事件" : ev[i])}]");
                return $"{name}：最慢几帧 {string.Join(" ", worst)}；每帧 CPU 平均 {s.Average():0.000} ms、99% {p99:0.000} ms、最差 {s.Last():0.00} ms；每帧垃圾 平均 {g.Average() / 1024:0.0} KB、99% {gp99 / 1024:0.0} KB、最多 {g.Last() / 1024:0.0} KB（{ms.Count} 帧）";
            }
        }

        // Mono 下 GC.GetAllocatedBytesForCurrentThread 恒为 0；用托管堆已用大小的差（中途发生回收会变负，记 0）
        static long Alloc() => UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();

        /// 逐帧推进 seconds 秒（每帧 1/72 秒，和头显 72 Hz 一样）
        static void Frames(CCFlow flow, float seconds, Stat st)
        {
            var g = flow.game; float dt = 1f / 72f; var sw = new Stopwatch();
            var hud = flow.hud; var ghost = g.GetComponent<HandGhost>();
            for (float t = 0; t < seconds; t += dt)
            {
                var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
                long a0 = Alloc(); sw.Restart();
                if (grow) grow.Tick(dt);
                flow.Tick(dt); g.Tick(dt);
                if (ghost) { ghost.Pose(1, HandGhost.Synth(HandGhost.Shape.Hover, g.tableTop.position + Vector3.up * 0.1f, Quaternion.identity), HandGhost.Idle); ghost.Flush(dt); }
                sw.Stop(); long a1 = Alloc();
                st.ms.Add(sw.Elapsed.TotalMilliseconds); st.gc.Add(System.Math.Max(0, a1 - a0));
                if (CCGame.DebugEvents == null) CCGame.DebugEvents = new List<string>();
                st.ev.Add(string.Join(",", CCGame.DebugEvents.Where(e => e != "spawn" || true).GroupBy(e => e).Select(x => x.Key + (x.Count() > 1 ? "×" + x.Count() : "")))); CCGame.DebugEvents.Clear();
            }
        }

        /// 分系统：第 level 关打 warm 秒以后，再跑 seconds 秒，每个系统单独计时、单独量垃圾
        public static string Breakdown(int level = 12, float warm = 25, float seconds = 15)
        {
            CCMenuShot.Setup(true);
            var flow = Object.FindAnyObjectByType<CCFlow>(); var g = flow.game; g.autoBot = true;
            if (g.GetComponent<HandGhost>() == null) { var gh0 = g.gameObject.AddComponent<HandGhost>(); gh0.game = g; }
            foreach (var k in new[] { "palm", "pinch", "lift" }) PlayerPrefs.SetInt("cc_coach_" + k, 1);
            flow.StartLevel(level); Frames(flow, warm, new Stat());
            float dt = 1f / 72f; var sw = new Stopwatch();
            var names = new[] { "规则层", "车表现", "城市表现", "流程+界面", "手套（电脑合成手 + 建网格）", "测试机器人（游戏里没有）" };
            var ms = new double[6]; var gc = new long[6]; int n = 0;
            var ghost = g.GetComponent<HandGhost>();
            var botMem = new BotMem();
            for (float t = 0; t < seconds; t += dt, n++)
            {
                void M(int i, System.Action a) { long a0 = Alloc(); sw.Restart(); a(); sw.Stop(); ms[i] += sw.Elapsed.TotalMilliseconds; gc[i] += System.Math.Max(0, Alloc() - a0); }
                M(5, () => { if (g.sim.state == "play") Bots.Human(g.sim, dt, botMem); });
                M(0, () => { if (g.sim.state == "play") { g.sim.Step(dt); var evs = g.sim.DrainEvents(); g.cars.OnEvents(evs); flow.OnEvents(evs); } });
                M(1, () => g.cars.Tick(dt));
                M(2, () => g.fx.Tick(dt));
                M(3, () => flow.Tick(dt));
                M(4, () => { ghost.Pose(1, HandGhost.Synth(HandGhost.Shape.Hover, g.tableTop.position + Vector3.up * 0.1f, Quaternion.identity), HandGhost.Idle); ghost.Flush(dt); });
            }
            var sb = new System.Text.StringBuilder($"第 {level} 关分系统（{n} 帧，路上 {g.sim.cars.Count} 辆）：\n");
            for (int i = 0; i < 6; i++) sb.AppendLine($"  {names[i]}：每帧 {ms[i] / n:0.000} ms、垃圾 {gc[i] / (float)n / 1024:0.00} KB");
            CCCoach.ResetAll();
            return sb.ToString();
        }

        public static string Run()
        {
            var sb = new System.Text.StringBuilder(); CCGame.DebugEvents = new List<string>();
            CCGame.ForceAsync = true;                                   // 和头显上一样：城市分帧搭
            sb.AppendLine("掉帧风险巡检（Mac 编辑器、不渲染，只量游戏代码；头显 CPU 约慢 3–4 倍；72 Hz 每帧预算 13.9 ms）");
            foreach (var lv in new[] { 1, 7, 12 })
            {
                CCMenuShot.Setup(true);
                var flow = Object.FindAnyObjectByType<CCFlow>(); var g = flow.game; g.autoBot = true;
                if (g.GetComponent<HandGhost>() == null) { var gh = g.gameObject.AddComponent<HandGhost>(); gh.game = g; }
                foreach (var k in new[] { "palm", "pinch", "lift" }) PlayerPrefs.SetInt("cc_coach_" + k, 1);
                var sw = Stopwatch.StartNew(); long a0 = Alloc();
                flow.StartLevel(lv);
                sw.Stop(); long a1 = Alloc();
                sb.AppendLine($"第 {lv} 关 点开局那一帧：{sw.Elapsed.TotalMilliseconds:0.0} ms、垃圾 {(a1 - a0) / 1024f:0} KB");
                var intro = new Stat(); Frames(flow, 3.5f, intro); sb.AppendLine("  " + intro.Line($"开局（分帧搭城市用了 {g.LastBuildFrames} 帧）+ 长城市 3.5 秒"));
                var play = new Stat(); Frames(flow, 40f, play); sb.AppendLine("  " + play.Line("游戏中 40 秒"));
                if (lv != 12)
                {
                    // 换关：旧城市收起 + 新城市分帧搭 同时进行
                    var swc = Stopwatch.StartNew(); flow.StartLevel(lv + 1); swc.Stop();
                    var sw2 = new Stat(); Frames(flow, 3.5f, sw2); sb.AppendLine($"  换到第 {lv + 1} 关：点按钮那一帧 {swc.Elapsed.TotalMilliseconds:0.0} ms；" + sw2.Line($"之后 3.5 秒（分帧 {g.LastBuildFrames} 帧）"));
                }
                if (lv == 12)
                {
                    flow.DebugFinale(); Frames(flow, 3.5f, new Stat());               // 直接演结局（跳过城市长出来那几秒）
                    var fin = new Stat(); Frames(flow, 20f, fin);
                    sb.AppendLine($"  结局（模式 {flow.mode}）" + fin.Line(" 20 秒"));
                }
                CCCoach.ResetAll();
            }
            CCGame.DebugEvents = null; CCGame.ForceAsync = null;
            return sb.ToString();
        }
    }
}
