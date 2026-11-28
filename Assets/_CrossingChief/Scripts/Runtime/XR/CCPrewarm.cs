// 开机预热（11-27 用户：头显里不能掉帧、卡顿）。照《木垒》Prewarm 的做法：
// 头显（Vulkan）第一次画某种“着色器 + 关键字 + 网格顶点格式 + 渲染状态”组合时，驱动要现场编译管线，会卡几十毫秒
// （第一次撞车冒烟、第一次出胶带、结局第一朵烟花……评审第一次玩正好全碰上）。
// 做法：开始界面出现之前，把游戏里会画到的每一种东西在相机正前方各画几帧：
//   ① 所有楼 / 道具 / 车预制体里的每个渲染器（每一级 LOD 都算，网格和材质原样，投不投影也照原样）；
//   ② 一座真实搭出来的城市（第 1 关，分帧搭）：底板、人行道、标线、楼上涂鸦、电线彩旗这些运行时生成的网格；
//   ③ 特效与界面：撞车烟团（球）、油漆溅痕 / 胶带（片）、胶带桩（圆柱）、贴纸（深度测试开 / 关两种）、四种字体（带 / 不带描边）、手套。
// 所有东西缩到 0.05 毫米、挂在相机前 1 米（画了但一个像素都不到，玩家看不见）；分几帧做完（每帧最多新加 12 种），
// 总共约 1 秒，发生在开机后、开始界面出现之前（头追踪就绪前本来就要等）。编辑器里也跑一遍（同一套流程，便于发现报错）。
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;

namespace CrossingChief
{
    public class CCPrewarm : MonoBehaviour
    {
        public static bool Done { get; private set; }
        public static bool Running { get; private set; }
        public static float Seconds { get; private set; }
        public static int Count { get; private set; }
        public static float Worst;                                  // 预热期间最长的一帧（秒，CCHeadsetPerf 记）
        public static float WorstWork;                              // 预热代码自己在一帧里干活最久的一次（秒）
        static float workStart;
        static void WorkBegin() => workStart = Time.realtimeSinceStartup;
        public static string WorstAt = ""; static string stage = "";
        static void WorkEnd() { float w = Time.realtimeSinceStartup - workStart; if (w > WorstWork) { WorstWork = w; WorstAt = stage; } }
        const float Tiny = 0.00005f;                                // 每件东西缩到 0.05 mm

        public static void Begin(CCGame game, Camera cam)
        {
            if (Done || Running || game == null || game.kit == null || cam == null) return;
            Running = true;
            var go = new GameObject("CCPrewarm");
            go.AddComponent<CCPrewarm>().StartCoroutine(go.GetComponent<CCPrewarm>().Run(game, cam));
        }

        IEnumerator Run(CCGame game, Camera cam)
        {
            float t0 = Time.realtimeSinceStartup; var kit = game.kit; WorstWork = 0; stage = "开头"; WorkBegin();
            var root = new GameObject("CCPrewarm_Root").transform;
            root.SetParent(cam.transform, false);                   // 跟着头：一直在视野正中
            root.localPosition = new Vector3(0, 0, 1f); root.localRotation = Quaternion.identity;
            int n = 0;
            bool Tick() => ++n % 12 == 0;

            stage = "预制体";
            // ① 预制体里的每个渲染器（按 材质组 + 顶点格式 + 投影 去重）
            var seen = new HashSet<string>(); var sb = new System.Text.StringBuilder();
            var prefabs = new List<GameObject>();
            foreach (var e in kit.buildings) if (e.prefab) prefabs.Add(e.prefab);
            foreach (var e in kit.props) if (e.prefab) prefabs.Add(e.prefab);
            foreach (var e in kit.cars) if (e.prefab) prefabs.Add(e.prefab);
            foreach (var pf in prefabs)
                foreach (var r in pf.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
                    if (mesh == null) continue;
                    sb.Clear();
                    foreach (var m in r.sharedMaterials) sb.Append(m ? RuntimeHelpers.GetHashCode(m) : 0).Append(',');
                    foreach (var a in mesh.GetVertexAttributes()) sb.Append((int)a.attribute).Append(':').Append((int)a.format).Append(a.dimension).Append(';');
                    sb.Append('|').Append((int)r.shadowCastingMode).Append(r.receiveShadows ? 1 : 0);
                    if (!seen.Add(sb.ToString())) continue;
                    var g = new GameObject("pw"); g.transform.SetParent(root, false); g.transform.localScale = Vector3.one * (Tiny / Mathf.Max(1e-4f, mesh.bounds.size.magnitude));
                    g.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var nr = g.AddComponent<MeshRenderer>(); nr.sharedMaterials = r.sharedMaterials;
                    nr.shadowCastingMode = r.shadowCastingMode; nr.receiveShadows = r.receiveShadows;
                    if (Tick()) { WorkEnd(); yield return null; WorkBegin(); }
                }

            stage = "城市";
            // ② 一座真实的城市（第 1 关，分帧搭；楼是 LOD 组，缩这么小会被剔掉 —— 楼的网格 ① 已经画过，这里要的是运行时生成的那些网格）
            var cityHolder = new GameObject("pw_city").transform; cityHolder.SetParent(root, false); cityHolder.localScale = Vector3.one * (Tiny / 1.2f);
            var lv1 = Levels.All[0];
            var job = CityBuilder.Start(cityHolder, new Sim(lv1).net, kit, (int)lv1.seed, true);
            WorkEnd(); yield return null; WorkBegin();
            while (!job.Step()) { WorkEnd(); yield return null; WorkBegin(); }

            stage = "特效";
            // ③ 特效与界面
            void Prim(PrimitiveType t, Material m, bool shadow = false)
            {
                if (m == null) return;
                var g = Util.Prim(t);
                g.transform.SetParent(root, false); g.transform.localScale = Vector3.one * Tiny;
                var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m;
                r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = shadow;
                n++;
            }
            Prim(PrimitiveType.Sphere, kit.puffMat); Prim(PrimitiveType.Quad, kit.splatMat); Prim(PrimitiveType.Quad, kit.tapeMat); Prim(PrimitiveType.Cylinder, kit.postMat, true);
            Prim(PrimitiveType.Quad, kit.wireMat);
            if (kit.flagMats != null) foreach (var m in kit.flagMats) Prim(PrimitiveType.Quad, m);
            foreach (var m in new[] { kit.asphalt, kit.sidewalk, kit.boardSide, kit.boardTrim, kit.lineWhite, kit.lineYellow, kit.arrow, kit.court, kit.fence }) Prim(PrimitiveType.Quad, m);
            foreach (var s in kit.gSheets) { Prim(PrimitiveType.Quad, s.mat); Prim(PrimitiveType.Quad, s.matStatic); }
            foreach (var s in kit.gMurals) { Prim(PrimitiveType.Quad, s.mat); Prim(PrimitiveType.Quad, s.matStatic); }
            WorkEnd(); yield return null; WorkBegin();
            stage = "贴纸字体手套";
            // 贴纸：深度测试照常（界面纸片）/ 永远在前（弹出字）
            var stickerTex = kit.Menu("hud_p_yellow") ?? kit.starOn;
            if (kit.stickerShader)
                foreach (var zt in new[] { UnityEngine.Rendering.CompareFunction.LessEqual, UnityEngine.Rendering.CompareFunction.Always })
                {
                    var m = new Material(kit.stickerShader) { hideFlags = HideFlags.DontSave }; if (stickerTex) m.SetTexture("_BaseMap", stickerTex);
                    m.SetFloat("_ZTest", (float)zt); m.renderQueue = 3150;
                    Prim(PrimitiveType.Quad, m);
                }
            WorkEnd(); yield return null; WorkBegin();
            stage = "字体";
            // 四种字体：不描边 / 描边
            foreach (var f in new[] { kit.fontZh, kit.fontEn, kit.noteZh, kit.noteEn })
            {
                if (f == null) continue;
                for (int k = 0; k < 2; k++)
                {
                    var g = new GameObject("pw_text"); g.transform.SetParent(root, false); g.transform.localScale = Vector3.one * Tiny;
                    var t = g.AddComponent<TextMeshPro>(); t.font = f; t.text = "街口 AB 12"; t.fontSize = 1;
                    if (k == 1) { t.fontMaterial.EnableKeyword("OUTLINE_ON"); t.outlineWidth = 0.2f; }
                    n++;
                    WorkEnd(); yield return null; WorkBegin();              // 每段字一帧：第一次用一种字体要上传整张图集（头显上一帧放不下好几张）
                }
            }
            stage = "手套";
            // 手套：网格只有位置 + 法线（和 HandGhost 的动态网格一样的顶点格式）
            var fill = Resources.Load<Material>("HandGhostFill"); var line = Resources.Load<Material>("HandGhostLine");
            if (fill && line)
            {
                var srcMesh = Util.PrimMesh(PrimitiveType.Sphere);
                var hm = new Mesh { name = "pw_hand" }; hm.SetVertices(srcMesh.vertices); hm.SetNormals(srcMesh.normals); hm.SetTriangles(srcMesh.triangles, 0);
                foreach (var m in new[] { fill, line })
                {
                    var g = new GameObject("pw_hand"); g.transform.SetParent(root, false); g.transform.localScale = Vector3.one * Tiny;
                    g.AddComponent<MeshFilter>().sharedMesh = hm;
                    var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = new Material(m) { hideFlags = HideFlags.DontSave };
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                    n++;
                }
            }

            // 画几帧（阴影、透明、描边各 pass 都要真的提交一次）
            WorkEnd();
            for (int f = 0; f < 4; f++) yield return null;
            Destroy(root.gameObject);
            Count = n; Seconds = Time.realtimeSinceStartup - t0;
            Done = true; Running = false;
            Debug.Log($"[街口指挥家][预热] {n} 种组合，用时 {Seconds:0.00}s，代码最长一帧 {WorstWork * 1000f:0}ms，实际最长一帧 {Worst * 1000f:0}ms");
            Destroy(gameObject);
        }
    }
}
