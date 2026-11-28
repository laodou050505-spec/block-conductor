// 全部通关的结局：全城涂鸦派对（11-27 用户选定）。打完最后一关（第 12 关）结算时走这里，不走普通结算。约 15 秒：
//   0.0 s  计分收起，全城红绿灯一起变绿；车流照常开进开出、穿过路口（路口智能放行，不停灯、不按喇叭），开着的车跟节拍轻轻颠；胜利音效
//   0.6 s  起：楼顶一枚枚升起漆雾烟花、炸成彩色烟团（前 11 秒约每 0.5 秒一枚，之后约每 1.3 秒一枚，一直到玩家点“首页”）
//   1.4 s  城市后上方拍出壁画拼贴：大字“全城畅通！”+ 总星数（★ N / 36）+ 角上一个皇冠贴纸
//   6.5 s  前沿拍出 Tripo XR 出品胶带 + “谢谢游玩”
//   8.5 s  “首页”按钮弹出（点了回开始界面；之后开始界面标题旁多一个皇冠贴纸）
// 凡事有过程：每一件都是弹出来的；离开时城市照常收起（CityLeave）。
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public class CCFinale : MonoBehaviour
    {
        public CCGame game; public CCHud hud; public CityKit kit;
        public System.Action<List<StickerButton>> onButtons;   // 首页按钮交给流程（它负责弹出 / 点击）
        public System.Action home;
        float t = -1, nextRocket; int rocketN; bool mural, credit, btn;
        readonly System.Random rnd = new System.Random(1127);
        public bool Running => t >= 0;
        public int starsOverride = -1;                          // 预览结局时用（DebugFinale）：≥0 就按这个星数演
        public string Debug => $"t={t:0.0} 下一枚={nextRocket:0.0} 已发={rocketN}";

        public void Begin()
        {
            t = 0; nextRocket = 0.6f; rocketN = 0; mural = credit = btn = false;
            if (game.fx) game.fx.party = true;
            if (game.cars) game.cars.party = true;
            // 全城畅通：规则层接着走（表演模式：路口智能放行、不耗耐心、不按喇叭、不判撞车），车一直在城里开
            if (game.sim != null) { game.sim.StartShow(); game.paused = false; }
            if (game.audioFx) { game.audioFx.duck = 1f; game.audioFx.Play("sfx_win", game.tableTop.position + Vector3.up * 0.2f, 0.8f); }   // 11-28：不再把音乐推到 115%
        }

        public void Stop() { t = -1; }

        void Update() { if (Application.isPlaying) Tick(Time.deltaTime); }

        public void Tick(float dt)
        {
            if (t < 0 || game == null || game.city == null) return;
            t += dt;
            // 楼顶烟花：每次挑一栋楼，从楼顶升起 12–20 cm
            if (t >= nextRocket)
            {
                // 前 11 秒密（约每 0.5 秒一枚）；之后等玩家点“首页”时稀一点（约每 1.3 秒），派对不冷场
                nextRocket = t + (t < 11f ? 0.38f + (float)rnd.NextDouble() * 0.3f : 1.0f + (float)rnd.NextDouble() * 0.6f) * (CCHeadsetPerf.Tier > 0 ? 2f : 1f);   // 头显降档时烟花稀一半
                var b = game.city.transform.Find("Buildings");
                if (b && b.childCount > 0 && game.cars)
                {
                    var bt = b.GetChild(rnd.Next(b.childCount));
                    float top = float.MinValue; foreach (var r in bt.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y);
                    var w = new Vector3(bt.position.x, top + 0.005f, bt.position.z);
                    game.cars.Firework(game.cars.transform.InverseTransformPoint(w), 0.12f + (float)rnd.NextDouble() * 0.08f);
                    rocketN++;
                }
            }
            if (!mural && t >= 1.4f)
            {
                mural = true;
                int stars = 0; for (int i = 1; i <= Levels.All.Count; i++) stars += Progress.Stars(i);
                if (starsOverride >= 0) stars = starsOverride;
                hud.FinaleMural(stars, Levels.All.Count * 3);
            }
            if (!credit && t >= 6.5f) { credit = true; hud.FinaleCredit(); }
            if (!btn && t >= 8.5f) { btn = true; onButtons?.Invoke(hud.FinaleButtons(home)); }
        }
    }
}
