// 看车场景：7 种车摆一排放在桌面上，暖色主光 + 软阴影；Shot() 用相机离屏渲染成 PNG（MSAA 8x），供自查。
// cs.py 'result.Log(CCShowroom.Build());'   cs.py 'result.Log(CCShowroom.Shot("/tmp/cc_dbg/u_all.png", new Vector3(0,0.25,-0.3), new Vector3(0,0,0)));'
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CrossingChief.EditorTools
{
    public static class CCShowroom
    {
        const string ScenePath = "Assets/_CrossingChief/Scenes/CarShowroom.unity";

        [MenuItem("街口指挥家/看车场景")]
        public static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Assets/_CrossingChief/Scenes"));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // 主光：暖白、斜上方、软阴影
            var sun = new GameObject("Sun").AddComponent<UnityEngine.Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.95f, 0.88f); sun.intensity = 1.6f; sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.02f; sun.shadowNormalBias = 0.2f;
            sun.transform.rotation = Quaternion.Euler(52, -35, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.78f, 0.82f, 0.9f); RenderSettings.ambientEquatorColor = new Color(0.62f, 0.58f, 0.55f); RenderSettings.ambientGroundColor = new Color(0.3f, 0.26f, 0.24f);
            // 桌面
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube); table.name = "Table";
            table.transform.localScale = new Vector3(1.2f, 0.02f, 0.7f); table.transform.position = new Vector3(0, -0.01f, 0);
            var tm = new Material(Shader.Find("CrossingChief/ToyPaint")); tm.SetColor("_BaseColor", new Color(0.55f, 0.42f, 0.32f)); tm.SetFloat("_Smoothness", 0.35f); tm.SetFloat("_ClearCoat", 0); tm.SetFloat("_GrainNormal", 0); tm.SetFloat("_GrainRough", 0);
            AssetDatabase.CreateAsset(tm, "Assets/_CrossingChief/Art/Materials/ShowroomTable.mat");
            table.GetComponent<Renderer>().sharedMaterial = tm;
            // 反射探针：烘焙一次（桌面 + 天空），车漆和镀铬才有东西可反射
            var probe = new GameObject("Reflection").AddComponent<ReflectionProbe>();
            probe.size = new Vector3(3, 2, 3); probe.transform.position = new Vector3(0, 0.3f, 0); probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            int i = 0;
            foreach (var k in CCVehicleImport.Kinds)
            {
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>($"{CCVehicleImport.Art}/Prefabs/Car_{k}.prefab");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf);
                go.transform.position = new Vector3(-0.27f + i * 0.09f, 0, 0);
                go.transform.rotation = Quaternion.Euler(0, 150, 0);
                i++;
            }
            var cam = new GameObject("ShotCam").AddComponent<Camera>();
            cam.nearClipPlane = 0.01f; cam.farClipPlane = 20; cam.fieldOfView = 40;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.36f, 0.33f, 0.31f);
            CCEnvironment.Make(); CCEnvironment.Apply();
            EditorSceneManager.SaveScene(scene, ScenePath);
            return "看车场景已建：" + ScenePath;
        }

        public static string Shot(string path, Vector3 pos, Vector3 look, int w = 1800, int h = 1000, float fov = 40)
        {
            var cam = Object.FindFirstObjectByType<Camera>();
            if (cam == null) return "场景里没有相机";
            foreach (var p in Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None)) p.RenderProbe();
            cam.transform.position = pos; cam.transform.LookAt(look); cam.fieldOfView = fov;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            return "已存 " + path;
        }

        /// 单车特写：只显示这一辆，按方位角（0 = 车头正前方，90 = 车右侧）/ 仰角 / 距离（车长倍数）取景
        public static string Solo(string kind, string path, float azim, float elev, float distMul = 2.2f, int w = 1600, int h = 1000)
        {
            GameObject target = null;
            foreach (var k in CCVehicleImport.Kinds)
            {
                var go = GameObject.Find("Car_" + k); if (go == null) continue;
                go.SetActive(k == kind); if (k == kind) target = go;
            }
            if (target == null) return "没找到 " + kind;
            var rs = target.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            float len = Mathf.Max(b.size.x, b.size.z);
            var dir = target.transform.rotation * (Quaternion.Euler(-elev, azim, 0) * Vector3.forward);
            string res = Shot(path, b.center + dir * len * distMul, b.center, w, h, 30);
            foreach (var k in CCVehicleImport.Kinds) { var go = GameObject.Find("Car_" + k); }
            foreach (var t in Resources.FindObjectsOfTypeAll<Transform>()) if (t.parent == null && t.name.StartsWith("Car_") && t.gameObject.scene.IsValid()) t.gameObject.SetActive(true);
            return res;
        }
    }
}
