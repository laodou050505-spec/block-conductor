// 城市预览：搭一张木桌，按某一关的路网建城市，从玩家站位（桌前 0.5 m、眼高 1.6 m）截图自查。
// cs.py 'result.Log(CCCityPreview.Build(1)); result.Log(CCCityPreview.Shot("/tmp/cc_dbg/city.png"));'
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCCityPreview
    {
        const string ScenePath = "Assets/_CrossingChief/Scenes/CityPreview.unity";
        public const float TableH = 0.75f;

        public static string Build(int levelId)
        {
            var kit = AssetDatabase.LoadAssetAtPath<CityKit>(CCCityImport.KitPath);
            if (kit == null) return "没有 CityKit，先运行 CCCityImport.Run()";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<UnityEngine.Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.93f, 0.84f); sun.intensity = 1.75f;   // 11-26 提亮 sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50, -30, 0);
            CCEnvironment.Apply();
            // 木桌（真实桌子的替身）
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube); table.name = "Table";
            table.transform.localScale = new Vector3(1.6f, 0.04f, 1.0f); table.transform.position = new Vector3(0, TableH - 0.02f, 0.05f);
            var tm = AssetDatabase.LoadAssetAtPath<Material>("Assets/_CrossingChief/Art/Materials/ShowroomTable.mat");
            if (tm != null) table.GetComponent<Renderer>().sharedMaterial = tm;
            var lv = Levels.All.Find(l => l.id == levelId) ?? Levels.All[0];
            var net = Net.Build(lv.map);
            var anchor = new GameObject("TableTop").transform; anchor.position = new Vector3(0, TableH, 0);
            var view = CityBuilder.Build(anchor, net, kit, (int)lv.seed);
            var cam = new GameObject("ShotCam").AddComponent<Camera>();
            cam.nearClipPlane = 0.02f; cam.farClipPlane = 30; cam.fieldOfView = 60;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.42f, 0.38f, 0.36f);
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Assets/_CrossingChief/Scenes"));
            EditorSceneManager.SaveScene(scene, ScenePath);
            return $"第 {lv.id} 关城市：楼 {view.transform.Find("Buildings").childCount} 栋，红绿灯 {view.lights.Count}，箭头 {view.arrows.Count}，路灯 {view.globes.Count}，底板 {view.boardW:0.00}×{view.boardD:0.00} m";
        }

        /// 在已搭好的城市上摆一批真实在跑的车：按关卡规则用“正常打法”机器人跑 seconds 秒，取那一刻每辆车的位置和朝向
        public static string PlaceCars(int levelId, float seconds = 25)
        {
            var city = Object.FindAnyObjectByType<CityView>(); if (city == null) return "没有城市";
            var old = city.transform.Find("TestCars"); if (old) Object.DestroyImmediate(old.gameObject);
            var holder = new GameObject("TestCars").transform; holder.SetParent(city.transform, false);
            var lv = Levels.All.Find(l => l.id == levelId) ?? Levels.All[0];
            var sim = new Sim(lv); var mem = new BotMem();
            for (float t = 0; t < seconds; t += 1 / 30f) { Bots.Smart(sim, 1 / 30f, mem); sim.Step(1 / 30f); sim.DrainEvents(); }
            int n = 0;
            foreach (var c in sim.cars)
            {
                if (c.state != "drive") continue;
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>($"{CCVehicleImport.Art}/Prefabs/Car_{c.kind}.prefab"); if (pf == null) continue;
                var q = sim.CarPos(c);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, holder);
                go.transform.localPosition = new Vector3(q.x, CityBuilder.Y0, -q.z);
                go.transform.localRotation = Quaternion.Euler(0, Mathf.Atan2(q.hx, -q.hz) * Mathf.Rad2Deg, 0);
                n++;
            }
            return $"摆了 {n} 辆车（第 {lv.id} 关，跑了 {seconds} 秒）";
        }

        /// 描边颜色 / 宽度（像素）统一设置；a = 0 时用材质自己的值
        public static void Outline(Color c, float px) => Shader.SetGlobalVector("_CC_Outline", new Vector4(c.r, c.g, c.b, px));

        /// 默认 = 玩家站位：桌前 0.55 m、眼高 1.55 m，看向城市中心
        public static string Shot(string path, Vector3? eye = null, Vector3? look = null, int w = 1800, int h = 1000, float fov = 60)
        {
            var e = eye ?? new Vector3(0, 1.55f, -0.55f);
            var l = look ?? new Vector3(0, TableH, 0.02f);
            return CCShowroom.Shot(path, e, l, w, h, fov);
        }
    }
}
