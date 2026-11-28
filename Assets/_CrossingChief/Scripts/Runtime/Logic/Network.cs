// 路网：由关卡里的路口描述生成车道片段（直路 + 路口内的转弯连接段）。
// 从 Three.js 原型 src/logic/network.js 逐行移植，纯 C#，不依赖 UnityEngine。
// 坐标：桌面平面 (x, z)，x 向玩家右手，z 朝向玩家；N = -z（远离玩家）。靠右行驶。单位：米。
// 换到 Unity 世界：world = 桌面原点 + 右 * x - 前 * z（见 CityRig.ToWorld）。
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrossingChief
{
    public static class Dir
    {
        public static readonly string[] All = { "N", "E", "S", "W" };
        public static (float x, float z) V(string a) => a switch { "N" => (0, -1), "S" => (0, 1), "E" => (1, 0), _ => (-1, 0) };
        public static string Opp(string a) => a switch { "N" => "S", "S" => "N", "E" => "W", _ => "E" };
        public static string Axis(string a) => a == "N" || a == "S" ? "NS" : "EW";
    }

    public static class Geo
    {
        public const float LaneOff = 0.03f;   // 车道中心离道路中线
        public const float Half = 0.06f;      // 路口方框半宽 = 道路半宽
        public const float BoxLen = 0.12f;    // 手挡判定盒沿车道方向的长度
        public const float BoxHalfW = 0.065f; // 手挡判定盒横向半宽
    }

    [Serializable]
    public class NodeSpec
    {
        public string id; public float x, z; public bool light; public string phase = "NS";
        public Dictionary<string, string> arms = new Dictionary<string, string>(); // arm → "edge" / 相邻路口 id
    }

    public class MapSpec { public float bx = 0.5f, bz = 0.3f; public List<NodeSpec> nodes = new List<NodeSpec>(); }

    public class Node
    {
        public string id; public float x, z; public bool light; public string phase;
        public Dictionary<string, string> arms; public List<string> armList;
    }

    public class Piece
    {
        public string id, kind;            // kind: road / conn
        public List<(float x, float z)> pts; public List<float> cum; public float len;
        // road
        public string toNode, toArm; public bool fromEdge, toEdge; public string fromNode, fromArm;
        // conn
        public string node, inArm, outArm, turn, next;
    }

    public struct Pose { public float x, z, hx, hz; }

    public class Entry { public string id, node, arm, piece; }

    public class HandBox { public string node, arm; public float cx, cz, halfLen, halfW; public bool alongX; string key; public string Key => key ??= node + ":" + arm; }   // 11-27 缓存：每步都要读，原来每次都拼一个新字符串

    public class Net
    {
        public float bx, bz;
        public Dictionary<string, Node> nodes = new Dictionary<string, Node>();
        public Dictionary<string, Piece> pieces = new Dictionary<string, Piece>();
        public Dictionary<string, List<string>> conflicts = new Dictionary<string, List<string>>();
        public List<Entry> entries = new List<Entry>(), exits = new List<Entry>();
        public List<HandBox> boxes = new List<HandBox>();

        static (float, float) Right(float dx, float dz) => (-dz, dx);

        static Piece Poly(List<(float x, float z)> pts)
        {
            var p = new Piece { pts = pts, cum = new List<float> { 0 } };
            for (int i = 1; i < pts.Count; i++) p.cum.Add(p.cum[i - 1] + Hyp(pts[i].x - pts[i - 1].x, pts[i].z - pts[i - 1].z));
            p.len = p.cum[p.cum.Count - 1];
            return p;
        }
        static float Hyp(float a, float b) => (float)Math.Sqrt(a * a + b * b);

        public static Pose PointAt(Piece piece, float s)
        {
            var pts = piece.pts; var cum = piece.cum;
            float t = Math.Max(0, Math.Min(piece.len, s));
            int i = 1;
            while (i < cum.Count - 1 && cum[i] < t) i++;
            var a = pts[i - 1]; var b = pts[i];
            float seg = cum[i] - cum[i - 1]; if (seg < 1e-9f) seg = 1e-9f;
            float k = (t - cum[i - 1]) / seg;
            float hx = (b.x - a.x) / seg, hz = (b.z - a.z) / seg;
            float over = s - t; // 超出片段两端时沿端点方向外推
            return new Pose { x = a.x + (b.x - a.x) * k + hx * over, z = a.z + (b.z - a.z) * k + hz * over, hx = hx, hz = hz };
        }

        /// 点到片段的投影：返回 (s, 垂直距离)
        public static (float s, float d) Project(Piece piece, float x, float z)
        {
            float bestS = 0, bestD = float.MaxValue;
            for (int i = 1; i < piece.pts.Count; i++)
            {
                var a = piece.pts[i - 1]; var b = piece.pts[i];
                float vx = b.x - a.x, vz = b.z - a.z, L2 = vx * vx + vz * vz; if (L2 < 1e-12f) L2 = 1e-12f;
                float k = Math.Max(0, Math.Min(1, ((x - a.x) * vx + (z - a.z) * vz) / L2));
                float px = a.x + vx * k, pz = a.z + vz * k, d = Hyp(x - px, z - pz);
                if (d < bestD) { bestD = d; bestS = piece.cum[i - 1] + (float)Math.Sqrt(L2) * k; }
            }
            return (bestS, bestD);
        }

        public static Net Build(MapSpec spec)
        {
            var net = new Net { bx = spec.bx, bz = spec.bz };
            foreach (var n in spec.nodes)
                net.nodes[n.id] = new Node { id = n.id, x = n.x, z = n.z, light = n.light, phase = n.phase ?? "NS", arms = n.arms, armList = Dir.All.Where(a => n.arms.ContainsKey(a) && n.arms[a] != null).ToList() };

            (float, float) ArmPoint(Node n, string a) { var d = Dir.V(a); return (n.x + d.x * Geo.Half, n.z + d.z * Geo.Half); }
            (float, float) EdgePoint(Node n, string a) { var d = Dir.V(a); return d.x != 0 ? (d.x * net.bx, n.z) : (n.x, d.z * net.bz); }
            List<(float x, float z)> LanePts((float x, float z) p0, (float x, float z) p1)
            {
                float dx = p1.x - p0.x, dz = p1.z - p0.z, L = Hyp(dx, dz);
                var (rx, rz) = Right(dx / L, dz / L);
                return new List<(float, float)> { (p0.x + rx * Geo.LaneOff, p0.z + rz * Geo.LaneOff), (p1.x + rx * Geo.LaneOff, p1.z + rz * Geo.LaneOff) };
            }

            // 直路
            foreach (var n in net.nodes.Values)
                foreach (var a in n.armList)
                {
                    string v = n.arms[a];
                    var far = v == "edge" ? EdgePoint(n, a) : ArmPoint(net.nodes[v], Dir.Opp(a));
                    var pin = Poly(LanePts(far, ArmPoint(n, a)));
                    pin.id = $"in:{n.id}:{a}"; pin.kind = "road"; pin.toNode = n.id; pin.toArm = a; pin.fromEdge = v == "edge";
                    net.pieces[pin.id] = pin;
                    if (v == "edge")
                    {
                        net.entries.Add(new Entry { id = $"{n.id}:{a}", node = n.id, arm = a, piece = pin.id });
                        var po = Poly(LanePts(ArmPoint(n, a), EdgePoint(n, a)));
                        po.id = $"out:{n.id}:{a}"; po.kind = "road"; po.toEdge = true; po.fromNode = n.id; po.fromArm = a;
                        net.pieces[po.id] = po;
                        net.exits.Add(new Entry { id = $"{n.id}:{a}", node = n.id, arm = a, piece = po.id });
                    }
                }

            // 路口内连接段（二次贝塞尔）
            var conns = new List<Piece>();
            foreach (var n in net.nodes.Values)
                foreach (var a in n.armList)
                    foreach (var b in n.armList)
                    {
                        if (a == b) continue;
                        var pin = net.pieces[$"in:{n.id}:{a}"];
                        var P0 = pin.pts[pin.pts.Count - 1];
                        var ho = Dir.V(b);
                        var (rx, rz) = Right(ho.x, ho.z);
                        var ap = ArmPoint(n, b);
                        (float x, float z) P2 = (ap.Item1 + rx * Geo.LaneOff, ap.Item2 + rz * Geo.LaneOff);
                        var hi = Dir.V(a); hi = (-hi.x, -hi.z);
                        float cross = hi.x * ho.z - hi.z * ho.x;
                        string turn = b == Dir.Opp(a) ? "S" : cross > 0 ? "R" : "L";
                        List<(float x, float z)> pts;
                        if (turn == "S") pts = new List<(float, float)> { P0, P2 };
                        else
                        {
                            (float x, float z) C = hi.x == 0 ? (P0.x, P2.z) : (P2.x, P0.z);
                            pts = new List<(float, float)>();
                            int N = turn == "L" ? 10 : 6;
                            for (int i = 0; i <= N; i++)
                            {
                                float t = i / (float)N, u = 1 - t;
                                pts.Add((u * u * P0.x + 2 * u * t * C.x + t * t * P2.x, u * u * P0.z + 2 * u * t * C.z + t * t * P2.z));
                            }
                        }
                        var c = Poly(pts);
                        c.id = $"c:{n.id}:{a}:{b}"; c.kind = "conn"; c.node = n.id; c.inArm = a; c.outArm = b; c.turn = turn;
                        c.next = n.arms[b] == "edge" ? $"out:{n.id}:{b}" : $"in:{n.arms[b]}:{Dir.Opp(b)}";
                        net.pieces[c.id] = c; conns.Add(c);
                    }

            // 冲突表：同一路口、来自不同入口、轨迹相距小于车宽
            var samples = new Dictionary<string, List<(float, float)>>();
            foreach (var c in conns)
            {
                var list = new List<(float, float)>();
                for (float s = 0; s <= c.len; s += 0.006f) { var q = PointAt(c, s); list.Add((q.x, q.z)); }
                samples[c.id] = list;
            }
            foreach (var c in conns)
            {
                var lst = new List<string>();
                foreach (var d in conns)
                {
                    if (c.node != d.node || c.inArm == d.inArm) continue;
                    bool hit = c.outArm == d.outArm;
                    if (!hit)
                        foreach (var p in samples[c.id]) { foreach (var q in samples[d.id]) if (Hyp(p.Item1 - q.Item1, p.Item2 - q.Item2) < 0.036f) { hit = true; break; } if (hit) break; }
                    if (hit) lst.Add(d.id);
                }
                net.conflicts[c.id] = lst;
            }

            // 手挡判定盒
            foreach (var n in net.nodes.Values)
                foreach (var a in n.armList)
                {
                    string v = n.arms[a];
                    float len = Geo.BoxLen;
                    if (v != "edge")
                    {
                        var m = net.nodes[v];
                        float L = Hyp(m.x - n.x, m.z - n.z) - 2 * Geo.Half;
                        len = Math.Min(len, L / 2 - 0.02f);
                    }
                    var d = Dir.V(a);
                    float c = Geo.Half + len / 2;
                    net.boxes.Add(new HandBox { node = n.id, arm = a, cx = n.x + d.x * c, cz = n.z + d.z * c, alongX = d.x != 0, halfLen = len / 2, halfW = Geo.BoxHalfW });
                }
            return net;
        }

        /// 从 (路口, 入口) 到出口的片段序列（不含当前入口直路）；不可达或要掉头返回 null
        public List<string> RouteFrom(string nodeId, string inArm, string exitId)
        {
            var ex = exits.FirstOrDefault(e => e.id == exitId);
            if (ex == null) return null;
            var prev = new Dictionary<string, string> { [nodeId] = null };
            var q = new Queue<string>(); q.Enqueue(nodeId);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                if (cur == ex.node) break;
                foreach (var a in nodes[cur].armList)
                {
                    var v = nodes[cur].arms[a];
                    if (v != "edge" && !prev.ContainsKey(v)) { prev[v] = cur; q.Enqueue(v); }
                }
            }
            if (!prev.ContainsKey(ex.node)) return null;
            var path = new List<string>();
            for (var c = ex.node; c != null; c = prev[c]) path.Insert(0, c);
            var outList = new List<string>();
            string arm = inArm;
            for (int i = 0; i < path.Count; i++)
            {
                var n = nodes[path[i]];
                string outArm = i == path.Count - 1 ? ex.arm : n.armList.First(a => n.arms[a] == path[i + 1]);
                if (outArm == arm) return null;
                string cid = $"c:{n.id}:{arm}:{outArm}";
                outList.Add(cid); outList.Add(pieces[cid].next);
                arm = Dir.Opp(outArm);
            }
            return outList;
        }

        public HandBox BoxAt(float x, float z, float grow = 0)
        {
            foreach (var b in boxes)
            {
                float ax = b.alongX ? b.halfLen : b.halfW, az = b.alongX ? b.halfW : b.halfLen;
                if (Math.Abs(x - b.cx) <= ax + grow && Math.Abs(z - b.cz) <= az + grow) return b;
            }
            return null;
        }
    }
}
