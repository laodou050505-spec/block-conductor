// 城市导入：ArtSource/City（楼房）+ ArtSource/Props（道具）+ ArtSource/CityTex（贴图）→ Assets/_CrossingChief/Art，
// 建材质、预制体（两级 LOD），建地面材质，填写 CityKit。
// 命令行：cs.py 'result.Log(CCCityImport.Run());'
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCCityImport
    {
        const string Art = CCArtImport.Art;
        public const string KitPath = Art + "/CityKit.asset";

        [System.Serializable] class GRect { public float u0, v0, u1, v1, aspect; }
        [System.Serializable] class GSheetJ { public string name, category; public GRect[] pieces; }
        [System.Serializable] class GMuralJ { public string name; public float aspect; }
        [System.Serializable] class GJson { public GSheetJ[] sheets; public GMuralJ[] murals; }

        [MenuItem("街口指挥家/导入城市")]
        public static void Menu() => Debug.Log(Run());

        public static string Run()
        {
            var log = new System.Text.StringBuilder();
            CCArtImport.CopyDir("ArtSource/CityTex", Art + "/CityTex", "*.png");
            CCArtImport.CopyDir("ArtSource/Livery", Art + "/Livery", "*.png");
            CCArtImport.CopyDir("ArtSource/City", Art + "/City", "*.fbx");
            CCArtImport.CopyDir("ArtSource/Props", Art + "/Props", "*.fbx");
            AssetDatabase.Refresh();
            CCArtImport.SetupTextures(Art + "/CityTex");
            CCArtImport.SetupTextures(Art + "/Livery");
            var mats = CCArtImport.BuildMaterials("ArtSource/City/materials.json");
            // 楼专用的回弹版材质（B_ 开头）：楼和贴在楼上的涂鸦一起跟节拍压扁回弹；街具共用同名材质但不回弹（街具里混着不回弹的零件，比如路灯灯罩、红绿灯的灯）
            var bmats = new Dictionary<string, Material>();
            foreach (var kv in mats.ToList())
            {
                string bp = $"{Art}/Materials/B_{kv.Key}.mat";
                var bm = AssetDatabase.LoadAssetAtPath<Material>(bp);
                if (bm == null) { bm = new Material(kv.Value); AssetDatabase.CreateAsset(bm, bp); }
                bm.CopyPropertiesFromMaterial(kv.Value); bm.shader = kv.Value.shader; bm.renderQueue = kv.Value.renderQueue;
                bm.SetFloat("_Bounce", 1);
                EditorUtility.SetDirty(bm);
                bmats[kv.Key] = bm;
            }
            CCArtImport.BuildMaterials("ArtSource/Props/materials.json", mats);
            CCArtImport.BuildMaterials("ArtSource/Models/materials.json", mats, 1);       // 车的材质（道具里共用的 Rubber 等）：保持车的模板值     // 道具里共用的 Rubber 等

            var kit = AssetDatabase.LoadAssetAtPath<CityKit>(KitPath);
            if (kit == null) { kit = ScriptableObject.CreateInstance<CityKit>(); AssetDatabase.CreateAsset(kit, KitPath); }
            kit.buildings.Clear(); kit.props.Clear();
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Application.dataPath), Art, "Prefabs/City"));
            foreach (var (folder, prefix, list) in new[] { ("City", "bld_", kit.buildings), ("Props", "prop_", kit.props) })
            {
                foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { $"{Art}/{folder}" }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(g);
                    string key = Path.GetFileNameWithoutExtension(p).Substring(prefix.Length);
                    var missing = CCArtImport.ImportFbx(p, folder == "City" ? bmats : mats);
                    if (missing.Count > 0) log.AppendLine($"  {key}: 缺材质 {string.Join(",", missing)}");
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                    var holder = new GameObject(key);
                    var model = (GameObject)PrefabUtility.InstantiatePrefab(go, holder.transform);
                    var lg = model.GetComponent<LODGroup>();
                    if (lg != null)
                    {
                        var lods = lg.GetLODs();
                        if (lods.Length >= 2) { lods[0].screenRelativeTransitionHeight = 0.04f; lods[1].screenRelativeTransitionHeight = 0.0f; lg.SetLODs(lods); }
                        lg.fadeMode = LODFadeMode.None;
                    }
                    foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true)) r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    CCShadowProxy.Apply(holder);                    // 阴影替身：阴影图里一个渲染器只画 1 次（不透明部分并成一个子网格）
                    var pf = PrefabUtility.SaveAsPrefabAsset(holder, $"{Art}/Prefabs/City/{key}.prefab");
                    Object.DestroyImmediate(holder);
                    list.Add(new CityKit.Entry { key = key, prefab = pf });
                }
            }
            // 地面材质
            Material M(string name, Color c, float smooth, string tex = null, bool cut = false)
            {
                string mp = $"{Art}/Materials/G_{name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (m == null) { m = new Material(Shader.Find("CrossingChief/ToyPaint")); AssetDatabase.CreateAsset(m, mp); }
                m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_ClearCoat", 0); m.SetFloat("_Metallic", 0);
                m.SetFloat("_GrainScale", 3000); m.SetFloat("_GrainNormal", 0.02f); m.SetFloat("_GrainRough", 0.05f); m.SetFloat("_EdgeLift", 0);
                m.SetTexture("_BaseMap", tex != null ? CCArtImport.FindTex(tex) : null);
                m.SetFloat("_Cutoff", cut ? 0.5f : 0); m.SetFloat("_AlphaToMask", cut ? 1 : 0); m.SetFloat("_ZOffset", cut ? -1 : 0);
                m.renderQueue = cut ? 2450 : -1;
                EditorUtility.SetDirty(m);
                return m;
            }
            kit.asphalt = M("Asphalt", Color.white, 0.12f, "asphalt.png");
            kit.sidewalk = M("Sidewalk", new Color(0.93f, 0.9f, 0.88f), 0.2f, "sidewalk.png");
            kit.boardSide = M("BoardSide", new Color(0.36f, 0.25f, 0.55f), 0.35f);
            kit.boardTrim = M("BoardTrim", new Color(1f, 0.37f, 0.64f), 0.4f);
            kit.lineWhite = M("LineWhite", new Color(0.96f, 0.94f, 0.9f), 0.3f);
            kit.lineYellow = M("LineYellow", new Color(1f, 0.82f, 0.25f), 0.3f);
            kit.arrow = M("Arrow", Color.white, 0.3f, "arrow.png", true);
            kit.court = M("Court", Color.white, 0.25f, "court.png");
            kit.fence = M("Fence", Color.white, 0.5f, "chainlink.png", true);
            kit.fence.SetFloat("_Cull", 0);
            foreach (var bg in new[] { kit.sidewalk, kit.boardSide, kit.boardTrim, kit.court, kit.fence }) bg.SetFloat("_Calm", 1);
            foreach (var fg in new[] { kit.asphalt, kit.lineWhite, kit.lineYellow, kit.arrow }) fg.SetFloat("_Calm", 0);
            kit.wireMat = M("Wire", new Color(0.16f, 0.15f, 0.18f), 0.3f);
            kit.tapeMat = M("Tape", Color.white, 0.45f, "tape.png"); kit.tapeMat.SetFloat("_Cull", 0); kit.tapeMat.SetColor("_EmissionColor", new Color(0.25f, 0.2f, 0f));
            kit.postMat = M("TapePost", new Color(1f, 0.48f, 0.17f), 0.4f);
            kit.puffMat = M("Puff", Color.white, 0.2f);
            kit.splatMat = M("Splat", Color.white, 0.25f, "splat.png", true);
            // 声音
            CCArtImport.CopyDir("ArtSource/Audio", Art + "/Audio", "*.wav");
            // 涂鸦字
            CCArtImport.CopyDir("ArtSource/GText", Art + "/GText", "*.png");
            AssetDatabase.Refresh();
            kit.sfx.Clear();
            foreach (var g in AssetDatabase.FindAssets("t:AudioClip", new[] { Art + "/Audio" }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g); var ai = (AudioImporter)AssetImporter.GetAtPath(p);
                bool music = Path.GetFileName(p).StartsWith("music_");
                var st = ai.defaultSampleSettings; st.loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad; st.compressionFormat = AudioCompressionFormat.Vorbis; st.quality = music ? 0.6f : 0.8f;
                ai.defaultSampleSettings = st; ai.forceToMono = !music; ai.SaveAndReimport();
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                if (clip.name == "music_day") kit.musicDay = clip; else if (clip.name == "music_night") kit.musicNight = clip; else kit.sfx.Add(clip);
            }
            kit.gtext.Clear();
            foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { Art + "/GText" }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g); var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                ti.wrapMode = TextureWrapMode.Clamp; ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.maxTextureSize = 2048; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport();
                kit.gtext.Add(AssetDatabase.LoadAssetAtPath<Texture2D>(p));
            }
            // 界面：贴纸着色器、关卡贴纸、星星、TextMeshPro 字体（中文站酷快乐体 / 英文 Bungee，动态图集）
            kit.stickerShader = Shader.Find("CrossingChief/Sticker");
            kit.lvStickers.Clear();
            for (int i = 1; i <= 12; i++) kit.lvStickers.Add(AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/GText/lv_{i:00}.png"));
            kit.starOn = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/GText/star_on.png"); kit.starOff = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/GText/star_off.png");
            TMPro.TMP_FontAsset FontAsset(string ttf, string outName)
            {
                string fp = $"{Art}/Fonts/{outName}.asset";
                var fa = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(fp);
                if (fa != null) return fa;
                Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Application.dataPath), Art, "Fonts"));
                File.Copy(Path.Combine(Path.GetDirectoryName(Application.dataPath), "ArtSource/Fonts", ttf), Path.Combine(Path.GetDirectoryName(Application.dataPath), Art, "Fonts", ttf), true);
                AssetDatabase.Refresh();
                var font = AssetDatabase.LoadAssetAtPath<Font>($"{Art}/Fonts/{ttf}");
                fa = TMPro.TMP_FontAsset.CreateFontAsset(font, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, TMPro.AtlasPopulationMode.Dynamic, true);
                fa.name = outName;
                AssetDatabase.CreateAsset(fa, fp);
                fa.material.name = outName + " Material"; AssetDatabase.AddObjectToAsset(fa.material, fa);
                foreach (var tex in fa.atlasTextures) { tex.name = outName + " Atlas"; AssetDatabase.AddObjectToAsset(tex, fa); }
                AssetDatabase.SaveAssets();
                return fa;
            }
            kit.fontZh = FontAsset("ZCOOLKuaiLe-Regular.ttf", "CC_ZCOOL");
            kit.fontEn = FontAsset("Bungee-Regular.ttf", "CC_Bungee");
            kit.noteZh = FontAsset("LXGWWenKai-Regular.ttf", "CC_WenKai");
            kit.noteEn = FontAsset("CoveredByYourGrace.ttf", "CC_Grace");
            kit.cars.Clear();
            foreach (var k in CCVehicleImport.Kinds) kit.cars.Add(new CityKit.Entry { key = k, prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Art}/Prefabs/Car_{k}.prefab") });
            var flagCols = new[] { new Color(1f, 0.37f, 0.64f), new Color(0.13f, 0.78f, 0.75f), new Color(1f, 0.82f, 0.25f), new Color(0.56f, 0.36f, 0.97f), new Color(0.61f, 0.88f, 0.36f), new Color(1f, 0.55f, 0.26f) };
            kit.flagMats = flagCols.Select((c, i) => { var m = M("Flag" + i, c, 0.35f); m.SetFloat("_Cull", 0); m.SetFloat("_Calm", 1); return m; }).ToArray();
            // 涂鸦：贴片图集 + 壁画
            CCArtImport.CopyDir("ArtSource/Graffiti", Art + "/Graffiti", "*.png");
            AssetDatabase.Refresh();
            foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { Art + "/Graffiti" }))
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g));
                ti.wrapMode = TextureWrapMode.Clamp; ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.sRGBTexture = true;
                ti.anisoLevel = 4; ti.maxTextureSize = 2048; ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            var gj = JsonUtility.FromJson<GJson>(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "ArtSource/Graffiti/graffiti.json")));
            Material GM(string name, bool bounce = true)
            {
                string mp = bounce ? $"{Art}/Materials/{name}.mat" : $"{Art}/Materials/{name}_static.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (m == null) { m = new Material(Shader.Find("CrossingChief/ToyPaint")); AssetDatabase.CreateAsset(m, mp); }
                m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Graffiti/{name}.png"));
                m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.45f); m.SetFloat("_ClearCoat", 0.15f); m.SetFloat("_Metallic", 0);
                m.SetFloat("_GrainScale", 3500); m.SetFloat("_GrainNormal", 0.02f); m.SetFloat("_GrainRough", 0.05f); m.SetFloat("_EdgeLift", 0); m.SetFloat("_AOStrength", 0);
                m.SetFloat("_Cutoff", 0.5f); m.SetFloat("_AlphaToMask", 1); m.SetFloat("_ZOffset", -1); m.renderQueue = 2450;
                m.SetFloat("_Calm", 0f); m.SetFloat("_Bounce", bounce ? 1 : 0);      // 涂鸦是这座城的身份：不压（11-25 用户：城市太素）；回弹和它贴着的东西一致，否则会在墙里墙外来回穿（闪）
                EditorUtility.SetDirty(m);
                return m;
            }
            kit.gSheets.Clear(); kit.gMurals.Clear();
            foreach (var sh in gj.sheets)
            {
                var e = new CityKit.GSheet { name = sh.name, category = sh.category, mat = GM(sh.name), matStatic = GM(sh.name, false) };
                foreach (var r in sh.pieces) { e.rects.Add(new Vector4(r.u0, r.v0, r.u1, r.v1)); e.aspects.Add(r.aspect); }
                kit.gSheets.Add(e);
            }
            foreach (var mu in gj.murals) kit.gMurals.Add(new CityKit.GMural { name = mu.name, mat = GM(mu.name), matStatic = GM(mu.name, false), aspect = mu.aspect });
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            return $"城市导入完成：楼 {kit.buildings.Count} 栋，道具 {kit.props.Count} 种，涂鸦图集 {kit.gSheets.Count}（{kit.gSheets.Sum(x => x.rects.Count)} 块），壁画 {kit.gMurals.Count}\n" + log;
        }
    }
}
