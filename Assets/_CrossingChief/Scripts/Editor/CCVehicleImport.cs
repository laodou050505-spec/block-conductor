// 车辆导入：ArtSource/Models 的 FBX + ArtSource/Livery 贴图 → Assets/_CrossingChief/Art，
// 按 materials.json（Blender 导出时写的材质清单）建 ToyPaint 材质并重映射，生成带两级 LOD 的预制体。
// 命令行：cs.py 'result.Log(CCVehicleImport.Run(result));'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CrossingChief.EditorTools
{
    public static class CCVehicleImport
    {
        public const string Art = "Assets/_CrossingChief/Art";
        public static readonly string[] Kinds = { "sedan", "taxi", "icecream", "lowrider", "hotrod", "ambulance", "truck" };

        [MenuItem("街口指挥家/导入车辆")]
        public static void Menu() => Debug.Log(Run(null));

        public static string Run(object result)
        {
            var log = new System.Text.StringBuilder();
            string root = Path.GetDirectoryName(Application.dataPath);
            foreach (var d in new[] { "Vehicles", "Livery", "Materials", "Prefabs" }) Directory.CreateDirectory(Path.Combine(root, Art, d));
            foreach (var f in Directory.GetFiles(Path.Combine(root, "ArtSource/Livery"), "*.png")) File.Copy(f, Path.Combine(root, Art, "Livery", Path.GetFileName(f)), true);
            foreach (var k in Kinds) File.Copy(Path.Combine(root, $"ArtSource/Models/car_{k}.fbx"), Path.Combine(root, Art, "Vehicles", $"car_{k}.fbx"), true);
            AssetDatabase.Refresh();

            CCArtImport.CopyDir("ArtSource/CityTex", Art + "/CityTex", "*.png");
            AssetDatabase.Refresh();
            CCArtImport.SetupTextures(Art + "/Livery");
            CCArtImport.SetupTextures(Art + "/CityTex");
            var mats = CCArtImport.BuildMaterials("ArtSource/Models/materials.json", null, 1);

            foreach (var k in Kinds)
            {
                string p = $"{Art}/Vehicles/car_{k}.fbx";
                // 车模型保持可读：导入时要读顶点（判断车头、生成描边网格）。中途再切可读 / 重新导入会把已经设好的车头旋转冲掉（11-24 车倒着 / 横着开的根因）
                var missing = CCArtImport.ImportFbx(p, mats, true);
                foreach (var nm in missing) log.AppendLine($"  {k}: 清单里没有材质 {nm}");

                // 预制体：外面套一层，把车头转到 +Z；LOD0 近看、LOD1 远看
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                var holder = new GameObject($"Car_{k}");
                var model = (GameObject)PrefabUtility.InstantiatePrefab(go, holder.transform);
                var front = FrontDir(model);
                model.transform.localRotation = Quaternion.FromToRotation(front, Vector3.forward);
                var lg = model.GetComponent<LODGroup>();
                if (lg != null)
                {
                    var lods = lg.GetLODs();
                    if (lods.Length >= 2) { lods[0].screenRelativeTransitionHeight = 0.03f; lods[1].screenRelativeTransitionHeight = 0.0f; }
                    // 描边：每一级精细度各一个描边网格，挂在对应的车身下面，并加进同一级 LOD
                    for (int li = 0; li < lods.Length; li++)
                    {
                        var extra = new List<Renderer>(lods[li].renderers);
                        foreach (var r in lods[li].renderers)
                        {
                            var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                            var om = OutlineMesh(mf.sharedMesh, $"{Art}/Vehicles/Outline/{k}_{mf.sharedMesh.name}_outline.asset");
                            var og = new GameObject("Outline"); og.transform.SetParent(r.transform, false);
                            og.AddComponent<MeshFilter>().sharedMesh = om;
                            var orr = og.AddComponent<MeshRenderer>(); orr.sharedMaterial = OutlineMat();
                            orr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; orr.receiveShadows = false;
                            orr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                            extra.Add(orr);
                        }
                        lods[li].renderers = extra.ToArray();
                    }
                    lg.SetLODs(lods);
                    lg.fadeMode = LODFadeMode.None;
                }
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                }
                var b = Bounds(holder);
                // 车底接地阴影：比车身大一圈的柔和椭圆暗斑，贴着路面
                var sh = GameObject.CreatePrimitive(PrimitiveType.Quad); sh.name = "ContactShadow";
                UnityEngine.Object.DestroyImmediate(sh.GetComponent<Collider>());
                sh.transform.SetParent(holder.transform, false);
                sh.transform.localRotation = Quaternion.Euler(90, 0, 0);
                sh.transform.localPosition = new Vector3(b.center.x, 0.0004f, b.center.z);
                sh.transform.localScale = new Vector3(b.size.x * 1.35f, b.size.z * 1.25f, 1);
                var shm = AssetDatabase.LoadAssetAtPath<Material>($"{Art}/Materials/G_CarShadow.mat");
                if (shm == null) { shm = new Material(Shader.Find("CrossingChief/SoftShadow")); AssetDatabase.CreateAsset(shm, $"{Art}/Materials/G_CarShadow.mat"); }
                var shr = sh.GetComponent<MeshRenderer>(); shr.sharedMaterial = shm; shr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; shr.receiveShadows = false;
                int tris0 = lg != null ? (int)lg.GetLODs()[0].renderers.Sum(r => { var m = r.GetComponent<MeshFilter>().sharedMesh; long c = 0; for (int i = 0; i < m.subMeshCount; i++) c += m.GetIndexCount(i); return c / 3; }) : 0;
                var (lh, lt) = Lamps(holder);
                bool frontOk = holder.transform.InverseTransformPoint(lh).z > holder.transform.InverseTransformPoint(lt).z + 0.01f;
                if (!frontOk) Debug.LogError($"{k}: 车头没有朝 +Z");
                PrefabUtility.SaveAsPrefabAsset(holder, $"{Art}/Prefabs/Car_{k}.prefab");
                UnityEngine.Object.DestroyImmediate(holder);
                log.AppendLine($"  {k}: 车头朝 +Z {(frontOk ? "✓" : "✗")}，缺材质 {missing.Count}，尺寸 {b.size.x:0.000}×{b.size.y:0.000}×{b.size.z:0.000} m，车头原方向 {front}，LOD0 {tris0} 面");
            }
            AssetDatabase.SaveAssets();
            return "车辆导入完成\n" + log;
        }

        public static Material OutlineMat()
        {
            string mp = $"{Art}/Materials/G_CarOutline.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { m = new Material(Shader.Find("CrossingChief/ToyOutline")); AssetDatabase.CreateAsset(m, mp); }
            // 白色贴纸边（深色描边压在深色柏油上看不出来；11-24 对比后定白色）
            m.SetColor("_Color", new Color(1f, 0.98f, 0.94f)); m.SetFloat("_Width", 3.5f); m.SetFloat("_Push", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// 描边网格：原网格所有三角形合成一个子网格；同一位置的顶点（硬边、UV 缝、零件拼缝）法线取平均 → 外扩时不裂
        static Mesh OutlineMesh(Mesh src, string path)
        {
            var v = src.vertices; var n = src.normals;
            var tris = new List<int>(); for (int i = 0; i < src.subMeshCount; i++) tris.AddRange(src.GetTriangles(i));
            var sum = new Dictionary<Vector3Int, Vector3>();
            var key = new Vector3Int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                key[i] = Vector3Int.RoundToInt(v[i] * 20000f);
                sum.TryGetValue(key[i], out var a); sum[key[i]] = a + n[i];
            }
            var sn = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) { var a = sum[key[i]]; sn[i] = a.sqrMagnitude > 1e-12f ? a.normalized : n[i]; }
            var m = new Mesh { name = src.name + "_outline", indexFormat = v.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(v); m.SetNormals(sn); m.SetTriangles(tris, 0); m.RecalculateBounds();
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Application.dataPath), Path.GetDirectoryName(path)));
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (old != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // 车头方向：大灯（LightFront 材质）所在的那一侧
        /// 大灯（LightFront）和尾灯（LightRear）的世界坐标中心（模型必须可读）
        static (Vector3 head, Vector3 tail) Lamps(GameObject root)
        {
            Vector3 h = Vector3.zero, t = Vector3.zero; int nh = 0, nt = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
                if (r == null || mesh == null || !mf.name.Contains("LOD0")) continue;
                var v = mesh.vertices;
                for (int s = 0; s < mesh.subMeshCount && s < r.sharedMaterials.Length; s++)
                {
                    var m = r.sharedMaterials[s]; if (m == null) continue;
                    bool f = m.name == "LightFront", b = m.name == "LightRear"; if (!f && !b) continue;
                    foreach (var i in mesh.GetTriangles(s)) { var w = mf.transform.TransformPoint(v[i]); if (f) { h += w; nh++; } else { t += w; nt++; } }
                }
            }
            return (h / Mathf.Max(1, nh), t / Mathf.Max(1, nt));
        }

        // 车头方向（模型局部）：大灯中心 − 尾灯中心，吸附到 ±X / ±Z
        static Vector3 FrontDir(GameObject model)
        {
            var (h, t) = Lamps(model);
            var d = model.transform.InverseTransformDirection(h - t); d.y = 0;
            if (d.sqrMagnitude < 1e-10f) { Debug.LogError("车头判断失败：读不到大灯 / 尾灯顶点（模型要可读）"); return Vector3.forward; }
            return Mathf.Abs(d.x) > Mathf.Abs(d.z) ? new Vector3(Mathf.Sign(d.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(d.z));
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds();
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

    }
}
