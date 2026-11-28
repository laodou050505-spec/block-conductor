// 生成可以直接按“播放”玩的桌面版场景（编辑器调试用，头显版之后接 PICO 手势）：
//   主光 + 柔光棚反射 + 木桌 + 桌面原点（CCGame，第 1 关）+ 玩家视角相机（桌前 0.55 m、眼高 1.55 m）
// 操作：左键按住 = 手掌按在路上挡车；右键点红绿灯 = 捏一下换向；中键按住车 = 拎起，松开放下；
//       数字键 1–9、0、-、= 选第 1–12 关；空格 = 自动打；R = 重开
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCGameScene
    {
        public const string Path_ = "Assets/_CrossingChief/Scenes/Game_Desktop.unity";

        [MenuItem("街口指挥家/生成桌面试玩场景")]
        public static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<UnityEngine.Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.93f, 0.84f); sun.intensity = 1.75f;   // 11-26 提亮 sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50, -30, 0);
            CCEnvironment.Apply();
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube); table.name = "Table";
            table.transform.localScale = new Vector3(1.6f, 0.04f, 1.0f); table.transform.position = new Vector3(0, CCCityPreview.TableH - 0.02f, 0.05f);
            var tm = AssetDatabase.LoadAssetAtPath<Material>("Assets/_CrossingChief/Art/Materials/ShowroomTable.mat");
            if (tm != null) table.GetComponent<Renderer>().sharedMaterial = tm;
            var top = new GameObject("TableTop"); top.transform.position = new Vector3(0, CCCityPreview.TableH, 0);
            var g = top.AddComponent<CCGame>();
            g.kit = AssetDatabase.LoadAssetAtPath<CityKit>(CCCityImport.KitPath); g.levelId = 1; g.tableTop = top.transform;
            g.autoStart = false;
            var flow = top.AddComponent<CCFlow>(); flow.game = g; flow.kit = g.kit; g.flow = flow;
            var cam = new GameObject("Main Camera").AddComponent<Camera>(); cam.tag = "MainCamera";
            cam.nearClipPlane = 0.02f; cam.farClipPlane = 30; cam.fieldOfView = 55;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.42f, 0.38f, 0.36f);
            cam.transform.position = new Vector3(0, 1.55f, -0.55f); cam.transform.LookAt(new Vector3(0, CCCityPreview.TableH, 0.02f));
            cam.gameObject.AddComponent<AudioListener>();
            flow.eye = cam.transform;
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Assets/_CrossingChief/Scenes"));
            EditorSceneManager.SaveScene(scene, Path_);
            return "桌面试玩场景：" + Path_;
        }
    }
}
