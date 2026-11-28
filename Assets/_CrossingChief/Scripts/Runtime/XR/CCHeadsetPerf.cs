// 头显性能设置（11-27 用户：头显里不能掉帧、卡顿）。照《木垒》HeadsetPerf，只在真机生效，编辑器里只做帧时监测：
//   1) 刷新率固定 72 Hz（每帧预算 13.9 ms）：稳定 72 帧比在 90 / 72 之间来回跳舒服（万圣节真机实测）；
//   2) CPU / GPU 性能档“持续高”（SUSTAINED_HIGH）：不让系统为省电降频；不用 BOOST（短时超频，发热后被强制降频反而突然掉帧）；
//   3) 注视点渲染关（眼动 / 固定都关）：万圣节真机反馈高清区和降分辨率区的交界看着晕；
//   4) 眼睛缓冲渲染比例 1.0；
//   5) 帧时监测：真机日志每 5 秒一行（平均 / 最差帧时、超预算帧数），adb logcat 看“[街口指挥家][帧]”；
//      连续约 3 秒大部分帧超预算 → 自动降一档（关掉实时阴影、结局烟花变稀），只降不升。
//      （原来照《木垒》缩阴影距离，可本游戏整座城都在玩家 1.5 m 以内，缩到 2.2 m 等于没降）
using UnityEngine;
using UnityEngine.XR;
#if UNITY_ANDROID && !UNITY_EDITOR
using ByteDance.PICO.XR;
#endif

namespace CrossingChief
{
    public class CCHeadsetPerf : MonoBehaviour
    {
        public const float RefreshRate = 72f;
        const float Budget = 1f / RefreshRate;
        /// 开销档：0 = 正常；1 = 已降一档
        public static int Tier { get; private set; }

        float logT, worst, sum; int frames, over, overRun;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Tier = 0;
            var go = new GameObject("CCHeadsetPerf");
            DontDestroyOnLoad(go);
            go.AddComponent<CCHeadsetPerf>();
        }

        void Start() => Apply();
        void OnApplicationPause(bool paused) { if (!paused) Apply(); }   // 从后台回来系统可能把性能档复位

        void Apply()
        {
            // 只在真机上改：编辑器播放模式里改画质设置会被写回 ProjectSettings/QualitySettings.asset（11-28 查出 vSyncCount 被改成 0）
            if (Application.isEditor) return;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = (int)RefreshRate;
#if UNITY_ANDROID && !UNITY_EDITOR
            XRSettings.eyeTextureResolutionScale = 1f;
            int rr = PXR_Plugin.System.UPxr_SetSystemDisplayFrequency(RefreshRate);
            int cpu = PXR_System.SetPerformanceLevels(PxrPerfSettings.CPU, PxrSettingsLevel.SUSTAINED_HIGH);
            int gpu = PXR_System.SetPerformanceLevels(PxrPerfSettings.GPU, PxrSettingsLevel.SUSTAINED_HIGH);
            bool etfr = PXR_FoveationRendering.SetFoveationLevel(FoveationLevel.None, true);
            bool ffr = PXR_FoveationRendering.SetFoveationLevel(FoveationLevel.None, false);
            Debug.Log($"[街口指挥家][性能] 刷新率 {RefreshRate}(r={rr}) CPU/GPU 持续高({cpu}/{gpu}) 注视点渲染关(etfr={etfr},ffr={ffr}) 渲染比例 1.0");
#endif
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > 0.5f) return;   // 切后台 / 断点回来的那一帧不算
            frames++; sum += dt; worst = Mathf.Max(worst, dt);
            bool late = dt > Budget * 1.25f;     // 超过 17.4 ms = 真机上丢一帧
            if (late) over++;
            overRun = late ? overRun + 1 : Mathf.Max(0, overRun - 2);
            if (overRun > 3 * RefreshRate && Tier == 0 && XRSettings.isDeviceActive) Degrade();
            if (CCPrewarm.Running && dt > CCPrewarm.Worst) CCPrewarm.Worst = dt;
            if ((logT += dt) >= 5f)
            {
                if (XRSettings.isDeviceActive || Debug.isDebugBuild)
                    Debug.Log($"[街口指挥家][帧] 平均 {sum / frames * 1000f:0.0}ms 最差 {worst * 1000f:0.0}ms 超预算 {over}/{frames} 档 {Tier}");
                logT = 0; worst = 0; sum = 0; frames = 0; over = 0;
            }
        }

        static void Degrade()
        {
            Tier = 1;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset urp)
                urp.shadowDistance = 0f;                            // 阴影距离 0 = 不画阴影图（省掉约 300 次投影绘制 + 一整张阴影图）
            Debug.LogWarning("[街口指挥家][性能] 连续超预算 → 降一档：关掉实时阴影、结局烟花变稀");
        }
    }
}
