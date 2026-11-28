// 城市穿模巡检（用户 11-24：不许穿模）。在当前场景里已经搭好的城市上跑：
//   1. 每个物体（楼 / 街具 / 红绿灯 / 电线）的近看版网格按“连在一起的零件”拆开，每个零件一个凸包碰撞体
//   2. 不同物体的零件两两求穿透深度（Physics.ComputePenetration），> 容差就记一条
//   3. 车道空间（马路上方 0–5 cm，大货车最高 4.3 cm）里不许伸进任何东西（井盖 / 雨水口这类贴地的除外）
// cs.py 'result.Log(CCCityAudit.Run());'
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCCityAudit
    {
        public const float Tol = 0.0004f;            // 0.4 mm（游戏尺寸）以内算贴着
        public const float LaneHeight = 0.05f;
        public static bool Debug_;

        class Part { public string owner, bld; public bool body; public Collider col; public Bounds b; }

        public static string Run(int maxReport = 40)
        {
            var city = Object.FindFirstObjectByType<CityView>();
            if (city == null) return "场景里没有城市";
            var tmp = new GameObject("__audit").transform;
            var parts = new List<Part>();
            int owners = 0;
            void AddOwner(GameObject go, string tag, string bldName = null, Transform skip = null)
            {
                owners++;
                int first = parts.Count;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (skip && mf.transform.IsChildOf(skip)) continue;
                    var r = mf.GetComponent<MeshRenderer>();
                    if (r == null || !r.enabled || mf.sharedMesh == null) continue;
                    if (mf.name.Contains("LOD1") || mf.name.StartsWith("Graffiti") || mf.name == CCShadowProxy.ProxyName) continue;   // 阴影替身和原网格重合，不算零件
                    foreach (var piece in Split(mf.sharedMesh))
                    {
                        var host = new GameObject("p"); host.transform.SetParent(tmp, false);
                        host.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation); host.transform.localScale = mf.transform.lossyScale;
                        var mc = host.AddComponent<MeshCollider>(); mc.sharedMesh = piece; mc.convex = true; mc.contactOffset = 0.00005f;     // 接触偏移：默认值是按米级场景设的，毫米级零件会把“挨得近”算成穿透
                        parts.Add(new Part { owner = tag, bld = bldName, col = mc, b = mc.bounds });
                    }
                }
                // 楼：体积最大的零件 = 楼体（带女儿墙，屋顶是凹进去的，凸包会把屋顶整个填满）→ 标出来，屋顶小物不和它比
                if (skip != null && parts.Count > first)
                {
                    var big = parts.Skip(first).OrderByDescending(q => q.b.size.x * q.b.size.y * q.b.size.z).First(); big.body = true;
                }
            }
            var bld = city.transform.Find("Buildings");
            int roofItems = 0; var roofFloat = new List<(string a, string b, float d, Vector3 at)>();
            if (bld) foreach (Transform t in bld)
                {
                    var roof = t.Find("Rooftop");
                    AddOwner(t.gameObject, "楼 " + t.name + Pos(t.position), t.name + Pos(t.position), roof ? roof : t.Find("__none__") ?? t);
                    if (roof)
                    {
                        // 屋顶小物：各自一个物体；底面必须落在屋顶平台上（不能悬空、不能陷进去）
                        foreach (Transform it in roof)
                        {
                            AddOwner(it.gameObject, "屋顶 " + it.name + Pos(it.position), t.name + Pos(t.position));
                            roofItems++;
                            var rs = it.GetComponentsInChildren<Renderer>().Where(x => !x.name.Contains("LOD1") && x.name != CCShadowProxy.ProxyName).ToList();
                            if (rs.Count == 0) continue;
                            float bottom = rs.Min(x => x.bounds.min.y);
                            var box = new Bounds(); bool first2 = true;
                            foreach (var x in rs) { if (first2) { box = x.bounds; first2 = false; } else box.Encapsulate(x.bounds); }
                            box.Expand(-2 * Tol);
                            foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
                            {
                                if (mf.transform.IsChildOf(roof) || mf.name.Contains("LOD1") || mf.name.StartsWith("Graffiti") || mf.name == CCShadowProxy.ProxyName || mf.sharedMesh == null) continue;
                                var M = mf.transform.localToWorldMatrix; var vs = mf.sharedMesh.vertices; var ts = mf.sharedMesh.triangles;
                                for (int q = 0; q < ts.Length; q += 3)
                                {
                                    var a = M.MultiplyPoint3x4(vs[ts[q]]); var b2 = M.MultiplyPoint3x4(vs[ts[q + 1]]); var c = M.MultiplyPoint3x4(vs[ts[q + 2]]);
                                    if (TriBox(box, a, b2, c)) { roofFloat.Add(("屋顶 " + it.name + Pos(it.position), "楼 " + t.name + "（" + mf.name + "）", Tol, (a + b2 + c) / 3)); break; }
                                }
                            }
                            if (Mathf.Abs(bottom - roof.position.y) > 0.0015f) roofFloat.Add(("屋顶 " + it.name, "屋顶平台（离平台 " + ((bottom - roof.position.y) * 1000).ToString("0.0") + " mm）", Mathf.Abs(bottom - roof.position.y), it.position));
                        }
                    }
                }
            var street = city.transform.Find("Street");
            if (street) foreach (Transform t in street) AddOwner(t.gameObject, t.name + Pos(t.position));
            var wires = city.transform.Find("Wires");
            if (wires) foreach (Transform t in wires) AddOwner(t.gameObject, "电线 " + t.name + Pos(t.position));
            Physics.SyncTransforms();

            var sb = new StringBuilder(); int n = 0; var seen = new HashSet<string>();
            void Report(string a, string b, float d, Vector3 at)
            {
                string key = string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;
                if (!seen.Add(key)) return;
                n++;
                if (n <= maxReport) sb.AppendLine($"  {a} × {b}：{d * 1000:0.0} mm @ {Pos(at)}");
            }
            foreach (var f in roofFloat) Report(f.a, f.b, f.d, f.at);
            // 两两（先用包围盒筛）
            for (int i = 0; i < parts.Count; i++)
                for (int j = i + 1; j < parts.Count; j++)
                {
                    var A = parts[i]; var B = parts[j];
                    if (A.owner == B.owner) continue;
                    if (!A.b.Intersects(B.b)) continue;
                    if (A.bld != null && A.bld == B.bld) continue;          // 屋顶小物 × 自家楼：下面用三角面精确测（PhysX 在毫米尺度下“网格对凸包”会误报）
                    var ca = A.col; var cb = B.col;
                    if (Physics.ComputePenetration(ca, ca.transform.position, ca.transform.rotation, cb, cb.transform.position, cb.transform.rotation, out var dir, out var dist) && dist > Tol)
                        Report(A.owner + (Debug_ ? $"[{A.b.size * 1000:0.0}{(A.body ? "体" : "")}]" : ""), B.owner + (Debug_ ? $"[{B.b.size * 1000:0.0}{(B.body ? "体" : "")}]" : ""), dist, (A.b.center + B.b.center) / 2);
                }
            // 车道空间
            int laneHits = 0;
            var net = city.GetComponent<CityView>();
            foreach (var lane in LaneBoxes(city))
            {
                foreach (var p in parts)
                {
                    if (!p.b.Intersects(lane.bounds)) continue;
                    if (p.b.max.y < lane.bounds.min.y + 0.0015f) continue;             // 贴地的（井盖、雨水口、标线）
                    if (Physics.ComputePenetration(p.col, p.col.transform.position, p.col.transform.rotation, lane, lane.transform.position, lane.transform.rotation, out _, out var d) && d > Tol)
                    { laneHits++; Report(p.owner, "车道空间", d, p.b.center); }
                }
            }
            Object.DestroyImmediate(tmp.gameObject);
            return $"穿模巡检：物体 {owners} 个（屋顶小物 {roofItems}），零件 {parts.Count} 个 → 穿插 {n} 处（其中伸进车道 {laneHits}）\n" + sb;
        }

        /// 三角形和轴对齐盒子是否相交（分离轴测试：盒子 3 根轴 + 三角形法线 + 9 根叉积轴）
        static bool TriBox(Bounds box, Vector3 a, Vector3 b, Vector3 c)
        {
            var cen = box.center; var h = box.extents;
            Vector3 v0 = a - cen, v1 = b - cen, v2 = c - cen;
            Vector3 e0 = v1 - v0, e1 = v2 - v1, e2 = v0 - v2;
            bool Sep(Vector3 ax)
            {
                if (ax.sqrMagnitude < 1e-14f) return false;
                float p0 = Vector3.Dot(v0, ax), p1 = Vector3.Dot(v1, ax), p2 = Vector3.Dot(v2, ax);
                float r = h.x * Mathf.Abs(ax.x) + h.y * Mathf.Abs(ax.y) + h.z * Mathf.Abs(ax.z);
                return Mathf.Max(p0, Mathf.Max(p1, p2)) < -r || Mathf.Min(p0, Mathf.Min(p1, p2)) > r;
            }
            foreach (var ax in new[] { Vector3.right, Vector3.up, Vector3.forward }) if (Sep(ax)) return false;
            if (Sep(Vector3.Cross(e0, e1))) return false;
            foreach (var u in new[] { Vector3.right, Vector3.up, Vector3.forward })
                foreach (var e in new[] { e0, e1, e2 }) if (Sep(Vector3.Cross(u, e))) return false;
            return true;
        }

        static string Pos(Vector3 p) => $"({p.x:0.000},{p.y:0.000},{p.z:0.000})";

        /// 车道空间：马路（底板上的柏油、非人行道部分）上方 0–5 cm 的盒子。由人行道格子反推：底板范围内、不在任何 Walk* 格子里的区域
        static List<BoxCollider> LaneBoxes(CityView city)
        {
            var list = new List<BoxCollider>();
            var ground = city.transform.Find("Ground"); if (ground == null) return list;
            var walks = ground.Cast<Transform>().Where(t => t.name.StartsWith("Walk")).Select(t => t.GetComponent<Renderer>().bounds).ToList();
            var board = ground.Find("Board").GetComponent<Renderer>().bounds;
            // 在底板上按 5 mm 网格采样，连成行，再合并成盒子（简单够用）
            float step = 0.005f, y0 = board.max.y + 0.0005f;
            var host = new GameObject("__lanes"); host.transform.SetParent(city.transform.parent ?? city.transform, true);
            for (float z = board.min.z + step / 2; z < board.max.z; z += step)
            {
                float runStart = float.NaN;
                for (float x = board.min.x + step / 2; x <= board.max.x + step; x += step)
                {
                    bool road = x < board.max.x && !walks.Any(w => x > w.min.x && x < w.max.x && z > w.min.z && z < w.max.z);
                    if (road && float.IsNaN(runStart)) runStart = x;
                    if (!road && !float.IsNaN(runStart))
                    {
                        var bc = host.AddComponent<BoxCollider>();
                        bc.center = host.transform.InverseTransformPoint(new Vector3((runStart + x - step) / 2, y0 + LaneHeight / 2, z));
                        bc.size = new Vector3(x - runStart, LaneHeight, step * 0.9f);
                        list.Add(bc);
                        runStart = float.NaN;
                    }
                }
            }
            Physics.SyncTransforms();
            EditorApplication.delayCall += () => { if (host) Object.DestroyImmediate(host); };
            return list;
        }

        /// 按“连在一起”拆网格（顶点位置焊接后做并查集），每块一个小网格
        static readonly Dictionary<Mesh, List<Mesh>> cache = new Dictionary<Mesh, List<Mesh>>();
        public static List<Mesh> Split(Mesh m)
        {
            if (cache.TryGetValue(m, out var hit) && hit.All(x => x != null)) return hit;
            var v = m.vertices; var tris = m.triangles;
            var key = new Dictionary<Vector3Int, int>(); var weld = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var q = Vector3Int.RoundToInt(v[i] * 100000f);
                if (!key.TryGetValue(q, out var w)) { w = key.Count; key[q] = w; }
                weld[i] = w;
            }
            var parent = Enumerable.Range(0, key.Count).ToArray();
            int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = Find(weld[tris[t]]), b = Find(weld[tris[t + 1]]), c = Find(weld[tris[t + 2]]);
                parent[b] = a; parent[Find(c)] = a;
            }
            var groups = new Dictionary<int, List<Vector3>>();
            for (int i = 0; i < v.Length; i++)
            {
                int g = Find(weld[i]);
                if (!groups.TryGetValue(g, out var l)) groups[g] = l = new List<Vector3>();
                l.Add(v[i]);
            }
            var outList = new List<Mesh>();
            foreach (var g in groups.Values)
            {
                if (g.Count < 4) continue;
                // 凸包只要点：给一组退化三角形，MeshCollider 烘焙凸包时只看顶点
                var pm = new Mesh(); pm.SetVertices(g);
                var idx = new List<int>(); for (int i = 0; i + 2 < g.Count; i++) idx.AddRange(new[] { 0, i + 1, i + 2 });
                pm.SetTriangles(idx, 0);
                outList.Add(pm);
            }
            cache[m] = outList;
            return outList;
        }
    }
}
