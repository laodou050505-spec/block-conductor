// 开始界面贴图导入：Art/Menu 下的 PNG（由 Tools/cc_menu_assets.py 生成）设好导入参数，登记进 CityKit.menu。
// cs.py 'result.Log(CCMenuImport.Run());'
using System.IO;
using UnityEditor;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCMenuImport
    {
        const string Dir = "Assets/_CrossingChief/Art/Menu";

        [MenuItem("街口指挥家/导入开始界面贴图")]
        public static void Menu() => Debug.Log(Run());

        public static string Run()
        {
            AssetDatabase.Refresh();
            var kit = AssetDatabase.LoadAssetAtPath<CityKit>(CCCityImport.KitPath);
            if (kit == null) return "没有 CityKit";
            kit.menu.Clear();
            int n = 0;
            foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { Dir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                bool shadow = Path.GetFileNameWithoutExtension(p).EndsWith("_sh");
                ti.textureType = TextureImporterType.Default;
                ti.wrapMode = TextureWrapMode.Clamp; ti.alphaIsTransparency = true; ti.mipmapEnabled = true;
                ti.anisoLevel = 4; ti.filterMode = FilterMode.Trilinear;
                // 影子是一团模糊，用小图就够；本体要清楚（头显里离眼睛 0.75 m，近看也不能糊）
                ti.maxTextureSize = shadow ? 256 : 2048;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
                kit.menu.Add(AssetDatabase.LoadAssetAtPath<Texture2D>(p)); n++;
            }
            EditorUtility.SetDirty(kit); AssetDatabase.SaveAssets();
            return $"开始界面贴图 {n} 张已登记";
        }
    }
}
