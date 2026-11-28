// 阴影替身（11-26 性能）：楼 / 街具一个渲染器有十几个子网格（每种材质一个），阴影图里每个子网格都要画一次（第 12 关阴影图约 1700 次绘制）。
// 做法：对预制体里每个会投影、子网格不止一个的渲染器，
//   · 把所有不透明子网格并成 1 个子网格；镂空材质（_Cutoff > 0，比如遮阳棚贴花、树叶）的子网格保留各自的材质，影子形状不变
//   · 存成网格资源（Art/ShadowMeshes），挂一个“只投影、不显示”的子物体（ShadowProxy），加进原渲染器所在那一级 LOD
//   · 原渲染器关掉投影
// 替身是原物体的子物体：开局长出 / 离场缩没 / LOD 切换都跟着走；材质用原渲染器里的不透明材质，律动回弹（_Bounce）的顶点动画一致。
// 重复运行安全：先拆掉旧替身、恢复原渲染器投影再重做。
// 菜单 街口指挥家/阴影替身（全部城市预制体）；CCCityImport.Run 生成预制体后也会自动调用。
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CrossingChief.EditorTools
{
    public static class CCShadowProxy
    {
        const string Dir = "Assets/_CrossingChief/Art/ShadowMeshes";
        public const string ProxyName = "ShadowProxy";

        [MenuItem("街口指挥家/阴影替身（全部城市预制体）")]
        public static void Menu() => Debug.Log(ApplyAll());

        public static string ApplyAll()
        {
            var kit = AssetDatabase.LoadAssetAtPath<CityKit>("Assets/_CrossingChief/Art/CityKit.asset");
            int pfs = 0, proxies = 0, before = 0, after = 0;
            foreach (var e in kit.buildings.Concat(kit.props))
            {
                if (e.prefab == null) continue;
                string path = AssetDatabase.GetAssetPath(e.prefab);
                var root = PrefabUtility.LoadPrefabContents(path);
                var (n, b, a) = Apply(root);
                if (n > 0) PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
                pfs++; proxies += n; before += b; after += a;
            }
            AssetDatabase.SaveAssets();
            return $"阴影替身：预制体 {pfs} 个，加替身 {proxies} 个；这些渲染器在阴影图里的绘制次数 {before} → {after}";
        }

        /// 对一个物体（预制体内容或场景实例）加替身；返回（替身数，原阴影绘制次数，现在的次数）
        public static (int n, int before, int after) Apply(GameObject root)
        {
            // 先拆旧替身
            foreach (var old in root.GetComponentsInChildren<Transform>(true).Where(t => t.name == ProxyName).ToList())
            {
                var src = old.parent ? old.parent.GetComponent<MeshRenderer>() : null;
                if (src) src.shadowCastingMode = ShadowCastingMode.On;
                RemoveFromLods(root, old.GetComponent<Renderer>());
                Object.DestroyImmediate(old.gameObject);
            }
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Application.dataPath), Dir));
            int n = 0, before = 0, after = 0;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.shadowCastingMode == ShadowCastingMode.Off || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null;
                var mats = r.sharedMaterials;
                if (mesh == null || mesh.subMeshCount < 2 || mats.Length < 2) continue;
                var (proxyMesh, proxyMats) = Merge(mesh, mats);
                if (proxyMesh == null || proxyMats.Length >= mesh.subMeshCount) continue;
                before += mesh.subMeshCount; after += proxyMats.Length;
                var go = new GameObject(ProxyName); go.transform.SetParent(r.transform, false);
                go.layer = r.gameObject.layer;
                go.AddComponent<MeshFilter>().sharedMesh = proxyMesh;
                var pr = go.AddComponent<MeshRenderer>(); pr.sharedMaterials = proxyMats;
                pr.shadowCastingMode = ShadowCastingMode.ShadowsOnly; pr.receiveShadows = false;
                pr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                pr.lightProbeUsage = LightProbeUsage.Off; pr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.shadowCastingMode = ShadowCastingMode.Off;
                AddToLodOf(root, r, pr);
                n++;
            }
            return (n, before, after);
        }

        /// 不透明子网格并成第 0 个子网格（材质 = 第一个不透明材质），镂空的各自保留
        static (Mesh, Material[]) Merge(Mesh src, Material[] mats)
        {
            string path = $"{Dir}/{src.name}_{(uint)AssetDatabase.GetAssetPath(src).GetHashCode():x8}_shadow.asset";
            var opaque = new List<int>(); var cut = new List<int>();
            for (int i = 0; i < src.subMeshCount; i++)
            {
                var m = i < mats.Length ? mats[i] : null;
                if (m == null) continue;
                if (m.HasProperty("_Cutoff") && m.GetFloat("_Cutoff") > 0) cut.Add(i); else opaque.Add(i);
            }
            if (opaque.Count == 0) return (null, null);
            var outMats = new List<Material> { mats[opaque[0]] };
            foreach (var i in cut) outMats.Add(mats[i]);

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool fresh = mesh == null;
            if (fresh) mesh = new Mesh();
            mesh.Clear();
            mesh.name = src.name + "_shadow";
            mesh.indexFormat = src.vertexCount > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = src.vertices; mesh.normals = src.normals;
            if (src.uv.Length == src.vertexCount) mesh.uv = src.uv;
            if (src.colors.Length == src.vertexCount) mesh.colors = src.colors;      // 回弹 / 风摆等顶点动画可能读顶点色
            mesh.subMeshCount = outMats.Count;
            mesh.SetTriangles(opaque.SelectMany(i => src.GetTriangles(i)).ToArray(), 0, false);
            for (int k = 0; k < cut.Count; k++) mesh.SetTriangles(src.GetTriangles(cut[k]), k + 1, false);
            mesh.bounds = src.bounds;
            if (fresh) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
            return (mesh, outMats.ToArray());
        }

        static void AddToLodOf(GameObject root, Renderer src, Renderer proxy)
        {
            foreach (var lg in root.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = lg.GetLODs(); bool hit = false;
                for (int i = 0; i < lods.Length; i++)
                    if (lods[i].renderers.Contains(src)) { lods[i].renderers = lods[i].renderers.Append(proxy).ToArray(); hit = true; }
                if (hit) lg.SetLODs(lods);
            }
        }

        static void RemoveFromLods(GameObject root, Renderer proxy)
        {
            if (!proxy) return;
            foreach (var lg in root.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = lg.GetLODs(); bool hit = false;
                for (int i = 0; i < lods.Length; i++)
                    if (lods[i].renderers.Contains(proxy)) { lods[i].renderers = lods[i].renderers.Where(x => x != proxy).ToArray(); hit = true; }
                if (hit) lg.SetLODs(lods);
            }
        }
    }
}
