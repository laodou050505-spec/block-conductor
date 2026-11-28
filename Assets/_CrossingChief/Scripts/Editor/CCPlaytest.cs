// 编辑器里不进播放模式也能“玩一局”：搭桌子 + 城市 + CCGame（自动机器人），按固定步长推进，到指定时刻截图。
// cs.py 'result.Log(CCPlaytest.Run(2, new float[]{5, 20}, "/tmp/cc_dbg/play"));'
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCPlaytest
    {
        public static CCGame Setup(int levelId, bool bot = true, string botKind = "human")
        {
            CCCityPreview.Build(levelId);                         // 场景 + 桌子 + 光 + 相机（城市会被 CCGame 重建）
            var old = Object.FindAnyObjectByType<CityView>(); if (old) Object.DestroyImmediate(old.gameObject);
            var kit = AssetDatabase.LoadAssetAtPath<CityKit>(CCCityImport.KitPath);
            var top = GameObject.Find("TableTop").transform;
            var g = top.gameObject.AddComponent<CCGame>();
            g.kit = kit; g.autoBot = bot; g.tableTop = top;
            if (botKind == "idle") g.bot = Bots.Idle; else if (botKind == "stall") g.bot = Bots.Stall; else if (botKind == "smart") g.bot = (s, d, m) => Bots.Smart(s, d, m);
            g.Begin(levelId);
            Shader.SetGlobalVector("_CC_Outline", Vector4.zero);
            return g;
        }

        /// 自动打到各个时刻截图；返回过程日志（事件统计、结局）
        public static string Run(int levelId, float[] shotTimes, string prefix, Vector3? eye = null, Vector3? look = null, float fov = 60)
        {
            var g = Setup(levelId);
            var sb = new StringBuilder();
            var counts = new Dictionary<string, int>();
            float t = 0, dt = 1 / 60f; int si = 0;
            var times = shotTimes.OrderBy(x => x).ToArray();
            while (si < times.Length && t < 400)
            {
                g.Tick(dt); t += dt;
                if (t >= times[si] - 1e-4f)
                {
                    sb.AppendLine($"  {t:0.0}s 车 {g.sim.cars.Count} 辆，通过 {g.sim.passed}/{g.sim.level.quota}，撞 {g.sim.crashes}，夜 {g.fx.night:0.00} → " + CCCityPreview.Shot($"{prefix}_{times[si]:0.0}.png", eye, look, 1800, 1000, fov));
                    si++;
                }
                if (g.sim.state != "play") { sb.AppendLine($"  结局 {g.sim.state}（{g.sim.loseReason}）@ {g.sim.t:0.0}s"); break; }
            }
            return $"第 {levelId} 关试玩：\n" + sb;
        }

        /// 逐帧序列：从 t0 开始每 step 秒截一张，共 n 张（检查过程类效果：撞车、胶带拉起、出场离场）
        public static string Frames(CCGame g, float step, int n, string prefix, Vector3 eye, Vector3 look, float fov = 40)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++)
            {
                sb.AppendLine(CCCityPreview.Shot($"{prefix}_{i:00}.png", eye, look, 900, 600, fov));
                for (float a = 0; a < step; a += 1 / 60f) g.Tick(1 / 60f);
            }
            return sb.ToString();
        }
    }
}
