// MR 封面：按真实房间照片的机位，把游戏里的城市渲染成带透明通道的 PNG，再由 Tools/cc_cover.py 合成到照片上。
// 封面 = 真实房间照片 + 引擎真实画面（同一座城、同样的车和灯）+ 设计过的涂鸦标题，不是另画一张插画。
// cs.py 'result.Log(CCCover.Shoot(2, "/tmp/cc_dbg/cover_city.png", 42, 1.05f, 0.62f, 2400, 1792));'
using System.IO;
using UnityEditor;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCCover
    {
        /// 渲染城市（透明背景）。pitch = 俯角（度），dist = 相机到城市中心的水平距离（米），lift = 相机高出桌面（米）
        public static string Shoot(int levelId, string path, float pitch = 42, float dist = 1.05f, float lift = 0.62f, int w = 2400, int h = 1792, float fov = 34, float yaw = 0, bool withCars = true, float carSeconds = 26)
        {
            var g = CCPlaytest.Setup(levelId);
            g.autoBot = true;
            if (withCars) for (float t = 0; t < carSeconds; t += 1 / 60f) g.Tick(1 / 60f);
            else g.Tick(1 / 60f);
            Shader.SetGlobalVector("_CC_Outline", Vector4.zero);

            // 关掉桌子和地面（只要城市本身，背景留透明）
            var table = GameObject.Find("Table"); if (table) table.SetActive(false);

            var center = g.city.transform.TransformPoint(new Vector3(0, CityBuilder.Y0, 0));
            var dir = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var eye = center - dir * dist + Vector3.up * lift;

            var camGO = new GameObject("CoverCam");
            var cam = camGO.AddComponent<Camera>();
            cam.nearClipPlane = 0.02f; cam.farClipPlane = 30; cam.fieldOfView = fov;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0);                 // 透明背景
            cam.transform.position = eye;
            cam.transform.LookAt(center + Vector3.up * 0.02f);
            // 新建的相机不一定自带 URP 的相机数据组件，取不到会空引用
            var urp = camGO.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? camGO.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.ARGB32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGO);
            if (table) table.SetActive(true);

            // 顺便把城市在画面里的落地范围写出来（给合成脚本对齐桌面用）
            var rs = g.city.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            return $"已存 {path}（俯角 {pitch}°、距离 {dist} m、城市占地 {b.size.x:0.00}×{b.size.z:0.00} m）";
        }

        /// 按照片反推出的相机渲染（Tools 里 solvePnP 求得：照片桌面四角重投影误差 < 2 px）。
        /// 城市中心放在桌面中线上、离桌前沿 cityFromFront 米；输出三张同尺寸 PNG：
        ///   path            城市本体（透明背景）
        ///   path_shadow.png 阴影系数（白 = 不受影响，暗 = 城市投到桌上的影子；同机位“有城市的白桌面 / 没城市的白桌面”相除）
        /// 返回值里带桌面四角在画面里的投影，用来核对和照片对不对得上。
        public static string ShootMatched(int levelId, string path, float cityFromFront = 0.45f, float carSeconds = 26,
            float sunPitch = 48, float sunYaw = -150, float sunIntensity = 1.45f, float fill = 0.55f,
            float tableW = 1.25f, float calmScale = 1f, float scale = 1f)
        {
            // scale > 1：同一机位按更高分辨率渲（合成时照片放大到同尺寸再裁），城市保持锐利
            int W = Mathf.RoundToInt(2400 * scale), H = Mathf.RoundToInt(1792 * scale);
            float F = 3050 * scale;                                            // 焦距（像素）
            var camFromFront = new Vector3(0.01767f, 0.95041f, -1.70052f);     // 相机相对“桌前沿中点（桌面高度）”
            var fwd = new Vector3(-0.00866f, -0.38134f, 0.92440f);
            var up = new Vector3(0.000198f, 0.92443f, 0.38135f);
            // 反推时假设桌宽 1.25 m；照片本身没有尺度，假设桌子更窄 = 整个相机按比例拉近 = 城市在画面里更大
            float k = tableW / 1.25f; camFromFront *= k;
            float TableW = tableW, TableD = 2.0f * k;

            var g = CCPlaytest.Setup(levelId);
            g.autoBot = true;
            for (float t = 0; t < carSeconds; t += 1 / 60f) g.Tick(1 / 60f);
            Shader.SetGlobalVector("_CC_Outline", Vector4.zero);
            // 游戏里城市降饱和是为了让车更显眼；封面要整座城热闹，按比例减轻
            var calm = CCEnvironment.CalmDefault; Shader.SetGlobalVector("_CC_Calm", new Vector4(calm.x * calmScale, calm.y * calmScale, calm.z, calm.w));
            var table = GameObject.Find("Table"); if (table) table.SetActive(false);

            var center = g.city.transform.TransformPoint(Vector3.zero);       // 桌面高度上的城市中心
            var front = center - Vector3.forward * cityFromFront;
            // 光：照片里窗在桌子后面偏右 → 主光从后上方照向相机、略往左；相机这一侧补一盏不投影的柔光，免得楼正面全黑
            var sun = Object.FindAnyObjectByType<UnityEngine.Light>();
            if (sun) { sun.transform.rotation = Quaternion.Euler(sunPitch, sunYaw, 0); sun.intensity = sunIntensity; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.85f; }
            var fillGO = new GameObject("CoverFill"); var fl = fillGO.AddComponent<UnityEngine.Light>();
            fl.type = LightType.Directional; fl.color = new Color(1f, 0.9f, 0.8f); fl.intensity = fill; fl.shadows = LightShadows.None;
            fillGO.transform.rotation = Quaternion.LookRotation(new Vector3(0.25f, -0.55f, 1f));

            var camGO = new GameObject("CoverCam");
            var cam = camGO.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 30;
            cam.fieldOfView = 2 * Mathf.Atan(H * 0.5f / F) * Mathf.Rad2Deg;
            cam.aspect = (float)W / H;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.transform.position = front + camFromFront;
            cam.transform.rotation = Quaternion.LookRotation(fwd, up);
            var urp = camGO.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? camGO.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;
            float oldShadowDist = QualitySettings.shadowDistance; QualitySettings.shadowDistance = 6;

            // 核对：桌面四角在画面里的位置（像素，左上为原点），应接近照片 (217,1259) (2185,1259) (1718,466) (708,467) × scale
            var sb = new System.Text.StringBuilder();
            var chk = new RenderTexture(W, H, 24); cam.targetTexture = chk;
            foreach (var c in new[] { new Vector3(-TableW / 2, 0, 0), new Vector3(TableW / 2, 0, 0), new Vector3(TableW / 2, 0, TableD), new Vector3(-TableW / 2, 0, TableD) })
            { var sp = cam.WorldToScreenPoint(front + c); sb.Append($"({sp.x:0},{H - sp.y:0}) "); }
            cam.targetTexture = null; Object.DestroyImmediate(chk);

            // 1) 城市本体
            Save(cam, W, H, path);
            // 2) 阴影：白色桌面替身，有城市一遍、没城市一遍
            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane); plane.name = "ShadowCatcher";
            plane.transform.position = new Vector3(center.x, center.y + 0.0005f, center.z + 0.5f); plane.transform.localScale = Vector3.one * 0.6f;
            var pm = new Material(Shader.Find("Universal Render Pipeline/Lit")); pm.color = Color.white; pm.SetFloat("_Smoothness", 0); pm.SetFloat("_EnvironmentReflections", 0);
            plane.GetComponent<Renderer>().sharedMaterial = pm;
            var withCity = Grab(cam, W, H);
            g.city.gameObject.SetActive(false);
            var noCity = Grab(cam, W, H);
            g.city.gameObject.SetActive(true);
            var outp = new Color32[W * H];
            for (int i = 0; i < outp.Length; i++)
            {
                float a = withCity[i].grayscale, b = noCity[i].grayscale;
                byte v = b < 0.02f ? (byte)255 : (byte)Mathf.RoundToInt(Mathf.Clamp01(a / b) * 255);   // 白桌面以外（没东西）不算影子
                outp[i] = new Color32(v, v, v, 255);
            }
            var st = new Texture2D(W, H, TextureFormat.RGBA32, false); st.SetPixels32(outp); st.Apply();
            File.WriteAllBytes(Path.ChangeExtension(path, null) + "_shadow.png", st.EncodeToPNG());
            Object.DestroyImmediate(st); Object.DestroyImmediate(plane); Object.DestroyImmediate(pm);

            QualitySettings.shadowDistance = oldShadowDist;
            Object.DestroyImmediate(camGO); Object.DestroyImmediate(fillGO);
            Shader.SetGlobalVector("_CC_Calm", calm);
            if (table) table.SetActive(true);
            return $"已存 {path} + _shadow；桌角投影 {sb}";
        }

        static Color[] Grab(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.ARGB32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            var px = tex.GetPixels();
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            return px;
        }

        static void Save(Camera cam, int w, int h, string path)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.ARGB32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
    }
}
