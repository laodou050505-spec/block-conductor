// 一键打包到 PICO（照 PaperSiege/PSBuild 改）：PICO 设置（透视 + 手势 + 眼动）→ 运行时着色器保底 → 图标 / 公司片头 → APK。
//   菜单 街口指挥家/打包 APK；命令行：cs.py 'CCBuild.BuildApkLater();'（下一帧开始，结果追加到 /tmp/crossingchief_build.txt）
//   注意：编辑器必须用 -buildTarget Android 启动，否则 PICO 处理清单的代码不编译，打出来是平面应用。
//   英文系统里的应用名在 Assets/Plugins/Android/AppName.androidlib/res/values-en（其它语言用产品名《街口指挥家》）。
//   公司片头：MADE WITH + TRIPO 标志（品牌规范：去掉 Made with Unity；头显里只显示 VR Splash Image，两处都要填）。
using System;
using System.Linq;
using System.IO;
using ByteDance.PICO.XR;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;

namespace CrossingChief.EditorTools
{
    public static class CCBuild
    {
        public const string ProductNameZh = "街口指挥家", AppId = "com.tripoxr.crossingchief";
        public const string ScenePath = "Assets/_CrossingChief/Scenes/Game_XR.unity";
        const string PicoSettingPath = "Assets/Resources/PXR_ProjectSetting.asset";
        const string ResultFile = "/tmp/crossingchief_build.txt";
        public const string IconPath = "Assets/_CrossingChief/Art/Icon/icon_1024.png";
        const string SplashPath = "Assets/_CrossingChief/Art/Brand/made_with_tripo.png";
        const string SplashVrPath = "Assets/_CrossingChief/Art/Brand/made_with_tripo_vr.png";
        const string KeepDir = "Assets/_CrossingChief/Resources/ShaderKeep";

        public static string Prepare()
        {
            var c = AssetDatabase.LoadAssetAtPath<PXR_ProjectSetting>(PicoSettingPath);
            if (!c)
            {
                if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
                c = ScriptableObject.CreateInstance<PXR_ProjectSetting>(); AssetDatabase.CreateAsset(c, PicoSettingPath);
            }
            c.portalInited = true; c.handTracking = true; c.videoSeeThrough = true; c.eyeTracking = true;
            c.handTrackingSupportType = HandTrackingSupport.ControllersAndHands;
            EditorUtility.SetDirty(c);
            string keep = ShaderKeep();
            var gs = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            so.FindProperty("m_InstancingStripping").intValue = 2;   // 运行时 new Material：实例化变体全部保留（MonsterCity 11-09 的坑）
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(gs);
            PlayerSettings.enableFrameTimingStats = true;
            AssetDatabase.SaveAssets();
            return $"hand={c.handTracking} eye={c.eyeTracking} vst={c.videoSeeThrough} {keep}";
        }

        /// 运行时唯一 new 出来的材质是贴纸（CCUI.Sprite / GraffitiPop / 手写数字……，着色器 CrossingChief/Sticker）：
        /// 在 Resources 放一张保底材质，保证着色器和它的变体一定打进包（否则真机上是粉色或看不见）
        static string ShaderKeep()
        {
            if (!AssetDatabase.IsValidFolder("Assets/_CrossingChief/Resources")) AssetDatabase.CreateFolder("Assets/_CrossingChief", "Resources");
            if (!AssetDatabase.IsValidFolder(KeepDir)) AssetDatabase.CreateFolder("Assets/_CrossingChief/Resources", "ShaderKeep");
            var kit = AssetDatabase.LoadAssetAtPath<CityKit>(CCCityImport.KitPath);
            if (kit == null || kit.stickerShader == null) return "保底：没找到贴纸着色器";
            string path = KeepDir + "/Sticker.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(kit.stickerShader); AssetDatabase.CreateAsset(m, path); }
            m.shader = kit.stickerShader; m.enableInstancing = true; EditorUtility.SetDirty(m);
            return "保底：Sticker.mat";
        }

        public static void ApplyIcon()
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(IconPath);
            if (ti == null) { Debug.LogWarning("[街口指挥家] 没找到图标 " + IconPath + "（先执行 CCBuild.MakeIcon()）"); return; }
            if (ti.textureCompression != TextureImporterCompression.Uncompressed || ti.mipmapEnabled) { ti.textureCompression = TextureImporterCompression.Uncompressed; ti.mipmapEnabled = false; ti.SaveAndReimport(); }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { tex });
            var nt = NamedBuildTarget.Android;
            foreach (var kind in new[] { UnityEditor.Android.AndroidPlatformIconKind.Legacy, UnityEditor.Android.AndroidPlatformIconKind.Round })
            { var icons = PlayerSettings.GetPlatformIcons(nt, kind); foreach (var ic in icons) ic.SetTextures(tex); PlayerSettings.SetPlatformIcons(nt, kind, icons); }
        }

        /// 公司片头：普通启动画面标志列表 + 头显 VR Splash Image（头显里只显示后者）
        public static string ApplySplash()
        {
            var ti = AssetImporter.GetAtPath(SplashPath) as TextureImporter;
            if (ti == null) return "没找到启动画面图 " + SplashPath;
            if (ti.textureType != TextureImporterType.Sprite || ti.mipmapEnabled || ti.textureCompression != TextureImporterCompression.Uncompressed)
            { ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single; ti.mipmapEnabled = false; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.alphaIsTransparency = true; ti.SaveAndReimport(); }
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(SplashPath);
            PlayerSettings.SplashScreen.show = true; PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.13f, 0.12f, 0.12f);
            PlayerSettings.SplashScreen.logos = new[] { PlayerSettings.SplashScreenLogo.Create(2f, sp) };
            var vi = AssetImporter.GetAtPath(SplashVrPath) as TextureImporter;
            if (vi == null) return "没找到头显启动图 " + SplashVrPath;
            if (vi.textureType != TextureImporterType.Default || vi.mipmapEnabled || vi.textureCompression != TextureImporterCompression.Uncompressed || vi.npotScale != TextureImporterNPOTScale.None)
            { vi.textureType = TextureImporterType.Default; vi.mipmapEnabled = false; vi.textureCompression = TextureImporterCompression.Uncompressed; vi.npotScale = TextureImporterNPOTScale.None; vi.wrapMode = TextureWrapMode.Clamp; vi.sRGBTexture = true; vi.SaveAndReimport(); }
            var vt = AssetDatabase.LoadAssetAtPath<Texture2D>(SplashVrPath);
            var all = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            var so = new SerializedObject(all[0]); var prop = so.FindProperty("m_VirtualRealitySplashScreen");
            if (prop != null && prop.objectReferenceValue != vt) { prop.objectReferenceValue = vt; so.ApplyModifiedPropertiesWithoutUndo(); }
            AssetDatabase.SaveAssets();
            return $"片头：logo={PlayerSettings.SplashScreen.logos.Length} unityLogo={PlayerSettings.SplashScreen.showUnityLogo} vr={(prop != null ? prop.objectReferenceValue?.name : "无此属性")}";
        }

        /// 应用图标：用游戏里自己的城实拍（不用生成图，和游戏画面一致）：第 4 关自动打 25 秒，从路口斜前上方俯拍，
        /// 背景是标题同款柠檬黄，四周留安全边距（系统会裁圆角）。编辑器里直接执行（不用进播放模式）。
        public static string MakeIcon()
        {
            CCMenuShot.Setup(true);
            var flow = UnityEngine.Object.FindAnyObjectByType<CCFlow>(); var g = flow.game; g.autoBot = true;
            flow.StartLevel(4);
            float step = 1 / 60f; var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
            for (float t = 0; t < 25; t += step) { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); }
            foreach (var h in UnityEngine.Object.FindObjectsByType<CCHud>(FindObjectsSortMode.None)) h.Clear();   // 图标里不要计分
            var center = g.tableTop.TransformPoint(new Vector3(0, CityBuilder.Y0 + 0.02f, 0));
            var cam = new GameObject("IconCam").AddComponent<Camera>();
            cam.transform.position = center + new Vector3(0.0f, 0.36f, -0.42f);
            cam.transform.LookAt(center);
            cam.fieldOfView = 30f; cam.nearClipPlane = 0.02f; cam.farClipPlane = 3f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0.86f, 0.18f);
            var urp = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;
            const int S = 1024;
            var rt = new RenderTexture(S, S, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(S, S, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, S, S), 0, 0); tex.Apply();
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(cam.gameObject); rt.Release();
            var full = Path.Combine(Path.GetDirectoryName(Application.dataPath), IconPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllBytes(full, tex.EncodeToPNG());
            flow.ToTitle();
            AssetDatabase.Refresh();
            return full;
        }

        [MenuItem("街口指挥家/打包 APK")]
        public static void BuildApkMenu() => Debug.Log(BuildApk());

        public static void BuildApkLater() => EditorApplication.delayCall += () =>
        {
            string msg; try { msg = BuildApk(); } catch (Exception e) { msg = "Failed 异常 " + e.Message; }
            File.AppendAllText(ResultFile, DateTime.Now.ToString("HH:mm:ss ") + msg + "\n");
        };

        /// 导出 Android Gradle 工程（Vibe Lab 投稿用：打包机只认导出工程）。和 BuildApk 同一套设置，只是不出 APK、导出到 dir；不导出调试符号。
        /// 之后用 AndroidExportFix/_tools5 的 finish5.sh → vibelab_apply.sh → push5.sh 整理成官方格式并推送。
        /// cs.py 'CCBuild.ExportAndroidLater("/绝对路径/block-conductor-android");'（下一帧开始，结果追加到 /tmp/crossingchief_build.txt）
        public static void ExportAndroidLater(string dir) => EditorApplication.delayCall += () =>
        {
            string msg; try { msg = ExportAndroid(dir); } catch (Exception e) { msg = "Failed 异常 " + e; }
            File.AppendAllText(ResultFile, DateTime.Now.ToString("HH:mm:ss ") + "[导出] " + msg + "\n");
        };
        public static string ExportAndroid(string dir)
        {
            if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any()) return "Failed 导出目录不是空的：" + dir;
            bool oldExport = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            var oldSym = UnityEditor.Android.UserBuildSettings.DebugSymbols.level;
            try
            {
                EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
                UnityEditor.Android.UserBuildSettings.DebugSymbols.level = Unity.Android.Types.DebugSymbolLevel.None;
                exportDir = dir;
                return BuildApk();
            }
            finally
            {
                exportDir = null;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = oldExport;
                UnityEditor.Android.UserBuildSettings.DebugSymbols.level = oldSym;
            }
        }
        static string exportDir;

        public static string BuildApk()
        {
            if (EditorApplication.isPlaying) return "Failed 先退出运行模式";
            AssetDatabase.Refresh();
            ApplyIcon(); var splash = ApplySplash(); Debug.Log(CCFontBake.Run());   // 字体预烘：头显上不现场生成字形（11-27 掉帧巡检）
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android)) return "Failed 切换 Android 平台失败";
                return "Switched 已切到 Android，等编译完成后再执行一次打包";
            }
            var prep = Prepare();
            PlayerSettings.productName = ProductNameZh;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AppId);
            PlayerSettings.bundleVersion = "0.3." + DateTime.Now.ToString("MMdd");
            PlayerSettings.Android.bundleVersionCode = int.Parse(DateTime.Now.ToString("MMddHH"));
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "../Builds"));
            var path = exportDir ?? Path.GetFullPath(Path.Combine(Application.dataPath, $"../Builds/BlockConductor_{DateTime.Now:MMdd_HHmm}.apk"));
            var rep = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = path, target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, options = BuildOptions.None });
            var s = rep.summary;
            if (exportDir != null) return $"{s.result} 用时 {s.totalTime.TotalMinutes:0.0} 分钟 导出工程 错误 {s.totalErrors} 版本 {PlayerSettings.bundleVersion} / {PlayerSettings.Android.bundleVersionCode} → {path}\n准备：{prep}\n{splash}";
            return $"{s.result} 用时 {s.totalTime.TotalMinutes:0.0} 分钟 APK {(File.Exists(path) ? new FileInfo(path).Length / 1048576f : 0):0.0} MB 错误 {s.totalErrors} → {path}\n准备：{prep}\n{splash}";
        }
    }
}
