// 头显场景（打包用）：XR 装置（相机 + 头部追踪 + PICO 管理器：手势 / 眼动 / 视频透视）+ MR 启动 + 房间扫描 + 头显输入 + 游戏 + 流程。
// 照《筑天》ProjectSetup.BuildScene 的真机验证过的写法。生成后设为构建列表里唯一的场景（原来还指着从模板工程复制来的旧场景）。
// cs.py 'result.Log(CrossingChief.EditorTools.CCXRScene.Build());'
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCXRScene
    {
        public const string ScenePath = "Assets/_CrossingChief/Scenes/Game_XR.unity";

        [MenuItem("街口指挥家/生成头显场景（打包用）")]
        public static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            var kit = AssetDatabase.LoadAssetAtPath<CityKit>(CCCityImport.KitPath);
            if (kit == null) return "没有 CityKit";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<UnityEngine.Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.93f, 0.84f); sun.intensity = 1.75f;   // 11-26 提亮 sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50, -30, 0);
            CCEnvironment.Apply();

            // XR 装置
            var origin = new GameObject("XR Origin").transform;
            var camGO = new GameObject("XR Camera"); camGO.transform.SetParent(origin, false);
            camGO.transform.localPosition = new Vector3(0, 1.55f, -0.6f);
            var cam = camGO.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);       // 透明 = 真实房间
            cam.nearClipPlane = 0.02f; cam.farClipPlane = 30f; cam.fieldOfView = 80f;
            camGO.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;                 // 透视下后处理会破坏透明通道
            camGO.AddComponent<AudioListener>();
            camGO.tag = "MainCamera";
            var tpd = camGO.AddComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            tpd.positionInput = new InputActionProperty(new InputAction("HeadPos", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            tpd.rotationInput = new InputActionProperty(new InputAction("HeadRot", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            var pxr = origin.gameObject.AddComponent<ByteDance.PICO.XR.PXR_Manager>();
            pxr.eyeTracking = true;
            var pc = ByteDance.PICO.XR.PXR_ProjectSetting.GetProjectConfig();
            if (pc != null) { pc.handTracking = true; pc.eyeTracking = true; pc.videoSeeThrough = true; EditorUtility.SetDirty(pc); }
            origin.gameObject.AddComponent<CCMRRig>().cam = cam;
            var room = origin.gameObject.AddComponent<CCRoom>(); room.origin = origin;

            // 游戏
            var top = new GameObject("TableTop"); top.transform.position = new Vector3(0, CCCityPreview.TableH, 0);
            var g = top.AddComponent<CCGame>();
            g.kit = kit; g.levelId = 1; g.tableTop = top.transform; g.autoStart = false;
            var flow = top.AddComponent<CCFlow>(); flow.game = g; flow.kit = kit; g.flow = flow; flow.eye = cam.transform;
            var input = new GameObject("HandInput").AddComponent<CCHandInput>(); input.cam = cam; input.origin = origin;
            flow.hands = input;
            var boot = new GameObject("XRBoot").AddComponent<CCXRBoot>();
            boot.game = g; boot.flow = flow; boot.input = input; boot.room = room; boot.cam = cam; boot.tableTop = top.transform;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            return "头显场景：" + ScenePath + "（已设为构建列表里唯一的场景）";
        }
    }
}
