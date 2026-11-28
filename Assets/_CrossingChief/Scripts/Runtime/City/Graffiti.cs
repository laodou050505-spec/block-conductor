// 涂鸦城：开局整座城就是满墙涂鸦（用户 11-24 定）。
// 楼房模型里带着涂鸦位置标记（空物体 gslot_<类型>_<宽>x<高>_<序号>，尺寸单位 = 模型 mm，模型 1 单位 = 游戏 0.1 m）：
//   shutter 卷帘门    → 一整块字母涂鸦或角色（几乎每扇都有）
//   mural   左侧空墙  → 壁画；墙太扁就排一串字母涂鸦
//   tag     右侧墙脚  → 一串小标记 / 贴纸 / 海报
//   roof    女儿墙外侧 → 天台签名（字母涂鸦）
//   band    窗间墙    → 偶尔一块（真实街头上层很少有人喷）
//   rooftop 屋顶前半块 → 天台地面上的大字母涂鸦 / 角色（玩家从前上方看，屋顶是最大的一块面）
// 同一个父物体、同一张图集的贴片合并成一个网格（挂在楼下面，跟着楼一起动），不投影。
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace CrossingChief
{
    public class GraffitiPainter
    {
        class Batch { public List<Vector3> v = new List<Vector3>(); public List<Vector3> n = new List<Vector3>(); public List<Vector2> uv = new List<Vector2>(); public List<int> t = new List<int>(); }
        public struct Piece { public Material mat; public Vector4 uv; public float aspect; }

        readonly Dictionary<Material, Batch> batches = new Dictionary<Material, Batch>();
        readonly Transform owner;
        readonly System.Random rnd;
        public readonly List<Piece> letters, chars, tags, murals;
        public int count;

        /// bounce = 贴在跟节拍回弹的楼上（用回弹版材质）；false = 贴在不动的东西上（底板侧面）
        public GraffitiPainter(Transform owner, CityKit kit, System.Random rnd, bool bounce = true)
        {
            this.owner = owner; this.rnd = rnd;
            Material M(Material a, Material b) => bounce ? a : (b ? b : a);
            List<Piece> Pool(string cat) => kit.gSheets.Where(s => s.category == cat && s.mat != null).SelectMany(s => s.rects.Select((r, i) => new Piece { mat = M(s.mat, s.matStatic), uv = r, aspect = s.aspects[i] })).ToList();
            letters = Pool("letters"); chars = Pool("characters"); tags = Pool("tags");
            murals = kit.gMurals.Where(m => m.mat != null).Select(m => new Piece { mat = M(m.mat, m.matStatic), uv = new Vector4(0, 0, 1, 1), aspect = m.aspect }).ToList();
        }
        public bool Ready => letters.Count > 0 && chars.Count > 0 && tags.Count > 0;
        float R => (float)rnd.NextDouble();
        public Piece Pick(List<Piece> pool) => pool[rnd.Next(pool.Count)];

        /// 一块贴片：c = 中心，nrm = 朝外法线，up = 贴片的“上”（墙上就是世界上方）
        public void Add(Piece p, Vector3 c, Vector3 nrm, Vector3 up, float w, float h, float rot = 0, bool flip = false)
        {
            if (!batches.TryGetValue(p.mat, out var b)) batches[p.mat] = b = new Batch();
            up = (up - nrm * Vector3.Dot(up, nrm)).normalized;
            Vector3 right = Vector3.Cross(up, -nrm).normalized;                 // 面对贴片的人的右手
            if (rot != 0) { var q = Quaternion.AngleAxis(rot, nrm); right = q * right; up = q * up; }
            var r = right * (w / 2); var u = up * (h / 2);
            // 分层：每块比前一块再往外 0.05 mm（循环 4 层），叠在一起的贴片不抢深度（头显里会闪）
            c += nrm * (0.00005f * (count % 4));
            int o = b.v.Count;
            foreach (var pt in new[] { c - r - u, c - r + u, c + r + u, c + r - u }) { b.v.Add(owner.InverseTransformPoint(pt)); b.n.Add(owner.InverseTransformDirection(nrm)); }
            float u0 = flip ? p.uv.z : p.uv.x, u1 = flip ? p.uv.x : p.uv.z;
            b.uv.Add(new Vector2(u0, p.uv.y)); b.uv.Add(new Vector2(u0, p.uv.w)); b.uv.Add(new Vector2(u1, p.uv.w)); b.uv.Add(new Vector2(u1, p.uv.y));
            b.t.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
            count++;
        }

        /// 在 w×h 的框里放一块，保持宽高比（不拉伸）；fill = 占框比例；slide = 横向余量里的位置（-1 左 … 1 右）
        public void Fit(Piece p, Vector3 c, Vector3 nrm, Vector3 up, float w, float h, float fill, float slide = 0, float rot = 0)
        {
            float pw = Mathf.Min(w, h * p.aspect) * fill, ph = pw / p.aspect;
            var right = Vector3.Cross((up - nrm * Vector3.Dot(up, nrm)).normalized, -nrm).normalized;
            Add(p, c + right * ((w - pw) / 2 * slide), nrm, up, pw, ph, rot, R < 0.4f);
        }

        /// 从左到右排一串：每块高 = 框高 × hMin..hMax，间隔随机，竖向错落，轻微歪斜
        public void Strip(List<Piece> pool, Vector3 c, Vector3 nrm, Vector3 up, float w, float h, float hMin, float hMax, float tilt, float gapMin = 0.05f, float gapMax = 0.6f)
        {
            up = (up - nrm * Vector3.Dot(up, nrm)).normalized;
            var right = Vector3.Cross(up, -nrm).normalized;
            float x = -w / 2 + h * R * 0.3f;
            for (int guard = 0; x < w / 2 && guard < 40; guard++)
            {
                var p = Pick(pool);
                float ph = h * Mathf.Lerp(hMin, hMax, R), pw = ph * p.aspect;
                if (x + pw > w / 2) { if (pw > w * 0.5f) { x += h * 0.2f; continue; } break; }
                float dy = (h - ph) / 2 * (R * 2 - 1);
                Add(p, c + right * (x + pw / 2) + up * dy, nrm, up, pw, ph, (R * 2 - 1) * tilt, R < 0.3f);
                x += pw + h * Mathf.Lerp(gapMin, gapMax, R);
            }
        }

        public void Flush()
        {
            foreach (var kv in batches)
            {
                var b = kv.Value;
                var mesh = new Mesh { name = "Graffiti" };
                mesh.SetVertices(b.v); mesh.SetNormals(b.n); mesh.SetUVs(0, b.uv); mesh.SetTriangles(b.t, 0); mesh.RecalculateBounds();
                var go = new GameObject("Graffiti_" + kv.Key.name);
                go.transform.SetParent(owner, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            batches.Clear();
        }
    }

    public static class Graffiti
    {
        /// awayFromPlayer = 城市里“离玩家远”的方向（屋顶地面涂鸦的“上”朝这个方向，玩家看过去是正的）；eye = 玩家眼睛的大概位置（世界）
        public static int PaintBuilding(GameObject bld, CityKit kit, System.Random rnd, Vector3 awayFromPlayer, Vector3 eye)
        {
            var g = new GraffitiPainter(bld.transform, kit, rnd);
            if (!g.Ready) return 0;
            var tr = bld.transform;
            float unit = 0.1f * tr.lossyScale.x / 1000f;            // 模型 mm → 世界米
            Vector3 center = tr.position;
            float R() => (float)rnd.NextDouble();
            foreach (var t in bld.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("gslot_")) continue;
                var f = t.name.Split('_'); if (f.Length < 4) continue;
                var wh = f[2].Split('x');
                float w = int.Parse(wh[0]) * unit, h = int.Parse(wh[1]) * unit;
                if (f[1] == "rooftop")
                {
                    // 屋顶地面：框的宽沿楼的左右、高沿楼的前后；贴片的“上”朝离玩家远的方向
                    var c0 = t.position + Vector3.up * 0.00004f;
                    // 屋顶只点缀（11-25 用户：涂鸦主要在墙上，屋顶可以有但不要都是）→ 约三分之一的屋顶，尺寸适中
                    if (R() < 0.35f)
                    {
                        if (R() < 0.7f) g.Fit(g.Pick(R() < 0.65f ? g.letters : g.chars), c0, Vector3.up, awayFromPlayer, w, h, 0.78f, R() * 2 - 1, (R() * 2 - 1) * 8);
                        else g.Strip(g.tags.Concat(g.letters).ToList(), c0, Vector3.up, awayFromPlayer, w, h * 0.8f, 0.8f, 1f, 9);
                    }
                    else
                    {
                        // 没喷天台涂鸦：留一个“空屋顶”标记（宽 x 深，单位 0.1 mm），CityBuilder 在上面摆天台小场景；不额外抽随机数，城市其余布局不变
                        var m = new GameObject($"roof_free_{Mathf.RoundToInt(w * 1e4f)}x{Mathf.RoundToInt(h * 1e4f)}").transform;
                        m.SetParent(tr, true); m.position = t.position; m.rotation = tr.rotation;
                    }
                    continue;
                }
                // 墙面：楼中心到标记的水平方向，吸附到楼的前后左右
                var d = tr.InverseTransformDirection(t.position - center); d.y = 0;
                var axis = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? new Vector3(Mathf.Sign(d.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(d.z));
                var nrm = tr.TransformDirection(axis).normalized;
                var c = t.position + nrm * 0.00004f;
                var up = Vector3.up;
                float facing = Vector3.Dot(nrm, (eye - t.position).normalized);       // > 0 = 这面墙朝着玩家
                switch (f[1])
                {
                    case "shutter":
                        if (R() < 0.95f) g.Fit(g.Pick(R() < 0.62f ? g.letters : g.chars), c, nrm, up, w, h, 0.94f);
                        break;
                    case "mural":
                        // 两侧都是空墙：朝玩家的那面画大壁画；背着玩家的那面只在墙脚喷一串标记（看不见的地方不浪费）
                        if (facing < 0.02f) { if (R() < 0.6f) g.Strip(g.tags.Concat(g.letters).ToList(), c - up * (h / 2 - h * 0.06f), nrm, up, w, h * 0.12f, 0.6f, 1f, 9); break; }
                        if (R() > 0.95f) break;
                        float a = w / h;
                        var cand = g.murals.Where(m => Mathf.Abs(Mathf.Log(m.aspect / a)) < 0.45f).ToList();
                        if (cand.Count > 0)
                        {
                            g.Fit(cand[rnd.Next(cand.Count)], c, nrm, up, w, h, 0.97f);
                            if (R() < 0.5f) { var tg = g.Pick(g.tags); float th = h * 0.1f; var right = Vector3.Cross(up, -nrm); g.Add(tg, c + right * (w * 0.33f) - up * (h * 0.38f) + nrm * 0.00003f, nrm, up, th * tg.aspect, th, R() * 16 - 8); }
                        }
                        else g.Strip(R() < 0.5f ? g.letters : g.letters.Concat(g.chars).ToList(), c, nrm, up, w, h, 0.75f, 0.95f, 4, 0.02f, 0.2f);
                        break;
                    case "tag":
                        if (R() < 0.9f) g.Strip(g.tags.Concat(g.letters).ToList(), c, nrm, up, w, h, 0.55f, 1f, 9);
                        break;
                    case "roof":
                        if (R() < 0.7f) g.Fit(g.Pick(g.letters), c, nrm, up, w, h, 1f, R() * 2 - 1);
                        break;
                    case "band":
                        if (R() < 0.9f) { if (R() < 0.6f) g.Strip(g.letters.Concat(g.tags).ToList(), c, nrm, up, w, h, 0.8f, 1f, 4, 0.1f, 0.6f); else g.Fit(g.Pick(R() < 0.6f ? g.letters : g.chars), c, nrm, up, w, h, 1f, R() * 2 - 1); }
                        break;
                    case "column":
                        // 正面留空的那一列：从上到下一串字母涂鸦 / 角色，每块装进宽 × (宽 × 0.9) 的格子，错落一点
                        {
                            float cell = w * 0.9f, y = h / 2 - cell / 2;
                            while (y > -h / 2 + cell / 2 - 0.0001f)
                            {
                                var p = g.Pick(R() < 0.55f ? g.letters : g.chars);
                                g.Fit(p, c + up * y, nrm, up, w, cell, 0.95f, R() * 2 - 1, (R() * 2 - 1) * 6);
                                y -= cell * (1.0f + R() * 0.15f);
                            }
                        }
                        break;
                }
            }
            int n = g.count;
            g.Flush();
            return n;
        }
    }
}
