// 涂鸦字弹出（BONK! / 该放行了！ / 绿波！ …）：凡事有过程——
//   喷出来（0.25 s，喷漆显现 + 从 0.6 放大到 1.12 再弹回 1）→ 停留（轻微上下晃）→ 往上飘并淡出（0.35 s）
// 永远面朝玩家（只绕竖直轴转，不会躺平）。
using UnityEngine;

namespace CrossingChief
{
    public class GraffitiPop : MonoBehaviour
    {
        public float hold = 1.0f, size = 0.12f;      // 宽度（米）
        float age; Material mat; Vector3 basePos; Transform eye;
        float aspect = 2;

        public static GraffitiPop Spawn(Transform parent, Texture2D tex, Vector3 worldPos, float width, float hold, Shader sticker, Transform eye)
        {
            if (tex == null) return null;
            var q = Util.Prim(PrimitiveType.Quad);
            q.name = "Pop_" + tex.name; q.transform.SetParent(parent, true); q.transform.position = worldPos;
            var p = q.AddComponent<GraffitiPop>();
            p.mat = new Material(sticker); p.mat.SetTexture("_BaseMap", tex); p.mat.renderQueue = 3150; p.mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);   // 提示字不被前面的楼 / 车挡住
            q.GetComponent<MeshRenderer>().sharedMaterial = p.mat;
            q.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            p.aspect = (float)tex.width / tex.height; p.size = width; p.hold = hold; p.basePos = worldPos; p.eye = eye;
            p.Apply();
            return p;
        }

        void Update() { if (Application.isPlaying) Tick(Time.deltaTime); }

        public void Tick(float dt)
        {
            age += dt; Apply();
            if (age > 0.25f + hold + 0.35f) Util.Kill(gameObject);
        }

        void Apply()
        {
            float inT = Mathf.Clamp01(age / 0.25f), outT = Mathf.Clamp01((age - 0.25f - hold) / 0.35f);
            float s = inT < 1 ? Mathf.Lerp(0.6f, 1.12f, inT) : Mathf.Lerp(1.12f, 1f, Mathf.Clamp01((age - 0.25f) / 0.15f));
            transform.localScale = new Vector3(size, size / aspect, 1) * s;
            transform.position = basePos + Vector3.up * (outT * 0.04f + Mathf.Sin(age * 5) * 0.002f);
            if (eye)
            {
                var d = transform.position - eye.position; d.y = 0;
                if (d.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            mat.SetFloat("_Reveal", inT);
            mat.SetFloat("_Alpha", 1 - outT);
        }
    }
}
