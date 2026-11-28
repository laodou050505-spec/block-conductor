// 由 Tools/cc_paper_safe.py 生成，不要手改：每张纸片贴图不透明区域里最大的内接矩形（UV 0–1，v 向上）。
// 排字（UIK.Fit）把字块放进这个矩形再留边距，不压纸边（11-27 用户：便条上的字伸出纸面）。
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public static class PaperSafe
    {
        static readonly Dictionary<string, Rect> map = new Dictionary<string, Rect>
        {
            ["hud_p_box"] = Rect.MinMaxRect(0.1333f, 0.1562f, 0.8600f, 0.8500f),
            ["hud_p_car"] = Rect.MinMaxRect(0.3563f, 0.2377f, 0.8500f, 0.7541f),
            ["hud_p_cyan"] = Rect.MinMaxRect(0.1437f, 0.2174f, 0.8063f, 0.7391f),
            ["hud_p_hand"] = Rect.MinMaxRect(0.3187f, 0.2420f, 0.8688f, 0.7643f),
            ["hud_p_magenta"] = Rect.MinMaxRect(0.1875f, 0.2529f, 0.8500f, 0.7931f),
            ["hud_p_news"] = Rect.MinMaxRect(0.1854f, 0.2250f, 0.8742f, 0.8250f),
            ["hud_p_star"] = Rect.MinMaxRect(0.2675f, 0.2500f, 0.6943f, 0.7000f),
            ["hud_p_stopwatch"] = Rect.MinMaxRect(0.2657f, 0.2125f, 0.8462f, 0.7250f),
            ["hud_p_tape"] = Rect.MinMaxRect(0.1062f, 0.2321f, 0.8875f, 0.7500f),
            ["hud_p_tartan"] = Rect.MinMaxRect(0.1806f, 0.2250f, 0.8264f, 0.8625f),
            ["hud_p_xstamp"] = Rect.MinMaxRect(0.3312f, 0.3400f, 0.6312f, 0.6333f),
            ["hud_p_yellow"] = Rect.MinMaxRect(0.1875f, 0.1835f, 0.8187f, 0.8257f),
        };
        /// 没登记的贴图：按四周各留 12% 估
        public static Rect Of(string tex) => tex != null && map.TryGetValue(tex, out var r) ? r : Rect.MinMaxRect(0.12f, 0.12f, 0.88f, 0.88f);
    }
}
