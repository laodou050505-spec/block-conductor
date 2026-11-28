// 反射环境：MR 里没有天空盒可反射，车漆 / 镀铬会反出一片黑。
// 程序生成一张“柔光棚”立方体贴图：天顶亮、地平线暖、地面暗，顶上两块柔光箱（车漆上出好看的高光带），设为全局自定义反射。
// cs.py 'result.Log(CCEnvironment.Apply());'
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CrossingChief.EditorTools
{
    public static class CCEnvironment
    {
        public const string CubePath = "Assets/_CrossingChief/Art/Env/StudioReflect.cubemap";
        /// 视觉层次：x 背景降饱和 0.42，y 背景明暗收拢 0.22 → z 目标亮度 0.55，w 车边缘高光 0.35（运行时 CityFx 用同一组值）
        // 11-25 用户：城市太素 → 降饱和、明暗收拢都减半（车的边缘高光 w 不变）
        public static Vector4 CalmDefault => CrossingChief.CCGame.Calm;

        static Color Sky(Vector3 d)
        {
            // 镀铬好看靠对比：地平线以上亮、以下暗，中间一条硬分界（经典“镀铬地平线”）；顶上柔光箱亮度 > 1（HDR），车漆上才有清楚的高光带
            Color ground = new Color(0.07f, 0.06f, 0.06f), floorNear = new Color(0.28f, 0.22f, 0.19f);
            Color horizon = new Color(1.05f, 0.92f, 0.78f), zenith = new Color(0.92f, 0.95f, 1.0f);
            float y = d.y;
            Color c = y < 0 ? Color.Lerp(floorNear, ground, Mathf.SmoothStep(0, 1, -y * 2.2f))
                            : Color.Lerp(horizon, zenith, Mathf.SmoothStep(0, 1, y * 2.0f));
            c *= y < 0 ? 1 : Mathf.Lerp(1, 0.75f, Mathf.SmoothStep(0.25f, 0.9f, y));        // 天顶比地平线略暗，球面上能看出层次
            c += Color.white * (Softbox(d, new Vector3(0.35f, 0.9f, 0.25f).normalized, new Vector3(1, 0, -0.6f).normalized, 0.55f, 0.16f) * 2.6f);
            c += Color.white * (Softbox(d, new Vector3(-0.6f, 0.65f, -0.45f).normalized, new Vector3(0.4f, 0, 1).normalized, 0.4f, 0.12f) * 1.6f);
            c += Color.white * (Softbox(d, new Vector3(0.1f, 0.35f, -1f).normalized, new Vector3(1, 0, 0), 0.9f, 0.05f) * 1.2f);   // 正前方一条横向灯带
            return c;
        }

        static float Softbox(Vector3 d, Vector3 center, Vector3 along, float halfLen, float halfWid)
        {
            var side = Vector3.Cross(center, along).normalized;
            if (Vector3.Dot(d, center) < 0.2f) return 0;
            var p = d / Vector3.Dot(d, center) - center;           // 投到柔光箱平面上
            float u = Mathf.Abs(Vector3.Dot(p, along)) / halfLen, v = Mathf.Abs(Vector3.Dot(p, side)) / halfWid;
            return (1 - Mathf.SmoothStep(0.8f, 1.0f, u)) * (1 - Mathf.SmoothStep(0.7f, 1.0f, v));
        }

        public static Cubemap Make(int size = 256)
        {
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Assets/_CrossingChief/Art/Env"));
            var cube = new Cubemap(size, TextureFormat.RGBAHalf, true);
            var faces = new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ };
            foreach (var f in faces)
            {
                var px = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size * 2 - 1, v = (y + 0.5f) / size * 2 - 1;
                        Vector3 d = f switch
                        {
                            CubemapFace.PositiveX => new Vector3(1, -v, -u),
                            CubemapFace.NegativeX => new Vector3(-1, -v, u),
                            CubemapFace.PositiveY => new Vector3(u, 1, v),
                            CubemapFace.NegativeY => new Vector3(u, -1, -v),
                            CubemapFace.PositiveZ => new Vector3(u, -v, 1),
                            _ => new Vector3(-u, -v, -1),
                        };
                        var c = Sky(d.normalized); c.a = 1;
                        px[y * size + x] = new Color(Mathf.Min(c.r, 4), Mathf.Min(c.g, 4), Mathf.Min(c.b, 4), 1);
                    }
                cube.SetPixels(px, f);
            }
            cube.Apply(true);
            var old = AssetDatabase.LoadAssetAtPath<Cubemap>(CubePath);
            if (old != null) AssetDatabase.DeleteAsset(CubePath);
            AssetDatabase.CreateAsset(cube, CubePath);
            return cube;
        }

        /// 当前场景：自定义反射 = 柔光棚；环境光三色（和柔光棚同色调）
        public static string Apply()
        {
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(CubePath) ?? Make();
            Shader.SetGlobalVector("_CC_Calm", CalmDefault);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube;
            RenderSettings.reflectionIntensity = 1f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.8f, 0.8f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.66f, 0.58f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.24f, 0.22f);
            foreach (var p in Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None)) Object.DestroyImmediate(p.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            return "反射环境：柔光棚 " + CubePath;
        }
    }
}
