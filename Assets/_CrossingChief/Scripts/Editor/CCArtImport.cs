// 美术导入的公共部分（车辆 / 楼房 / 道具共用）：
//   贴图导入设置 → 按 Blender 导出的 materials.json 建 / 更新 ToyPaint 材质 → FBX 导入设置 + 材质重映射。
// 材质判断按清单里的数据（金属度、自发光、名字前缀），新增材质不用改代码。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CrossingChief.EditorTools
{
    public static class CCArtImport
    {
        public const string Art = "Assets/_CrossingChief/Art";
        public static readonly string[] TexFolders = { Art + "/Livery", Art + "/CityTex" };
        // 这些贴图平铺（砖墙、屋顶、人行道、柏油、篮球场），其余（贴花、贴纸、箭头）夹边
        static readonly HashSet<string> Repeat = new HashSet<string> { "brick", "roof", "sidewalk", "asphalt", "tape" };

        [Serializable] public class M { public string name; public float[] color; public float rough, metal, coat; public float[] emit; public float emit_strength; public string texture; }
        [Serializable] class ML { public M[] items; }

        static string Root => Path.GetDirectoryName(Application.dataPath);

        public static void CopyDir(string srcRel, string dstRel, string pattern)
        {
            Directory.CreateDirectory(Path.Combine(Root, dstRel));
            foreach (var f in Directory.GetFiles(Path.Combine(Root, srcRel), pattern)) File.Copy(f, Path.Combine(Root, dstRel, Path.GetFileName(f)), true);
        }

        public static void SetupTextures(string folder)
        {
            foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                bool rep = Repeat.Contains(Path.GetFileNameWithoutExtension(path));
                ti.wrapMode = rep ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                ti.alphaIsTransparency = !rep; ti.mipmapEnabled = true; ti.sRGBTexture = true;
                ti.anisoLevel = 4; ti.maxTextureSize = 1024; ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
        }

        public static Texture2D FindTex(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            foreach (var f in TexFolders)
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{f}/{file}");
                if (t != null) return t;
            }
            return null;
        }

        /// 按清单建 / 更新材质；返回 名字 → 材质
        /// stencil：车的材质传 1（描边只画在车身像素以外），其余 0
        public static Dictionary<string, Material> BuildMaterials(string jsonRel, Dictionary<string, Material> into = null, int stencil = 0)
        {
            var mats = into ?? new Dictionary<string, Material>();
            var list = JsonUtility.FromJson<ML>(File.ReadAllText(Path.Combine(Root, jsonRel)));
            var shader = Shader.Find("CrossingChief/ToyPaint");
            Directory.CreateDirectory(Path.Combine(Root, Art, "Materials"));
            foreach (var m in list.items)
            {
                string mp = $"{Art}/Materials/{m.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, mp); }
                mat.shader = shader;
                Configure(mat, m);
                mat.SetFloat("_StencilRef", stencil);
                EditorUtility.SetDirty(mat);
                mats[m.name] = mat;
            }
            AssetDatabase.SaveAssets();
            return mats;
        }

        /// FBX 导入设置（模型 10 倍大做的 → 缩 0.1；用文件里的法线；不要切线 / 动画）+ 按名字重映射材质；返回没找到的材质名
        public static List<string> ImportFbx(string path, Dictionary<string, Material> mats, bool readable = false)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.globalScale = 0.1f; mi.useFileScale = true;
            mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.None;
            mi.importBlendShapes = false; mi.importCameras = false; mi.importLights = false; mi.isReadable = readable;
            mi.meshCompression = ModelImporterMeshCompression.Off; mi.optimizeMeshVertices = true; mi.optimizeMeshPolygons = true;
            mi.animationType = ModelImporterAnimationType.None; mi.importAnimation = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.SaveAndReimport();
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var names = go.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(x => x != null).Select(x => x.name).Distinct().ToList();
            var missing = new List<string>();
            foreach (var nm in names)
            {
                if (!mats.TryGetValue(nm, out var mat)) { missing.Add(nm); continue; }
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), nm), mat);
            }
            mi.SaveAndReimport();
            return missing;
        }

        public static void Configure(Material mat, M m)
        {
            string n = m.name;
            mat.SetColor("_BaseColor", new Color(m.color[0], m.color[1], m.color[2], 1));
            mat.SetFloat("_Metallic", m.metal);
            mat.SetFloat("_Smoothness", 1 - m.rough);
            mat.SetFloat("_ClearCoat", m.coat);
            mat.SetColor("_EmissionColor", m.emit_strength > 0 ? new Color(m.emit[0], m.emit[1], m.emit[2]) * (m.emit_strength * 1.6f) : Color.black);
            bool metal = m.metal >= 0.5f;
            bool rubber = n is "Rubber" or "Liner" or "Whitewall" or "P_Outsole";
            bool paint = n.StartsWith("Paint_") || n == "StripeWhite";
            bool light = m.emit_strength > 0 || n.StartsWith("Light") || n is "SignBox" or "P_Globe" or "P_Ring" or "P_LensOff" or "C_WinGlass" or "C_ShopGlass" or "P_DeckGlass";
            bool glass = n.Contains("Glass");
            bool decal = n.StartsWith("Decal_");
            // 颗粒尺度按游戏尺寸（世界米）：头显里 0.5 米处一个像素约 0.4 mm，颗粒再细就会闪
            (float scale, float nrm, float rough) grain = metal ? (6000, 0.008f, 0.03f) : rubber ? (3000, 0.06f, 0.1f) : paint || decal ? (5000, 0.012f, 0.05f) : (light || glass) ? (5000, 0, 0) : (3500, 0.025f, 0.05f);
            mat.SetFloat("_GrainScale", grain.scale); mat.SetFloat("_GrainNormal", grain.nrm); mat.SetFloat("_GrainRough", grain.rough);
            mat.SetFloat("_AOStrength", light ? 0.12f : 0.38f);
            mat.SetFloat("_EdgeLift", light || glass ? 0 : 1);
            mat.SetTexture("_BaseMap", null);
            mat.SetFloat("_Cutoff", 0); mat.SetFloat("_AlphaToMask", 0); mat.SetFloat("_ZOffset", 0); mat.SetFloat("_Cull", 2);
            mat.renderQueue = -1;
            // 视觉层次：城市（楼 / 街具 / 涂鸦贴纸 / 雨棚）= 背景层；车漆 / 车身涂装 = 前景层；马路、红绿灯的灯、路灯灯罩不动
            bool lamp = n is "P_LensOff" or "P_Ring" or "P_Globe" || n.StartsWith("Light");
            bool carDecal = decal && !(n is "Decal_stickers" or "Decal_awning");
            mat.SetFloat("_Calm", !lamp && (n.StartsWith("C_") || n.StartsWith("P_") || n is "Decal_stickers" or "Decal_awning") ? 1 : 0);
            mat.SetFloat("_Pop", paint || carDecal ? 1 : 0);
            // 檐口 / 压顶 / 窗框这类米白线脚：俯视时满城都是亮边，是“乱”的主要来源 → 压暗到墙面附近
            if (n is "C_Trim" or "C_Stone" or "C_WinFrame") mat.SetColor("_BaseColor", new Color(m.color[0], m.color[1], m.color[2]) * 0.82f);
            var tex = FindTex(m.texture);
            // 夜里亮的窗：玻璃材质设窗灯颜色（顶点色蓝通道 = 每扇窗的随机数，按点亮比例逐盏亮）
            if (n is "C_WinGlass" or "C_ShopGlass") { mat.SetColor("_WindowGlow", new Color(1f, 0.74f, 0.4f) * (n == "C_ShopGlass" ? 2.4f : 1.8f)); mat.SetColor("_EmissionColor", Color.black); }
            if (decal)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Cutoff", 0.5f); mat.SetFloat("_AlphaToMask", 1);
                bool own = n is "Decal_icecream_sign" or "Decal_awning";        // 招牌 / 雨棚本身就是这张图的载体，不是叠在别的面上
                mat.SetFloat("_ZOffset", own ? 0 : -1);
                mat.SetFloat("_ClearCoat", own ? 0.1f : 0.3f);
                mat.renderQueue = 2450;
            }
            else if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);           // 砖墙、屋顶这类平铺贴图：颜色乘在贴图上（砖墙在 Unity 里按楼染色）
            }
        }
    }
}
