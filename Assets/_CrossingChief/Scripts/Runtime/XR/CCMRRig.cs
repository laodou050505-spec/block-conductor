using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

namespace CrossingChief
{
    /// <summary>
    /// MR 启动（11-28 照《摘星》同事 11-26 真机验证通过的 MRRig 补齐）：
    /// 1. 头显上开启 PICO 视频透视（相机清屏为全透明，真实房间就是背景），追踪原点设为地面；
    /// 2. 强检并自愈主相机的 6DoF TrackedPoseDriver（InputSystem 绑定 + XRNode.CenterEye 直接同步兜底），防止头显视角锁死
    ///    （头不跟着动的话，菜单摆放、视线射线、伸手判定全都对不上，表现就是“点不了”）；
    /// 3. 透视：XR 还没起来时每帧重试，直到打开为止；应用从后台恢复 / 重新获得焦点时直接通知底层重新打开（PICO 切后台会关透视）。
    /// 编辑器里没有头显：不做透视、停用 TrackedPoseDriver（相机由 CCXRBoot 摆成桌前俯视，鼠标操作）。
    /// </summary>
    public class CCMRRig : MonoBehaviour
    {
        /// <summary>
        /// 是不是在头显上跑。按“是不是安卓包”判断：打出来的包永远算头显；编辑器里只有真连着 XR 设备才算。
        /// 不能看某一帧 XR 起没起来 —— 《摘星》11-26 真机：开机头几帧 XR 还没就绪，被判成“电脑”后一直用假手，头显里什么都点不了。
        /// </summary>
        public static bool IsHeadset => !Application.isEditor || XRSettings.isDeviceActive;

        public Camera cam;
        float retry;
        bool floorSet, applied, fallbackDirectPose;
        float poseCheckTimer;
        UnityEngine.XR.InputDevice centerEyeDev;
        TrackedPoseDriver tpd;

        void Awake() { if (!cam) cam = Camera.main; EnsureHeadTracking(); }
        void OnEnable() { EnsureHeadTracking(); Application.onBeforeRender += OnBeforeRenderFallback; }
        void OnDisable() { Application.onBeforeRender -= OnBeforeRenderFallback; }
        void Start() { EnsureHeadTracking(); Apply(); }
        void OnApplicationPause(bool paused) { if (!paused) { EnsureHeadTracking(); Apply(); } }
        void OnApplicationFocus(bool hasFocus) { if (hasFocus) Apply(); }

        /// <summary>追踪原点已经设成地面（y = 0 是真实地板）。桌子方案（CCTableRig）按地面高度搭虚拟工作台要用。</summary>
        public static bool FloorSet { get; private set; }
        /// <summary>视频透视开着（看得到真实房间）。本游戏始终开着；保留开关只为调试（关掉 = 不透明黑底）。</summary>
        public bool Passthrough { get; private set; } = true;
        public void SetPassthrough(bool on) { if (Passthrough == on) return; Passthrough = on; Apply(); }

        /// <summary>头显上：确保 6DoF TrackedPoseDriver 有完整的中心眼位置 / 旋转 / 追踪状态绑定；编辑器桌面模式下停用。</summary>
        void EnsureHeadTracking()
        {
            if (!cam) cam = Camera.main;
            if (!cam) return;
            bool xr = IsHeadset;
            tpd = cam.GetComponent<TrackedPoseDriver>();
            if (!tpd) { if (!xr) return; tpd = cam.gameObject.AddComponent<TrackedPoseDriver>(); }
            if (tpd.positionInput.action == null || tpd.positionInput.action.bindings.Count == 0)
                tpd.positionInput = new InputActionProperty(new InputAction("Position", InputActionType.Value, "<XRHMD>/centerEyePosition"));
            if (tpd.rotationInput.action == null || tpd.rotationInput.action.bindings.Count == 0)
                tpd.rotationInput = new InputActionProperty(new InputAction("Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation"));
            if (tpd.trackingStateInput.action == null || tpd.trackingStateInput.action.bindings.Count == 0)
                tpd.trackingStateInput = new InputActionProperty(new InputAction("Tracking State", InputActionType.Value, "<XRHMD>/trackingState"));
            tpd.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            tpd.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            tpd.ignoreTrackingState = false;
            tpd.enabled = xr && !fallbackDirectPose;
            if (xr) { tpd.positionInput.action?.Enable(); tpd.rotationInput.action?.Enable(); tpd.trackingStateInput.action?.Enable(); }
        }

        void OnBeforeRenderFallback()
        {
            if (!fallbackDirectPose || !cam || !XRSettings.isDeviceActive) return;
            if (!centerEyeDev.isValid) centerEyeDev = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (!centerEyeDev.isValid) return;
            if (centerEyeDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition, out Vector3 p)) cam.transform.localPosition = p;
            if (centerEyeDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out Quaternion q)) cam.transform.localRotation = q;
        }

        void Apply()
        {
            if (!IsHeadset || !XRSettings.isDeviceActive) return;           // XR 还没起来：Update 里继续重试
            ByteDance.PICO.XR.PXR_Manager.EnableVideoSeeThrough = Passthrough;
            // PXR_Manager.EnableVideoSeeThrough 只在值变化时调用底层；从后台切回时必须直接同步底层，否则透视丢失（《摘星》真机）
            ByteDance.PICO.XR.PXR_Plugin.Boundary.UPxr_SetSeeThroughBackground(Passthrough);
            applied = true;
            if (!cam) return;
            if (Passthrough) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0); }
            else { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; }   // 关透视（调试）：不透明黑底
            Debug.Log($"[街口指挥家][MR] 透视={Passthrough} 头部追踪={(tpd && tpd.enabled)} 位置绑定={tpd?.positionInput.action?.bindings.Count ?? 0} 旋转绑定={tpd?.rotationInput.action?.bindings.Count ?? 0}");
        }

        void Update()
        {
            if (!XRSettings.isDeviceActive) return;
            if (!applied) { EnsureHeadTracking(); Apply(); }

            // 6DoF 自愈：TrackedPoseDriver 没在更新相机（相机一直停在原点）而底层中心眼有有效位姿 → 改成每帧直接同步
            if (!fallbackDirectPose && cam)
            {
                poseCheckTimer += Time.unscaledDeltaTime;
                if (poseCheckTimer >= 0.5f)
                {
                    poseCheckTimer = 0f;
                    bool camAtZero = cam.transform.localPosition.sqrMagnitude < 1e-6f && Quaternion.Angle(cam.transform.localRotation, Quaternion.identity) < 0.05f;
                    if (camAtZero)
                    {
                        if (!centerEyeDev.isValid) centerEyeDev = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
                        if (centerEyeDev.isValid
                            && centerEyeDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition, out Vector3 dp)
                            && centerEyeDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out Quaternion dq)
                            && (dp.sqrMagnitude > 1e-6f || Quaternion.Angle(dq, Quaternion.identity) > 0.05f))
                        {
                            fallbackDirectPose = true;
                            if (tpd) tpd.enabled = false;
                            cam.transform.SetLocalPositionAndRotation(dp, dq);
                            Debug.LogWarning("[街口指挥家][MR] TrackedPoseDriver 没更新相机位姿，改用 XRNode.CenterEye 直接同步");
                        }
                    }
                }
            }
            if (fallbackDirectPose) OnBeforeRenderFallback();

            if (floorSet) return;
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
