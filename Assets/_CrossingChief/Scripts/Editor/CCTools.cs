// 编辑器工具：逻辑自测 + 难度报告（和原型的 npm test / tools/difficulty.mjs 对应）。
// 命令行：cs.py 'CCTools.SelfTest(result);'  /  cs.py 'CCTools.Difficulty(result, 12);'
using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CrossingChief.EditorTools
{
    public static class CCTools
    {
        static int pass, fail; static StringBuilder log;
        static void Check(bool ok, string name) { if (ok) pass++; else { fail++; log.AppendLine("✖ " + name); } }

        [MenuItem("街口指挥家/逻辑自测")]
        public static void SelfTestMenu() => Debug.Log(SelfTest(null));

        public static string SelfTest(object result)
        {
            pass = fail = 0; log = new StringBuilder();
            var L = Levels.All;
            // 路网
            var net = Net.Build(L[2].map);
            Check(net.entries.Count == 4 && net.exits.Count == 4, "十字路口 4 入口 4 出口");
            Check(net.conflicts["c:A:S:W"].Contains("c:A:N:S"), "左转与对向直行冲突");
            Check(!net.conflicts["c:A:S:E"].Contains("c:A:N:W"), "两个右转不冲突");
            // 红绿灯
            var sim = new Sim(L[1]);
            Check(sim.ToggleLight("A"), "能换灯");
            Check(!sim.ToggleLight("A"), "黄灯中不能换");
            for (int i = 0; i < 62; i++) sim.Step(1 / 30f);
            Check(!sim.ToggleLight("A"), "新绿灯不满 2 秒不能换");
            for (int i = 0; i < 70; i++) sim.Step(1 / 30f);
            Check(sim.ToggleLight("A"), "满 2 秒能换");
            var s2 = new Sim(L[1]); bool allRedOk = true;
            for (int i = 0; i < 900; i++)
            {
                s2.ToggleLight("A"); s2.Step(1 / 30f);
                bool any = Dir.All.Any(a => s2.ArmGreen("A", a));
                if (!any && s2.lights["A"].yellow <= 0 && s2.lights["A"].clear <= 0) allRedOk = false;
            }
            Check(allRedOk, "没有全红（除了换向过程）");
            // 手挡滞回
            var s3 = new Sim(L[0]); var b = s3.BoxOf("A", "N");
            s3.SetHands(new HandInput { x = b.cx, z = b.cz, h = 0.08f, active = true }); s3.Step(0.1f);
            Check(!s3.IsBlocked("A", "N"), "手挡 0.1 秒未生效"); s3.Step(0.1f);
            Check(s3.IsBlocked("A", "N"), "手挡 0.2 秒生效");
            s3.SetHands(new HandInput { x = b.cx, z = b.cz, h = 0.5f, active = true }); s3.Step(0.1f);
            Check(s3.IsBlocked("A", "N"), "抬手 0.1 秒仍挡"); s3.Step(0.1f);
            Check(!s3.IsBlocked("A", "N"), "抬手 0.2 秒放行");
            // 第 1 关不管必撞
            var idle1 = Bots.Run(L[0], Bots.Idle);
            Check(idle1.state == "lost" && idle1.loseReason == "crash", "第 1 关不管会撞车输");
            // 堵车必输 / 正常能过
            foreach (var lv in L.Skip(1)) Check(Bots.Run(lv, Bots.Stall).state == "lost", $"第 {lv.id} 关一直堵必输");
            foreach (var lv in L)
            {
                int wins = 0;
                for (uint s = 1; s <= 5; s++) if (Bots.Run(lv, (a, d, m) => Bots.Smart(a, d, m), lv.seed + s).state == "won") wins++;
                Check(wins >= 4, $"第 {lv.id} 关正常打法 5 局赢 {wins}");
            }
            // 拎车
            var s4 = new Sim(L[3]);
            for (int i = 0; i < 240; i++) s4.Step(1 / 30f);
            var car = s4.cars[0];
            Check(s4.LiftCar(car.id), "能拎车");
            var exit = s4.net.pieces["out:A:E"];
            Check(s4.DropCar(car.id, (exit.pts[0].x + exit.pts[1].x) / 2, (exit.pts[0].z + exit.pts[1].z) / 2), "能放到出口车道");
            Check(s4.lifts == Rules.MaxLifts - 1, "拎车次数减 1");
            // 桌子
            var desk = new RealTable { w = 1.2f, d = 0.7f, h = 0.75f, dist = 0.5f };
            Check(TablePlan.Choose(desk, 0.5f, 0.3f).mode == "real", "书桌放单路口 = 真实桌面");
            Check(TablePlan.Choose(desk, 0.5f, 0.38f).mode == "board", "书桌放网格 = 垫板");
            Check(TablePlan.Choose(null, 0.5f, 0.3f, 1.7f).mode == "stand", "没桌子 = 虚拟工作台");
            Check(TablePlan.Choose(new RealTable { w = 0.5f, d = 0.4f, h = 0.45f, dist = 0.5f }, 0.55f, 0.38f).mode == "stand", "小茶几放大城 = 虚拟工作台");
            return $"自测 {pass} 通过 / {fail} 失败\n{log}";
        }

        public static string Difficulty(object result, int n = 12)
        {
            var sb = new StringBuilder("关 | 不管 | 一直堵 | 超人 | 真人速度（赢/局，平均撞车）\n");
            foreach (var lv in Levels.All)
            {
                string Row(Action<Sim, float, BotMem> bot)
                {
                    int w = 0, cr = 0;
                    for (uint s = 1; s <= n; s++) { var sim = Bots.Run(lv, bot, lv.seed * 13 + s); if (sim.state == "won") w++; cr += sim.crashes; }
                    return $"{w}/{n} {(float)cr / n:0.0}";
                }
                sb.AppendLine($"{lv.id,2} | {Row(Bots.Idle)} | {Row(Bots.Stall)} | {Row((a, d, m) => Bots.Smart(a, d, m))} | {Row(Bots.Human)}");
            }
            return sb.ToString();
        }
    }
}
