// 城市从桌面上长出来（开局的过程）：底板先从中间铺开 → 马路标线显出来 → 楼和街具从中间往外一栋栋弹起来（先压扁再弹到 1.08 再回到 1）。
// 每个物体只改自己的 localScale，长完恢复原值；电线 / 彩旗在楼都长完后再出现。
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public class CityGrow : MonoBehaviour
    {
        class Item { public Transform t; public Vector3 s; public float delay; }
        readonly List<Item> items = new List<Item>();
        Transform ground, marks, wires; Vector3 groundS;
        float t = -1; bool on; public bool Done => on && t > total;
        float total = 2.2f;

        /// wait：先等多少秒再开始长（头显里要先搭好垫板 / 工作台，城市才能长在上面）
        public void Begin(float wait = 0)
        {
            items.Clear();
            ground = transform.Find("Ground"); marks = transform.Find("Markings"); wires = transform.Find("Wires");
            if (ground) { groundS = ground.localScale; }
            float maxD = 0.01f;
            foreach (var name in new[] { "Buildings", "Street", "Court" })
            {
                var p = transform.Find(name); if (!p) continue;
                foreach (Transform c in p)
                {
                    float d = new Vector2(c.localPosition.x, c.localPosition.z).magnitude;
                    maxD = Mathf.Max(maxD, d);
                    items.Add(new Item { t = c, s = c.localScale, delay = d });
                }
            }
            foreach (var it in items) { it.delay = 0.45f + it.delay / maxD * 1.2f + (it.t.GetSiblingIndex() % 5) * 0.02f; it.t.localScale = Vector3.zero; }
            if (marks) marks.gameObject.SetActive(false);
            if (wires) wires.gameObject.SetActive(false);
            if (ground) ground.localScale = new Vector3(0.001f, 1, 0.001f);
            t = -wait; on = true;
        }

        void Update() { if (Application.isPlaying && on && t <= total + 0.1f) Tick(Time.deltaTime); }

        public void Tick(float dt)
        {
            if (!on) return;
            t += dt;
            if (t < 0) return;                       // 还在等台子搭好（Begin 里已经全部收成 0）
            if (ground) { float k = Ease(Mathf.Clamp01(t / 0.4f)); ground.localScale = new Vector3(Mathf.Max(0.001f, groundS.x * k), groundS.y, Mathf.Max(0.001f, groundS.z * k)); }
            if (marks && t > 0.35f) marks.gameObject.SetActive(true);
            foreach (var it in items)
            {
                float k = Mathf.Clamp01((t - it.delay) / 0.35f);
                if (k <= 0) { it.t.localScale = Vector3.zero; continue; }
                // 先压扁（横宽竖矮）再弹起来：y 用回弹曲线，xz 轻微反向
                float y = Back(k), xz = 1 + (1 - k) * 0.25f * Mathf.Sin(k * Mathf.PI);
                it.t.localScale = new Vector3(it.s.x * xz, it.s.y * y, it.s.z * xz);
            }
            if (wires && t > total - 0.3f) wires.gameObject.SetActive(true);
            if (t > total) foreach (var it in items) it.t.localScale = it.s;
        }

        static float Ease(float x) => 1 - Mathf.Pow(1 - x, 3);
        static float Back(float x) { const float c1 = 1.9f, c3 = c1 + 1; return 1 + c3 * Mathf.Pow(x - 1, 3) + c1 * Mathf.Pow(x - 1, 2); }
    }
}
