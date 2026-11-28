// 桌子方案（原型 src/logic/table.js 移植）：真实桌子够不够放下这一关的城市？
//   real  — 够大：城市直接放在真实桌面上
//   board — 小一点：在真实桌子上垫一块更大的胶合板（每边悬出不超过 25%）
//   stand — 没桌子 / 太小 / 太远：在玩家面前搭一张虚拟工作台（胶合板 + 两个木马架）
using System;

namespace CrossingChief
{
    public struct RealTable { public float w, d, h, dist; }

    public class TablePlan
    {
        public string mode; public float top, w, d, realTop, realW, realD;
        public float boardW, boardD, needW, needD;

        public const float Margin = 0.01f, BoardThick = 0.018f, MaxOverhang = 0.25f, MaxDist = 1.2f, StandGap = 0.08f;
        public const float WaistFromEye = 0.78f, MinTop = 0.62f, MaxTop = 0.95f;

        public static (float w, float d) BoardSize(float bx, float bz) => (bx * 2 + 0.06f, bz * 2 + 0.06f);

        /// real：真实桌面（玩家看到的横宽 w、纵深 d、桌面离地 h、离玩家 dist），没有就传 null。城市不旋转。
        public static TablePlan Choose(RealTable? real, float bx, float bz, float eye = 1.6f)
        {
            var (bw, bd) = BoardSize(bx, bz);
            float nw = bw + Margin * 2, nd = bd + Margin * 2;
            float standTop = Math.Max(MinTop, Math.Min(MaxTop, eye - WaistFromEye));
            TablePlan Stand() => new TablePlan { mode = "stand", top = standTop, w = nw + StandGap, d = nd + StandGap, boardW = bw, boardD = bd, needW = nw, needD = nd };
            if (real == null || real.Value.dist > MaxDist) return Stand();
            var r = real.Value;
            if (r.w >= nw && r.d >= nd) return new TablePlan { mode = "real", top = r.h, w = r.w, d = r.d, boardW = bw, boardD = bd, needW = nw, needD = nd };
            if (Math.Min(r.w / nw, r.d / nd) >= 1 - 2 * MaxOverhang)
                return new TablePlan { mode = "board", top = r.h + BoardThick, realTop = r.h, w = nw, d = nd, realW = r.w, realD = r.d, boardW = bw, boardD = bd, needW = nw, needD = nd };
            return Stand();
        }
    }
}
