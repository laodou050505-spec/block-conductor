using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace CrossingChief
{
    /// <summary>
    /// MR 启动（从《筑天》MRRig 移植（照 WarTable/MRRig、《梦境玩具战》MRBootstrap））：头显上开启 PICO 视频透视（相机清屏为全透明，真实房间就是背景），追踪原点设为地面。
    /// 应用从后台恢复时 PICO 会关掉透视，需要重新打开。编辑器里不做任何事。
    /// </summary>
    public class CCMRRig : MonoBehaviour
    {
        public Camera cam;
        float retry;
        bool floorSet;

        void Start() => Apply();
        void OnApplicationPause(bool paused) { if (!paused) Apply(); }

        /// <summary>追踪原点已经设成地面（y = 0 是真实地板）。桌子方案（CCTableRig）按地面高度搭虚拟工作台要用。</summary>
        public static bool FloorSet { get; private set; }
        /// <summary>视频透视开着（看得到真实房间）。本游戏始终开着；保留开关只为调试（关掉 = 不透明黑底）。</summary>
        public bool Passthrough { get; private set; } = true;
        public void SetPassthrough(bool on) { if (Passthrough == on) return; Passthrough = on; Apply(); }

        void Apply()
        {
            if (Application.isEditor || !XRSettings.isDeviceActive) return;
            ByteDance.PICO.XR.PXR_Manager.EnableVideoSeeThrough = Passthrough;
            if (!cam) return;
            if (Passthrough) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0); }
            else { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; }   // 关透视（调试）：不透明黑底
        }

        void Update()
        {
            if (floorSet || !XRSettings.isDeviceActive) return;
            retry -= Time.unscaledDeltaTime;
            if (retry > 0) return;
            retry = 1f;
            var subs = new List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(subs);
            foreach (var s in subs)
                if ((s.GetSupportedTrackingOriginModes() & TrackingOriginModeFlags.Floor) != 0)
                    floorSet |= s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            FloorSet = floorSet;
        }
    }
}
