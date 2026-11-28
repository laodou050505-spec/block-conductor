// 城市离场（凡事有过程，11-26）：回标题 / 选关 / 换关时城市不再一下子没了——
//   车先缩没（0.25 s）→ 标线、电线收起 → 楼和街具从外往里一栋栋缩没（先微微弹高再压扁）→ 底板最后往中间收拢 → 销毁。
// 根节点下除了 Ground / Markings / Wires / Cars，其它每一组（Buildings / Street / Court / 以后新加的）都拆成单个物体来收，不会漏掉一类。
// 离场的城市从桌面原点上摘下来（换关时桌面原点会挪到新台面，旧城市不能跟着跳）；由 CCGame.Tick 推进（编辑器截图工具也走得到）。
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public class CityLeave : MonoBehaviour
    {
        class Item { public Transform t; public Vector3 s; public float delay; }
        readonly List<Item> items = new List<Item>();
        readonly List<Transform> early = new List<Transform>();
        Transform ground, cars; Vector3 groundS, carsS;
        float t; int killAt;
        const int KillPerFrame = 120;                         // 每帧最多删多少个物体（大概数）
        public const float Dur = 0.95f;                        // 收完的总时长（新城市 / 新台子要等这么久，免得叠在一起）
        public float Left => Mathf.Max(0, Dur - t);

        public static CityLeave Begin(CityView city)
        {
            var go = city.gameObject; go.name = "CityLeaving";
            var p = go.transform.parent;
            go.transform.SetParent(p ? p.parent : null, true);
            var l = go.AddComponent<CityLeave>(); l.Init(); return l;
        }

        void Init()
        {
            var grow = GetComponent<CityGrow>(); if (grow) Util.Kill(grow);
            float maxD = 0.01f;
            foreach (Transform c in transform)
            {
                if (c.name == "Ground") { ground = c; groundS = c.localScale; }
                else if (c.name == "Cars") { cars = c; carsS = c.localScale; }
                else if (c.name == "Markings" || c.name == "Wires") early.Add(c);
                else foreach (Transform k in c)
                {
                    float d = new Vector2(k.localPosition.x, k.localPosition.z).magnitude;
                    maxD = Mathf.Max(maxD, d);
                    items.Add(new Item { t = k, s = k.localScale, delay = d });
                }
            }
            // 外圈先走、中间最后（和长出来时相反）
            foreach (var it in items) it.delay = 0.1f + (1 - it.delay / maxD) * 0.4f + (it.t.GetSiblingIndex() % 5) * 0.015f;
        }

        /// 返回 false = 收完了（已销毁）
        public bool Tick(float dt)
        {
            t += dt;
            if (cars) { float k = Mathf.Clamp01(t / 0.25f); cars.localScale = carsS * Mathf.Max(0.001f, 1 - k * k); if (k >= 1) cars.gameObject.SetActive(false); }
            if (t > 0.1f) foreach (var e in early) if (e) e.gameObject.SetActive(false);
            foreach (var it in items)
            {
                if (!it.t) continue;
                float k = Mathf.Clamp01((t - it.delay) / 0.3f);
                if (k <= 0) continue;
                // 前 35%：微微往上一弹；后 65%：压扁缩没（横向略撑开）
                float y = k < 0.35f ? 1 + 0.1f * Mathf.Sin(k / 0.35f * Mathf.PI) : 1 - Ease((k - 0.35f) / 0.65f);
                float xz = 1 + 0.15f * k;
                it.t.localScale = new Vector3(it.s.x * xz, it.s.y * Mathf.Max(0.001f, y), it.s.z * xz);
                if (k >= 1) it.t.gameObject.SetActive(false);
            }
            if (ground) { float k = Mathf.Clamp01((t - 0.62f) / 0.3f); float e = Mathf.Max(0.001f, 1 - Ease(k)); ground.localScale = new Vector3(groundS.x * e, groundS.y, groundS.z * e); }
            if (t >= Dur)
            {
                // 11-27 掉帧巡检：整座城（两千多个物体）一帧删掉，头显上要卡约 40 ms。
                // 改成：收完先整体隐藏（看不见、也不再渲染），然后每帧只删一小批，删完再删根节点
                if (gameObject.activeSelf) gameObject.SetActive(false);
                int budget = KillPerFrame;
                while (budget > 0 && killAt < items.Count) { var it = items[killAt++]; if (it.t) { budget -= 1 + it.t.childCount; Util.Kill(it.t.gameObject); } }
                if (killAt < items.Count) return true;
                Util.Kill(gameObject); return false;
            }
            return true;
        }

        static float Ease(float x) => 1 - Mathf.Pow(1 - Mathf.Clamp01(x), 3);
    }
}
