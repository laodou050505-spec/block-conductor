using System.Collections.Generic;
using UnityEngine;
#if ENABLE_PICO_XR_SDK
using ByteDance.PICO.XR;
#endif

namespace CrossingChief
{
    /// <summary>（从《翠宝出框》TBRoom 移植）真实的房间：读 PICO 系统“空间扫描”的结果（PXR_MixedReality 场景识别；做法照搬怪兽那个项目里真机验证过的 RoomTable）。
    /// 桌子、沙发、床、椅子、柜子都是一个三维框——取它的顶面当“能站的面”；地板取它的高度。
    /// 玩家从没扫描过房间时（一个锚点都查不到），可以拉起系统的房间扫描（Scan），扫完回来自动重读。
    /// 这里只存锚点的原始数据；要用时再按当时的追踪空间换算成世界坐标。编辑器里什么都读不到（Done = true，Rects 为空）。</summary>
    public class CCRoom : MonoBehaviour
    {
        public struct Rect { public Vector3 center, axisA, axisB; public float halfA, halfB; public string kind; }      // center.y = 面的高度；axisA / axisB = 两根水平轴
        struct Raw { public Vector3 anchorPos, offset, extent; public Quaternion anchorRot; public string kind; }

        public Transform origin;                // 追踪空间（XR Origin）
        readonly List<Raw> raws = new();
        float floorLocalY; bool hasFloor;
        public int Version { get; private set; }
        public bool Done { get; private set; }
        public bool Scanning { get; private set; }
        public bool HasAny => raws.Count > 0 || hasFloor;
        public string Status { get; private set; } = "未开始";
        bool providerOn, loading, again, changed = true;
        // 真机上发现：系统扫描刚结束（或者应用刚启动）时，一部分家具的锚点还没定位好——读的时候它们会失败，或者干脆还没出现在列表里。
        // 原来失败的直接丢掉，于是桌子时有时无，家经常找不到桌子、悬在面前。现在：读不全 / 两次读到的不一样，就隔一会儿重读，直到连着两次一样为止。
        int missing, lastCount = -1, stableReads, retries; float retryAt = -1f;
        /// <summary>数据还没稳定下来（有家具没定位到，或者两次读到的数量不一样）：先别拿它做决定。</summary>
        public bool Settling => Done && retryAt > 0f;
        void Update()
        {
            if (retryAt > 0f && Time.realtimeSinceStartup >= retryAt && !loading && !capturing) { retryAt = -1f; Reload(); }
        }
        bool capturing;
        void Reload()
        {
#if ENABLE_PICO_XR_SDK
            Load();
#endif
        }

        void Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            const string perm = "com.picovr.permission.SPATIAL_DATA";
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(perm)) UnityEngine.Android.Permission.RequestUserPermission(perm);
            Load();
#else
            Done = true; Status = "编辑器里不读";
#endif
        }

        void OnApplicationFocus(bool focus)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            if (focus && Done && !Scanning) Load();       // 从系统扫描（或别的应用）切回来：重读一遍
#endif
        }

        /// <summary>拉起 PICO 系统的房间扫描；玩家扫完回到这里后重新读。</summary>
        public async void Scan()
        {
            if (Scanning) return;
#if UNITY_ANDROID && !UNITY_EDITOR && ENABLE_PICO_XR_SDK
            Scanning = true; capturing = true; Status = "正在打开系统房间扫描";
            try
            {
                if (!providerOn) { var r0 = await PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SceneCapture); providerOn = r0 == PxrResult.SUCCESS; }
                var r = await PXR_MixedReality.StartSceneCaptureAsync();
                Debug.Log("[CC] 系统房间扫描返回 " + r);
            }
            catch (System.Exception e) { Debug.Log("[CC] 打开房间扫描异常 " + e.Message); }
            // 扫完重读一遍，并且等它读完才算“扫描结束”——否则安家会拿着半截数据做决定（真机上出过：先按 1 件家具安了家，0.4 秒后完整的 5 件才到）
            capturing = false; lastCount = -1; stableReads = 0; retries = 0;
            Load(); float waitFrom = Time.realtimeSinceStartup;
            // 等数据稳下来（连着两次读到的一样、没有定位失败的），最多等 6 秒——等不到就先按现有的安家，之后数据到了再补
            while ((loading || Settling) && Time.realtimeSinceStartup - waitFrom < 6f) await System.Threading.Tasks.Task.Yield();
            Scanning = false;
#else
            Version++;
#endif
        }

#if ENABLE_PICO_XR_SDK
        async void Load()
        {
            if (loading) { again = true; return; }       // 正在读：记下“读完再读一遍”，不丢这次请求
            loading = true; float loadFrom = Time.realtimeSinceStartup;
            try
            {
                if (!providerOn)
                {
                    var r0 = await PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SceneCapture);
                    if (r0 != PxrResult.SUCCESS) { Status = "场景识别启动失败 " + r0; return; }
                    providerOn = true;
                }
                var list = new List<Raw>(); int tables = 0, miss = 0;
                foreach (var (label, kind) in new[] { (PxrSemanticLabel.Table, "desk"), (PxrSemanticLabel.Sofa, "sofa"), (PxrSemanticLabel.Bed, "bed"), (PxrSemanticLabel.Chair, "chair"), (PxrSemanticLabel.Cabinet, "cabinet") })
                {
                    var r = await PXR_MixedReality.QuerySceneAnchorAsync(new[] { label });
                    if (r.result != PxrResult.SUCCESS || r.anchorHandleList == null) continue;
                    foreach (var h in r.anchorHandleList)
                    {
                        if (PXR_MixedReality.GetSceneBox3DData(h, out var pos, out _, out var ext) != PxrResult.SUCCESS) { miss++; continue; }
                        if (PXR_MixedReality.LocateAnchor(h, out var ap, out var ar) != PxrResult.SUCCESS) { miss++; continue; }
                        list.Add(new Raw { anchorPos = ap, anchorRot = ar, offset = pos, extent = ext, kind = kind }); if (kind == "desk") tables++;
                    }
                }
                bool gotFloor = false; float fy = 0f;
                var rf = await PXR_MixedReality.QuerySceneAnchorAsync(new[] { PxrSemanticLabel.Floor });
                if (rf.result == PxrResult.SUCCESS && rf.anchorHandleList != null)
                    foreach (var h in rf.anchorHandleList)
                        if (PXR_MixedReality.LocateAnchor(h, out var ap, out _) == PxrResult.SUCCESS) { gotFloor = true; fy = ap.y; break; }
                // 和上一次读到的比一比：家具一件没多没少、位置大小都没动（3 厘米 / 3° 以内），就当没变——
                // 应用每次重新拿到焦点（呼出系统菜单再回来、摘戴头显）都会重读，要是每次都当成“房间变了”，他脚下的面会被整个重建
                bool same = Done && list.Count == raws.Count && gotFloor == hasFloor && (!gotFloor || Mathf.Abs(fy - floorLocalY) < 0.03f);
                for (int ri = 0; same && ri < list.Count; ri++)
                {
                    var na = list[ri]; var ob = raws[ri];
                    same = na.kind == ob.kind && Vector3.Distance(na.anchorPos, ob.anchorPos) < 0.03f && Quaternion.Angle(na.anchorRot, ob.anchorRot) < 3f
                        && Vector3.Distance(na.offset, ob.offset) < 0.03f && Vector3.Distance(na.extent, ob.extent) < 0.03f;
                }
                changed = !same;

                raws.Clear(); raws.AddRange(list); hasFloor = gotFloor; floorLocalY = fy;
                // 稳没稳：没有定位失败的，而且和上一次读到的件数一样，才算稳。不稳就 0.7 秒后再读（头 10 次；之后每 3 秒一次，直到稳）
                missing = miss; stableReads = miss == 0 && list.Count == lastCount ? stableReads + 1 : 0; lastCount = list.Count;
                if (stableReads >= 1) { retryAt = -1f; retries = 0; }
                else if (retries < 30) { retries++; retryAt = Time.realtimeSinceStartup + (retries <= 10 ? 0.7f : 3f); }
                else retryAt = -1f;       // 一分钟了还有家具定位不到（多半在别的房间）：不再追着读
                Status = $"系统扫描里有 {tables} 张桌子、{list.Count - tables} 件别的家具，地板{(gotFloor ? "有" : "没有")}";
            }
            catch (System.Exception e) { Status = "场景识别异常 " + e.Message; }
            finally { loading = false; Done = true; if (changed) Version++; Debug.Log("[CC] 房间：" + Status + (changed ? "" : "（和上次一样）") + (missing > 0 ? $"，有 {missing} 件还没定位到" : "") + (retryAt > 0f ? "，还没稳，稍后重读" : "") + $"，读了 {Time.realtimeSinceStartup - loadFrom:F1} 秒"); changed = true; if (again) { again = false; Load(); } }
        }
#endif

        /// <summary>地板的高度（世界坐标）。扫描里没有地板就用追踪空间的原点（已设成“以地面为原点”）。</summary>
        public float FloorY => origin ? origin.TransformPoint(new Vector3(0, hasFloor ? floorLocalY : 0f, 0)).y : (hasFloor ? floorLocalY : 0f);

        /// <summary>所有能站的面（世界坐标）。</summary>
        public List<Rect> Rects()
        {
            var o = new List<Rect>();
            foreach (var r in raws) { var t = ToWorld(r); if (Mathf.Min(t.halfA, t.halfB) > 0.09f) o.Add(t); }
            return o;
        }

        /// <summary>玩家前方（±75°）、1.6 米以内、高 0.35～1.3 米、不小于 0.4×0.3 米的桌子里离玩家最近的一张。</summary>
        public bool TryFrontTable(Vector3 head, Vector3 forward, out Rect t)
        {
            t = default; float best = float.MaxValue; bool ok = false; forward.y = 0; forward.Normalize();
            foreach (var raw in raws)
            {
                if (raw.kind != "desk") continue;
                var tb = ToWorld(raw); var d = tb.center - head; d.y = 0;
                // 离桌子最近的那一点有多远（人就坐在桌边，离桌子中心可能有半米多）
                float da = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(d, tb.axisA)) - tb.halfA), db = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(d, tb.axisB)) - tb.halfB), dist = Mathf.Sqrt(da * da + db * db);
                if (dist > 1.6f || (d.sqrMagnitude > 0.04f && Vector3.Angle(forward, d) > 75f)) continue;
                if (tb.center.y < 0.35f + FloorY || tb.center.y > 1.3f + FloorY) continue;
                if (Mathf.Max(tb.halfA, tb.halfB) < 0.2f || Mathf.Min(tb.halfA, tb.halfB) < 0.15f) continue;
                if (dist < best) { best = dist; t = tb; ok = true; }
            }
            return ok;
        }

        Rect ToWorld(Raw r)
        {
            var sp = origin;
            Vector3 W(Vector3 p) => sp ? sp.TransformPoint(p) : p;
            Vector3 D(Vector3 d) => sp ? sp.TransformDirection(d) : d;
            var c = r.anchorPos + r.anchorRot * r.offset;
            var ax = new[] { r.anchorRot * Vector3.right, r.anchorRot * Vector3.up, r.anchorRot * Vector3.forward };
            var half = new[] { r.extent.x * 0.5f, r.extent.y * 0.5f, r.extent.z * 0.5f };
            // 竖直轴 = 和世界上方向最接近的那根；另外两根是这块面的水平轴
            int up = 0; float bestUp = -1;
            for (int i = 0; i < 3; i++) { float dd = Mathf.Abs(Vector3.Dot(D(ax[i]).normalized, Vector3.up)); if (dd > bestUp) { bestUp = dd; up = i; } }
            int a = (up + 1) % 3, b = (up + 2) % 3;
            float topY = float.MinValue;
            for (int k = 0; k < 8; k++)
            {
                var p = c + ax[0] * half[0] * ((k & 1) == 0 ? -1 : 1) + ax[1] * half[1] * ((k & 2) == 0 ? -1 : 1) + ax[2] * half[2] * ((k & 4) == 0 ? -1 : 1);
                topY = Mathf.Max(topY, W(p).y);
            }
            var wc = W(c);
            static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.right; }
            return new Rect { center = new Vector3(wc.x, topY, wc.z), axisA = Flat(D(ax[a])), axisB = Flat(D(ax[b])), halfA = half[a], halfB = half[b], kind = r.kind };
        }
    }
}
