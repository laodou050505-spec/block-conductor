// 纸片天空（规范：天空随游戏进程变化；MR 里不能真的换天空盒——会挡住真实房间）：
// 城市后上方挂一组纸剪布景，和界面同一套撕纸贴纸：
//   太阳沿弧线从左往右走（一局的时间 = 一个白天），跟着城市入夜（CityFx.night）依次换成 夕阳 → 月亮；换的时候旧的缩没、新的弹出
//   两朵纸云在两侧慢慢飘，上下轻晃
// 凡事有过程：开局弹出；结算时往上飘着缩没（结算拼贴要用后排上方这块地方）。
// 高度在计分组（楼顶上方 20 cm）之上，左右在两组计分之间，不挡路口、不挡计分。
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public class CCSky : MonoBehaviour
    {
        public CCGame game;
        public CityKit kit;
        public Transform eye;

        Transform root, body, cloudA, cloudB;
        string bodyKey; float t, inT = -1, outT = -1, swapT = -1; string nextKey;
        const float H = 0.4f, Arc = 0.05f;

        public void Begin()
        {
            Clear();
            if (game == null || game.city == null || kit == null) return;
            root = new GameObject("PaperSky").transform; root.SetParent(transform, false);
            cloudA = Sprite("hud_sky_cloud", 0.11f); cloudB = Sprite("hud_sky_cloud2", 0.08f);
            bodyKey = Key(game.fx ? game.fx.night : 0); body = Sprite(bodyKey, Width(bodyKey));
            t = 0; inT = 0; outT = -1; swapT = -1;
            root.localScale = Vector3.one * 0.0001f;
            Tick(0);
        }

        public void Leave() { if (root && outT < 0) outT = 0; }

        public void Clear()
        {
            if (root) Util.Kill(root.gameObject);
            root = body = cloudA = cloudB = null; inT = outT = swapT = -1;
        }

        static string Key(float night) => night < 0.45f ? "hud_sky_sun" : night < 0.75f ? "hud_sky_sunset" : "hud_sky_moon";
        static float Width(string k) => k == "hud_sky_sun" ? 0.13f : k == "hud_sky_sunset" ? 0.14f : 0.125f;   // 离眼睛约 1 m，太小只是个点

        Transform Sprite(string tex, float width)
        {
            var holder = new GameObject(tex).transform; holder.SetParent(root, false);
            var tx = kit.Menu(tex);
            if (tx) UIK.Sprite(holder, "S", tx, Vector3.zero, width, null, 3060);
            return holder;
        }

        void Update() { if (Application.isPlaying) Tick(Time.deltaTime); }

        public void Tick(float dt)
        {
            if (root == null) return;
            if (game == null || game.sim == null || game.city == null) { Clear(); return; }
            t += dt;
            var lv = game.sim.level;
            float p = Mathf.Clamp01(game.sim.t / Mathf.Max(1, lv.time));
            float bd = game.city.boardD, bw = game.city.boardW;
            Vector3 L(float x, float y, float z) => game.tableTop.TransformPoint(new Vector3(x, CityBuilder.Y0 + y, z));
            // 整组的出场 / 收场
            float s = 1;
            if (inT >= 0) { inT += dt; s = BackOut(Mathf.Clamp01(inT / 0.4f)); if (inT > 0.4f) inT = -1; }
            if (outT >= 0) { outT += dt; float k = Mathf.Clamp01(outT / 0.4f); s = 1 - k * k; if (k >= 1) { Clear(); return; } }
            root.localScale = Vector3.one * Mathf.Max(0.0001f, s);
            root.position = game.tableTop.position + Vector3.up * (outT >= 0 ? outT * 0.1f : 0);
            // 太阳 / 夕阳 / 月亮：沿弧线走，按入夜程度换
            float span = Mathf.Min(0.24f, bw / 2 - 0.2f);
            if (body)
            {
                body.position = L(Mathf.Lerp(-span, span, p), H + Mathf.Sin(p * Mathf.PI) * Arc, bd / 2 - 0.02f) + root.position - game.tableTop.position;
                body.localRotation = Quaternion.identity;
                var want = Key(game.fx ? game.fx.night : 0);
                if (want != bodyKey && swapT < 0) { swapT = 0; nextKey = want; }
                float bs = 1;
                if (swapT >= 0)
                {
                    swapT += dt;
                    if (swapT < 0.3f) bs = 1 - Smooth(swapT / 0.3f);
                    else
                    {
                        if (bodyKey != nextKey) { var pos = body.position; Util.Kill(body.gameObject); bodyKey = nextKey; body = Sprite(bodyKey, Width(bodyKey)); body.position = pos; }
                        bs = BackOut(Mathf.Clamp01((swapT - 0.3f) / 0.35f));
                        if (swapT > 0.65f) swapT = -1;
                    }
                }
                body.localScale = Vector3.one * Mathf.Max(0.0001f, bs) * (1 + Mathf.Sin(t * 2.2f) * 0.02f);
            }
            // 云：在两侧来回慢慢飘
            if (cloudA) cloudA.position = L(-span * 0.55f + Mathf.Sin(t * 0.21f) * 0.05f, H - 0.035f + Mathf.Sin(t * 0.9f) * 0.004f, bd / 2 - 0.04f) + root.position - game.tableTop.position;
            if (cloudB) cloudB.position = L(span * 0.6f + Mathf.Sin(t * 0.17f + 2) * 0.05f, H + 0.03f + Mathf.Sin(t * 0.7f + 1) * 0.004f, bd / 2 - 0.01f) + root.position - game.tableTop.position;
            // 朝向玩家（只绕竖轴转）
            var e = eye ? eye.position : game.tableTop.position + new Vector3(0, 0.62f, -0.78f);
            foreach (var tr in new[] { body, cloudA, cloudB })
            {
                if (!tr) continue;
                var d = tr.position - e; d.y = 0;
                if (d.sqrMagnitude > 1e-6f) tr.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
        }

        static float BackOut(float x) { const float s = 1.9f; x -= 1; return 1 + x * x * ((s + 1) * x + s); }
        static float Smooth(float x) => x * x * (3 - 2 * x);
    }
}
