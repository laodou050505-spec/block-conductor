// 头显输入：PICO 手部追踪 + 眼动。从《筑天》Skywright/HandInput 移植（那边照 WarTable/MRInput，真机验证过：坐标系翻转、捏合滞回、
// 系统捏合标记、握拳 / 自然蜷指不算捏、冻住的旧数据当丢失、长时间不动的捏当已松手）。
// 本游戏另外要：掌心朝向（手掌平按在路上 = 挡车）。编辑器里没有头显：玩法走 MouseHands，这里不读。
using ByteDance.PICO.XR;
using UnityEngine;
using UnityEngine.XR;

namespace CrossingChief
{
    /// <summary>松手的原因：真张开手指 / 捏太久没动（防粘连）/ 手跟丢</summary>
    public enum CCReleaseKind { None, Open, Stale, Lost }

    public struct CCHand
    {
        public bool tracked;
        public bool pinch;
        public Vector3 pinchPoint;     // 拇指尖和食指尖的中点（平滑后）
        public Quaternion rot;         // 手的朝向（掌心关节，平滑后）；直接抓取只用相对变化，轴向约定不重要
        public Vector3 palm;
        public float tipGap;           // 拇指尖到食指尖（米）
        public float lostFor;          // 跟丢了多久（秒），跟着时为 0
        public Vector3 palmNormal;     // 掌心法线（朝下 = 手掌按着桌面）
        public float extend;           // 四指伸直程度 0–1（平掌 ≈ 1，握拳 ≈ 0）
        public Vector3[] joints;       // 26 个关节的世界坐标（OpenXR 顺序），手的剪影 HandGhost 用
    }

    public class CCHandInput : MonoBehaviour
    {
        public static CCHandInput Instance { get; private set; }
        public Camera cam;
        /// <summary>XR 原点（追踪空间 → 世界）</summary>
        public Transform origin;

        public readonly CCHand[] hands = new CCHand[2];
        public readonly bool[] pinchDown = new bool[2];
        public readonly CCReleaseKind[] released = new CCReleaseKind[2];
        public bool EyeTracked { get; private set; }
        public Ray Gaze { get; private set; }
        public Vector3 Head => cam ? cam.transform.position : Vector3.up * 1.6f;
        public string Diag { get; private set; } = "";

        // ── 编辑器假手（SimHands 写入）。头显上（安卓包）永远不用。
        public static bool Sim => !CCMRRig.IsHeadset;   // 11-28：按“是不是安卓包”判断，不看某一帧 XR 起没起来（《摘星》11-26 真机：开机头几帧 XR 未就绪 → 被判成电脑 → 头显里什么都点不了）
        public static readonly CCHand[] SimHand = new CCHand[2];
        public static bool SimEye; public static Ray SimGaze;          // 编辑器假眼动（手势自测用）：SimEye = true 时用 SimGaze 当注视射线

        // 阈值（真机在 WarTable / Skywright 验证过的默认值）
        static class T { public const float pinchOn = 0.040f, pinchOff = 0.055f, staleAfter = 6f, lostGrace = 0.2f, handSmoothing = 0.03f; }
        readonly bool[] rawPinch = new bool[2], stale = new bool[2];
        readonly float[] pinchT0 = new float[2], anchorT = new float[2], lostT = { -9f, -9f };
        readonly Vector3[] anchorP = new Vector3[2];
        readonly CCHand[] last = new CCHand[2];
        readonly Vector3[] freezeSig = new Vector3[2]; readonly float[] frozenFor = new float[2];
        const float FrozenAfter = 0.3f;
        HandJointLocations locs = new() { jointLocations = new HandJointLocation[(int)HandJoint.JointMax] };
        HandAimState aim;
        EyeTrackingData eye = new() { eyeDatas = new PerEyeData[(int)PerEyeUsage.EyeCount] };
        bool eyeStarted; float eyeRetry; float lastEyeOkT = -9f; Vector3 lastEyeDir = Vector3.forward;
        Vector3 gazeDir;

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }
        void OnDisable()
        {
            if (eyeStarted) { var stop = new EyeTrackingStopInfo(); PXR_MotionTracking.StopEyeTracking(ref stop); eyeStarted = false; }
        }

        Vector3 World(Vector3 p) => origin ? origin.TransformPoint(p) : p;
        Quaternion WorldRot(Quaternion q) => origin ? origin.rotation * q : q;

        void Update() => Tick();

        /// 推进一帧（Update 调用；编辑器自测不进播放模式时直接调）
        public void Tick()
        {
            for (int s = 0; s < 2; s++) { pinchDown[s] = false; released[s] = CCReleaseKind.None; }
            if (Sim) { SimUpdate(); return; }
            bool handsOn = PXR_HandTracking.GetActiveInputDevice() == ActiveInputDevice.HandTrackingActive;
            for (int s = 0; s < 2; s++)
            {
                bool was = hands[s].pinch;
                if (handsOn && ReadHand(s == 0 ? HandType.HandLeft : HandType.HandRight, s, out var h))
                {
                    lostT[s] = Time.time;
                    h = Smooth(last[s], h);
                    hands[s] = last[s] = h;
                    if (was && !h.pinch) released[s] = stale[s] ? CCReleaseKind.Stale : CCReleaseKind.Open;
                }
                else
                {
                    float lost = Time.time - lostT[s];
                    var keep = last[s]; keep.lostFor = lost;
                    if (lost < T.lostGrace) hands[s] = keep;       // 丢一两帧：保持上一帧（不松开捏合）
                    else
                    {
                        keep.tracked = false; keep.pinch = false; hands[s] = keep; rawPinch[s] = false;
                        if (was) released[s] = CCReleaseKind.Lost;
                    }
                }
                if (!was && hands[s].pinch) pinchDown[s] = true;
            }
            ReadGaze();
            Diag = $"L={(hands[0].tracked ? (hands[0].pinch ? "捏" : "开") : "丢")} {hands[0].tipGap * 100:0.0}cm  R={(hands[1].tracked ? (hands[1].pinch ? "捏" : "开") : "丢")} {hands[1].tipGap * 100:0.0}cm  eye={EyeTracked}";
        }

        CCHand Smooth(CCHand prev, CCHand h)
        {
            if (!prev.tracked) return h;
            float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.001f, T.handSmoothing));
            h.pinchPoint = Vector3.Lerp(prev.pinchPoint, h.pinchPoint, k);
            h.rot = Quaternion.Slerp(prev.rot, h.rot, k);
            h.palm = Vector3.Lerp(prev.palm, h.palm, k);
            h.palmNormal = Vector3.Slerp(prev.palmNormal, h.palmNormal, k);
            if (prev.joints != null && h.joints != null && prev.joints.Length == h.joints.Length)
                for (int i = 0; i < h.joints.Length; i++) h.joints[i] = Vector3.Lerp(prev.joints[i], h.joints[i], k);
            return h;
        }

        void SimUpdate()
        {
            for (int s = 0; s < 2; s++)
            {
                bool was = hands[s].pinch;
                var h = SimHand[s];
                if (!h.tracked) { h.lostFor = hands[s].tracked ? 0.001f : hands[s].lostFor + Time.deltaTime; }
                if (h.rot == default) h.rot = Quaternion.identity;
                hands[s] = h;
                if (!was && h.pinch) pinchDown[s] = true;
                if (was && !h.pinch) released[s] = h.tracked ? CCReleaseKind.Open : CCReleaseKind.Lost;
            }
            EyeTracked = SimEye;
            if (SimEye) Gaze = SimGaze;
            else if (cam) Gaze = new Ray(cam.transform.position, cam.transform.forward);
        }

        readonly Vector3[] tipsTmp = new Vector3[4], proxTmp = new Vector3[4];
        readonly Vector3[][] jointBuf = new Vector3[4][]; readonly bool[] jointFlip = new bool[2];
        bool ReadHand(HandType type, int side, out CCHand h)
        {
            h = default;
            if (!PXR_HandTracking.GetJointLocations(type, ref locs) || locs.isActive == 0 || locs.jointLocations == null) return false;
            const ulong need = (ulong)HandLocationStatus.PositionValid;
            bool Ok(HandJoint j) => ((ulong)locs.jointLocations[(int)j].locationStatus & need) != 0;
            if (!(Ok(HandJoint.JointWrist) && Ok(HandJoint.JointThumbTip) && Ok(HandJoint.JointIndexTip))) return false;
            Vector3 P(HandJoint j) => World(locs.jointLocations[(int)j].pose.Position.ToVector3());
            var wrist = P(HandJoint.JointWrist); var thumb = P(HandJoint.JointThumbTip);
            var tips = tipsTmp; tips[0] = P(HandJoint.JointIndexTip); tips[1] = P(HandJoint.JointMiddleTip); tips[2] = P(HandJoint.JointRingTip); tips[3] = P(HandJoint.JointLittleTip);
            var prox = proxTmp; prox[0] = P(HandJoint.JointIndexProximal); prox[1] = P(HandJoint.JointMiddleProximal); prox[2] = P(HandJoint.JointRingProximal); prox[3] = P(HandJoint.JointLittleProximal);
            // 冻住的旧数据（手离开视野后系统还在报最后一帧）：腕 + 拇指尖 + 食指尖连续 0.3 秒纹丝不动 → 当丢失
            var sig = wrist + thumb * 2f + tips[0] * 3f;
            if ((sig - freezeSig[side]).sqrMagnitude < 1e-10f) frozenFor[side] += Time.unscaledDeltaTime; else { frozenFor[side] = 0f; freezeSig[side] = sig; }
            if (frozenFor[side] > FrozenAfter) return false;
            var pj = locs.jointLocations[(int)HandJoint.JointPalm].pose;
            var q = WorldRot(new Quaternion(pj.Orientation.x, pj.Orientation.y, -pj.Orientation.z, -pj.Orientation.w));
            float d = Vector3.Distance(thumb, tips[0]);
            bool sys = PXR_HandTracking.GetAimState(type, ref aim) && ((ulong)aim.aimStatus & (ulong)HandAimStatus.AimIndexPinching) != 0;
            // 真正的捏是“OK 手势”：中指 / 无名指 / 小指至少一根没握死；握拳和自然蜷着的手不算捏（已捏住后不再要求）
            int others = 0; for (int i = 1; i < 4; i++) if (Vector3.Distance(tips[i], wrist) / Mathf.Max(1e-3f, Vector3.Distance(prox[i], wrist)) > 1.3f) others++;
            bool was = rawPinch[side];
            var pp = (thumb + tips[0]) * 0.5f;
            if (stale[side])
            {
                // 防粘连触发后：要等手指真张开一次才能再捏
                rawPinch[side] = false;
                if (d > T.pinchOff) stale[side] = false;
            }
            else
            {
                bool start = d < T.pinchOn && others >= 1;
                rawPinch[side] = (sys && d < T.pinchOff) || (was ? d < T.pinchOff : start);
                // 防粘连：捏着超过 staleAfter 秒、最近 1.5 秒手几乎没动 → 当已松手
                if (rawPinch[side] && !was) { pinchT0[side] = Time.time; anchorP[side] = pp; anchorT[side] = Time.time; }
                if (rawPinch[side])
                {
                    if ((pp - anchorP[side]).sqrMagnitude > 0.025f * 0.025f) { anchorP[side] = pp; anchorT[side] = Time.time; }
                    if (Time.time - pinchT0[side] > T.staleAfter && Time.time - anchorT[side] > 1.5f) { rawPinch[side] = false; stale[side] = true; }
                }
            }
            bool pinchNow = rawPinch[side];
            // 掌心法线（照《翠宝出框》TBInput）：食指根、小指根和手腕张成的面；左右手方向相反
            var nrm = Vector3.Cross(prox[0] - wrist, prox[3] - wrist).normalized;
            if (type == HandType.HandRight) nrm = -nrm;
            float ext = 0; for (int i = 0; i < 4; i++) ext += Mathf.InverseLerp(1.15f, 1.7f, Vector3.Distance(tips[i], wrist) / Mathf.Max(1e-3f, Vector3.Distance(prox[i], wrist)));
            h = new CCHand
            {
                tracked = true, pinch = pinchNow, pinchPoint = pp, rot = q,
                palm = (wrist + prox[0] + prox[1] + prox[3]) * 0.25f, tipGap = d, palmNormal = nrm, extend = ext / 4,
            };
            // 两块数组轮流用（平滑要读上一帧的）：不每帧 new（11-27 掉帧巡检）
            jointFlip[side] = !jointFlip[side];
            var jb = jointBuf[side * 2 + (jointFlip[side] ? 1 : 0)] ??= new Vector3[(int)HandJoint.JointMax];
            h.joints = jb;
            for (int i = 0; i < h.joints.Length; i++) h.joints[i] = P((HandJoint)i);
            return true;
        }

        void ReadGaze()
        {
            var t = cam ? cam.transform : transform;
            EyeTracked = false;
            // 第一次启动时系统会弹授权框，授权前取数失败 → 反复重试，不能失败一次就整局退回头部朝向（规范 3.3）
            if (!eyeStarted && (eyeRetry -= Time.unscaledDeltaTime) <= 0f)
            {
                eyeRetry = 2f;
                var start = new EyeTrackingStartInfo { needCalibration = 0, mode = EyeTrackingMode.PXR_ETM_BOTH };
                eyeStarted = PXR_MotionTracking.StartEyeTracking(ref start) == 0;
            }
            Ray target = new(t.position, t.forward);
            if (eyeStarted)
            {
                // 11-28 照《摘星》同事真机修正：① 每次取数前给每只眼的数据结构设版本号（不设的话取数可能直接失败，悄悄退回头部朝向）；
                // ② 视线起点用相机中心（和 PICO 官方 PXR_EyeGazeCursorDriver 一致，消除眼位视差）；③ 偏离头朝向超过 50° 的异常帧丢掉；
                // ④ 眨眼 / 一两帧没数据时，0.22 秒内沿用上一次的视线，不跳回头部朝向
                for (int i = 0; i < eye.eyeDatas.Length; i++) eye.eyeDatas[i].SetVersion(PXR_MotionTracking.PXR_EYE_TRACKING_API_VERSION);
                var info = new EyeTrackingDataGetInfo { displayTime = 0, flags = EyeTrackingDataGetFlags.PXR_EYE_POSITION | EyeTrackingDataGetFlags.PXR_EYE_ORIENTATION };
                if (PXR_MotionTracking.GetEyeTrackingData(ref info, ref eye) == 0 && eye.eyeDatas != null)
                {
                    var cmb = eye.eyeDatas[(int)PerEyeUsage.Combined];
                    if (cmb.isPoseValid != 0 && !(cmb.isOpennessValid != 0 && cmb.openness < 0.22f))
                    {
                        var q = new Quaternion(cmb.pose.orientation.x, cmb.pose.orientation.y, -cmb.pose.orientation.z, -cmb.pose.orientation.w);
                        var dir = (WorldRot(q) * Vector3.forward).normalized;
                        if (dir.sqrMagnitude > 0.5f && Vector3.Angle(dir, t.forward) <= 50f)
                        {
                            target = new Ray(t.position, dir);
                            EyeTracked = true; lastEyeOkT = Time.unscaledTime; lastEyeDir = dir;
                        }
                    }
                }
                if (!EyeTracked && Time.unscaledTime - lastEyeOkT < 0.22f) { target = new Ray(t.position, lastEyeDir); EyeTracked = true; }
            }
            float k = 1f - Mathf.Exp(-Time.deltaTime / 0.035f);
            gazeDir = gazeDir == Vector3.zero ? target.direction : Vector3.Slerp(gazeDir, target.direction, k);
            Gaze = new Ray(target.origin, gazeDir.normalized);
        }
    }
}
