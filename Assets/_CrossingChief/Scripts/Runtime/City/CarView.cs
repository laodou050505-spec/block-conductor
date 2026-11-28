// 车的表现：规则层（Sim）每帧的车 → 场景里的车模型。
// 凡事有过程：
//   出场：从桌边开进来时先从 0 长到全尺寸（0.25 s），不是凭空出现
//   离场：开到桌边后继续往前滑出去并缩小（0.3 s）
//   撞车：两车被弹起、原地打转、炸出一团彩色喷漆云（喷漆点向外散开再缩没）；同时正上方冒出一朵纸片云，
//         两根绳子吊着吊钩从云里落下，在半空勾住两辆车 → 晃一下 → 吊回云里，云散掉（11-26：原来是落地后缩没，凭空消失）。
//         车一直在半空（离路面 > 3 cm），后面开过来的车不会和残骸穿模；规则层里撞车的车当场就删掉了，路是通的。
//         地上留一块彩色漆印，几秒后淡去
//   拎起：车跟着手抬到桌面上方 5 cm，轻轻晃
//   等太久的低底盘车：液压一蹦一蹦（耐心表的视觉提示）；出租车生气时轻微抖动
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CrossingChief
{
    public class CarView : MonoBehaviour
    {
        public Sim sim;
        public CityKit kit;
        public bool party;                                     // 通关派对（CCFinale 打开）
        public Transform liftTarget;                         // 拎车时手的位置（世界坐标）；为空则停在原地上方
        public Material puffMat, splatMat;
        public Transform eye;                                  // 玩家头（云贴纸朝向它）；空就用主相机
        public System.Action<string, Vector3, float, float> sfx;   // 音效（名字、位置、音量、音高）

        // 吊走撞坏的车：一朵云 + 每辆车一根绳一个吊钩
        class Tow { public Transform cloud; public Vector3 top; public float t; public readonly List<(V v, Transform hook, Transform rope, Vector3 from, Vector3 apex, Vector3 top)> cars = new List<(V, Transform, Transform, Vector3, Vector3, Vector3)>(); }
        readonly List<Tow> tows = new List<Tow>();
        const float TowApex = 0.45f, TowGrab = 1.0f, TowUp = 2.1f, TowEnd = 2.6f;   // 秒：勾住 / 开始往上吊 / 吊进云里 / 云散完（11-27 用户：特效久一点，整体 ×1.3）
        const float CloudH = 0.3f, ApexH = 0.075f, HookLen = 0.042f, HookScale = 0.85f;

        class V { public GameObject go; public float born, gone = -1; public Vector3 lastPos; public Quaternion lastRot; public Vector3 exitDir; public Transform mood; public MeshRenderer moodR; public int moodKind; public float moodK, moodBump;
            public bool crashed, lifting; public Vector3 liftFrom, dropFrom; public float dropT = -1; public float spin; public Transform dizzy; public Transform arrow; public MeshRenderer arrowR; public string arrowTurn; public float arrowK, roll, yaw; public bool hasYaw; public Vector3 vel; }
        class Puff { public Transform t; public Vector3 v; public float age, life, size, seed; public bool ring; }
        class Stain { public Transform t; public float age; public Vector3 size; }
        readonly Dictionary<int, V> live = new Dictionary<int, V>();
        readonly List<V> dying = new List<V>();
        readonly HashSet<int> seenTmp = new HashSet<int>(); readonly List<int> goneIds = new List<int>();
        readonly List<Puff> puffs = new List<Puff>();
        readonly List<Stain> stains = new List<Stain>();
        float clock;
        MaterialPropertyBlock mpb;
        static readonly Color[] PaintCols = { new Color(1f, 0.37f, 0.64f), new Color(0.13f, 0.78f, 0.75f), new Color(1f, 0.82f, 0.25f), new Color(0.56f, 0.36f, 0.97f), new Color(0.61f, 0.88f, 0.36f) };

        public void Init(Sim s, CityKit k) { sim = s; kit = k; mpb = new MaterialPropertyBlock(); }

        // 每种车的车漆色板（每辆车按 hue 挑一个）：同一种车颜色不同，路上车流更热闹、也更好分辨；出租车 / 冰淇淋车 / 救护车 / 货车保持本色（职业车认颜色）
        static readonly Dictionary<string, string[]> Palette = new Dictionary<string, string[]>
        {
            ["sedan"] = new[] { "#3e8ef7", "#ff5f6d", "#2fc6a5", "#ff9f3a", "#a06cf5", "#f4d35e", "#f2efe9" },
            ["lowrider"] = new[] { "#7b3fe4", "#19a7a0", "#d7263d", "#e8b72e" },
            ["hotrod"] = new[] { "#2f55d4", "#e23a3a", "#ff7b25", "#8ccf3a" },
        };

        void Paint(GameObject go, Car c)
        {
            if (!Palette.TryGetValue(c.kind, out var pal)) return;
            ColorUtility.TryParseHtmlString(pal[(int)(c.hue * 997) % pal.Length], out var col);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null || !ms[i].name.StartsWith("Paint_")) continue;
                    var b = new MaterialPropertyBlock(); r.GetPropertyBlock(b, i); b.SetColor("_BaseColor", col); r.SetPropertyBlock(b, i);
                }
            }
        }

        // 11-27 查出：这里和 CCGame.Tick 各推进一次 → 播放时动画（撞车烟雾、吊车、红绿灯闪、入夜）都是双倍速。只由 CCGame.Tick 推进。

        static Vector3 L(float x, float z, float y = 0) => new Vector3(x, y, -z);

        public void OnEvents(List<SimEvent> evs)
        {
            foreach (var e in evs)
            {
                if (e.t == "honk" && e.car != null && live.TryGetValue(e.car.id, out var hv)) hv.moodBump = 0;   // 按喇叭：表情弹一下
                if (e.t == "crash")
                {
                    foreach (var c in new[] { e.a, e.b })
                    {
                        if (c == null || !live.TryGetValue(c.id, out var v)) continue;
                        live.Remove(c.id);
                        v.crashed = true; v.gone = clock;
                        v.spin = (c.id % 2 == 0 ? 1 : -1) * 900;
                        dying.Add(v); crashedById[c.id] = v;
                        Dizzy(v);
                        if (v.arrow) v.arrow.gameObject.SetActive(false);
                        if (v.mood) v.mood.gameObject.SetActive(false);
                    }
                    SprayCloud(L(e.x, e.z, CityBuilder.Y0 + 0.02f));
                    BurstAt(L(e.x, e.z, CityBuilder.Y0));
                    StartTow(e);
                }
            }
        }

        public void Tick(float dt)
        {
            if (sim == null) return;
            clock += dt;
            var seen = seenTmp; seen.Clear();                       // 复用（11-27 掉帧巡检）
            foreach (var c in sim.cars)
            {
                seen.Add(c.id);
                if (!live.TryGetValue(c.id, out var v))
                {
                    var pf = kit.Car(c.kind); if (pf == null) continue;
                    v = new V { go = Instantiate(pf, transform), born = clock };
                    v.go.name = $"Car{c.id}_{c.kind}";
                    Paint(v.go, c);
                    live[c.id] = v;
                }
                var q = sim.CarPos(c);
                var pos = L(q.x, q.z, CityBuilder.Y0);
                // 车头朝向：后轴 → 前轴（转弯是平滑的弧）；转弯时车身往外侧轻倾（卡通感，最多 5°）
                float yaw = AxleYaw(c, q);
                if (v.hasYaw && dt > 1e-5f) { float rate = Mathf.DeltaAngle(v.yaw, yaw) / dt; v.roll = Mathf.Lerp(v.roll, Mathf.Clamp(-rate * 0.035f, -5f, 5f), 1 - Mathf.Exp(-dt * 10)); }
                v.yaw = yaw; v.hasYaw = true;
                var rot = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(0, 0, v.roll);
                float grow = Mathf.Clamp01((clock - v.born) / 0.25f);
                float s = 1 - Mathf.Pow(1 - grow, 3);
                if (c.state == "lifted")
                {
                    // 没有拎车目标时停在拎起处上方 5 cm（11-27 修：原来是“当前位置 + 5 cm”，每帧都往上走，车一直往上飞出画面）
                    if (!v.lifting) { v.lifting = true; v.liftFrom = v.lastPos; }
                    var target = liftTarget ? transform.InverseTransformPoint(liftTarget.position) : v.liftFrom + Vector3.up * 0.05f;
                    pos = Vector3.Lerp(v.go.transform.localPosition, target, 1 - Mathf.Exp(-dt * 14));
                    rot = rot * Quaternion.Euler(Mathf.Sin(clock * 5) * 6, 0, Mathf.Cos(clock * 4) * 5);
                }
                else
                {
                    // 刚放下：从手里的位置落到路面（0.18 秒加速落下 + 一下小回弹），不瞬移（11-27）
                    if (v.lifting) { v.dropFrom = v.go.transform.localPosition; v.dropT = 0; }
                    if (v.dropT >= 0)
                    {
                        v.dropT += dt; float k = Mathf.Clamp01(v.dropT / 0.18f);
                        var from = v.dropFrom; pos = new Vector3(Mathf.Lerp(from.x, pos.x, k), Mathf.Lerp(from.y, pos.y, k * k), Mathf.Lerp(from.z, pos.z, k));
                        if (k >= 1) { float b = Mathf.Clamp01((v.dropT - 0.18f) / 0.16f); pos.y += Mathf.Sin(b * Mathf.PI) * 0.006f; if (b >= 1) v.dropT = -1; }
                    }
                    v.lifting = false;
                    // 低底盘车等急了：液压一蹦一蹦；出租车生气：抖
                    if (party)
                    {
                        // 通关派对：开着的车跟着 88 BPM 轻轻颠（停着的不颠、谁都不按喇叭 —— 11-27 用户：原地跳 + 按喇叭像堵车在催）
                        float move = Mathf.Clamp01(c.v / 0.06f);
                        float beat = clock * 88 / 60f + (c.id % 4) * 0.25f;
                        float hop = Mathf.Max(0, Mathf.Sin(beat * Mathf.PI * 2)) * move; pos.y += hop * hop * 0.006f;
                        rot = rot * Quaternion.Euler(-hop * 5, 0, Mathf.Sin(beat * Mathf.PI) * 3 * move);
                    }
                    else if (c.kind == "lowrider" && c.patience < 0.5f && c.v < 0.01f) { float hop = Mathf.Max(0, Mathf.Sin(clock * 9)); pos.y += hop * hop * 0.012f; rot = rot * Quaternion.Euler(-hop * 10, 0, 0); }
                    if (c.angry) pos += new Vector3(Mathf.Sin(clock * 60), 0, Mathf.Cos(clock * 53)) * 0.0006f;
                }
                if (v.lastPos != Vector3.zero) v.exitDir = (pos - v.lastPos).sqrMagnitude > 1e-10f ? (pos - v.lastPos).normalized : v.exitDir;
                v.go.transform.localPosition = pos; v.go.transform.localRotation = rot; v.go.transform.localScale = Vector3.one * Mathf.Max(0.001f, s);
                TurnArrow(v, c, dt);
                Mood(v, c, dt);
                v.lastPos = pos; v.lastRot = rot;
            }
            // 离场（不在规则层里了、又不是撞车的）：继续往前滑出去并缩小
            goneIds.Clear(); foreach (var k in live.Keys) if (!seen.Contains(k)) goneIds.Add(k);
            foreach (var id in goneIds)
            {
                var v = live[id]; live.Remove(id);
                v.gone = clock; dying.Add(v);
            }
            for (int i = dying.Count - 1; i >= 0; i--)
            {
                var v = dying[i]; float a = clock - v.gone;
                var tr = v.go.transform;
                if (v.crashed) continue;                    // 撞坏的车由 TickTows 吊走
                else
                {
                    tr.localPosition += v.exitDir * 0.1f * dt;
                    float k = Mathf.Clamp01(a / 0.3f);
                    tr.localScale = Vector3.one * Mathf.Max(0.001f, 1 - k * k);
                    if (a > 0.3f) { Util.Kill(v.go); dying.RemoveAt(i); }
                }
            }
            TickTows(dt);
            TickBursts(dt);
            TickRockets(dt);
            // 卡通漆雾：回弹冒出 → 呼吸、上飘 → 最后 40% 缩没（尘环贴地、慢、留得久；炸开的往上飘）
            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                var p = puffs[i]; p.age += dt;
                p.v *= Mathf.Exp(-dt * (p.ring ? 5.5f : 3.2f));
                p.t.localPosition += (p.v + Vector3.up * (p.ring ? 0.004f : 0.012f)) * dt;
                float k = p.age / p.life;
                float grow = BackOut(Mathf.Clamp01(p.age / 0.14f));
                float breathe = 1 + 0.06f * Mathf.Sin(p.age * 7 + p.seed);
                float fade = k < 0.6f ? 1 : 1 - Mathf.Pow((k - 0.6f) / 0.4f, 2);
                float grown = 1 + 0.35f * Mathf.Clamp01(p.age / (p.life * 0.6f));                 // 慢慢胀大一点（烟在扩散）
                float sz = p.size * grow * breathe * fade * grown;
                p.t.localScale = new Vector3(sz, sz * (p.ring ? 0.82f : 0.95f), sz);                 // 尘环略扁，贴着地
                if (p.age >= p.life) { FreePuff(p.t); puffs.RemoveAt(i); }
            }
            // 地上的漆印：停留 4.5 秒，再用 2 秒缩没（11-27 加长）
            for (int i = stains.Count - 1; i >= 0; i--)
            {
                var s = stains[i]; s.age += dt;
                float k = Mathf.Clamp01((s.age - 4.5f) / 2);
                s.t.localScale = Vector3.Scale(s.size, new Vector3(1 - k, 1 - k, 1));
                if (k >= 1) { Util.Kill(s.t.gameObject); stains.RemoveAt(i); }
            }
        }

        // ---------------- 撞车吊走 ----------------
        void StartTow(SimEvent e)
        {
            var tow = new Tow();
            var mid = L(e.x, e.z, CityBuilder.Y0);
            tow.top = mid + Vector3.up * CloudH;
            if (UIK.sticker == null && kit) UIK.sticker = kit.stickerShader;
            var ctex = kit ? kit.Menu("hud_sky_cloud") : null;
            if (ctex && UIK.sticker)
            {
                var holder = new GameObject("TowCloud").transform; holder.SetParent(transform, false); holder.localPosition = tow.top + Vector3.up * 0.012f;
                UIK.Sprite(holder, "S", ctex, Vector3.zero, 0.12f, null, 3110);
                holder.localScale = Vector3.one * 0.0001f; tow.cloud = holder;
            }
            var hookPf = kit ? kit.Prop("hook") : null; var ropePf = kit ? kit.Prop("rope") : null;
            int n = 0;
            foreach (var c in new[] { e.a, e.b })
            {
                var v = c != null ? FindCrashed(c.id) : null;
                if (v == null || v.go == null) continue;
                crashedById.Remove(c.id);
                var from = v.go.transform.localPosition;
                var away = from - mid; away.y = 0; away = away.sqrMagnitude > 1e-8f ? away.normalized : Vector3.right * (n == 0 ? 1 : -1);
                // 弹起时两车往两边分开各 4 cm（车长约 6 cm，吊在半空不会互相穿插），最高点在路面上方 7.5 cm
                var apex = from + away * 0.04f + Vector3.up * ApexH;
                Transform hook = null, rope = null;
                var hookStart = tow.top + away * 0.042f;                     // 每根绳在云底有自己的挂点（左右各 4.2 cm，云宽 12 cm），吊回去也不会叠在一起
                if (hookPf) { hook = Instantiate(hookPf, transform).transform; hook.name = "TowHook"; hook.localPosition = hookStart; hook.localScale = Vector3.one * HookScale; Shadowless(hook); }
                if (ropePf) { rope = Instantiate(ropePf, transform).transform; rope.name = "TowRope"; rope.localPosition = hookStart; rope.localScale = new Vector3(1, 0.001f, 1); Shadowless(rope); }
                tow.cars.Add((v, hook, rope, from, apex, hookStart));
                n++;
            }
            tows.Add(tow);
        }

        readonly Dictionary<int, V> crashedById = new Dictionary<int, V>();
        V FindCrashed(int id) => crashedById.TryGetValue(id, out var v) ? v : null;
        static void Shadowless(Transform t) { foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }

        void TickTows(float dt)
        {
            for (int i = tows.Count - 1; i >= 0; i--)
            {
                var w = tows[i]; float t0 = w.t; w.t += dt; float t = w.t;
                // 云：0.2 秒弹出 → 停着 → 最后 0.35 秒往上飘着缩没
                if (w.cloud)
                {
                    float sIn = Mathf.Clamp01(t / 0.2f), sOut = Mathf.Clamp01((t - (TowEnd - 0.35f)) / 0.35f);
                    float sc = BackOut(sIn) * (1 - sOut * sOut) * (1 + Mathf.Sin(t * 7) * 0.03f);
                    w.cloud.localScale = Vector3.one * Mathf.Max(0.0001f, sc);
                    w.cloud.localPosition = w.top + Vector3.up * (0.012f + sOut * 0.03f);
                    var e = eye ? eye : (Camera.main ? Camera.main.transform : null);
                    if (e) { var d = w.cloud.position - e.position; d.y = 0; if (d.sqrMagnitude > 1e-6f) w.cloud.rotation = Quaternion.LookRotation(d.normalized, Vector3.up); }
                }
                if (t0 < TowApex && t >= TowApex) sfx?.Invoke("sfx_lift", transform.TransformPoint(w.top), 0.45f, 0.8f);
                foreach (var (v, hook, rope, from, apex, top) in w.cars)
                {
                    if (v.go == null) continue;
                    var tr = v.go.transform;
                    Vector3 carPos, hookPos; float carScale = 1;
                    if (t < TowApex)
                    {
                        // 车弹起（先快后慢）、打转；吊钩从云里落下，正好在最高点接住
                        float k = t / TowApex, up = 1 - (1 - k) * (1 - k);
                        carPos = Vector3.Lerp(from, apex, k); carPos.y = Mathf.Lerp(from.y, apex.y, up);
                        float hk = 1 - Mathf.Pow(1 - k, 3);
                        hookPos = Vector3.Lerp(top, apex + Vector3.up * HookLen * HookScale, hk);
                        tr.localRotation = Quaternion.Euler(0, v.spin * dt, 0) * tr.localRotation;
                        v.spin *= Mathf.Exp(-dt * 3);
                    }
                    else
                    {
                        // 勾住：晃一下（衰减摆动）→ 往上吊进云里，进云前缩小
                        float lift = t < TowGrab ? 0 : Mathf.Clamp01((t - TowGrab) / (TowUp - TowGrab));
                        float e2 = lift * lift * (3 - 2 * lift);
                        var hang = apex + Vector3.up * HookLen * HookScale;
                        hookPos = Vector3.Lerp(hang, top, e2);
                        float sw = Mathf.Sin((t - TowApex) * 14) * Mathf.Exp(-(t - TowApex) * 3) * 14;
                        carPos = hookPos - Vector3.up * HookLen * HookScale;
                        tr.localRotation = Quaternion.Slerp(tr.localRotation, Quaternion.Euler(0, tr.localEulerAngles.y, 0), 1 - Mathf.Exp(-dt * 6)) * Quaternion.Euler(sw * dt * 4, 0, 0);
                        carScale = 1 - Mathf.Clamp01((lift - 0.6f) / 0.4f) * 0.9f; if (lift >= 1) carScale = 0;
                        if (hook) hook.localRotation = Quaternion.Euler(sw, 0, 0);
                    }
                    tr.localPosition = carPos; tr.localScale = Vector3.one * Mathf.Max(0.001f, carScale);
                    if (hook) { hook.localPosition = hookPos; hook.localScale = Vector3.one * HookScale * Mathf.Max(0.001f, t < TowUp ? 1 : 1 - Mathf.Clamp01((t - TowUp) / 0.15f)); }
                    if (rope)
                    {
                        float len = Mathf.Max(0.0005f, top.y - hookPos.y);
                        rope.localPosition = new Vector3(hookPos.x, hookPos.y, hookPos.z);
                        rope.localScale = new Vector3(HookScale, len / 0.1f, HookScale);
                        rope.gameObject.SetActive(len > 0.002f);
                    }
                }
                if (t >= TowEnd)
                {
                    foreach (var (v, hook, rope, _, _, _) in w.cars) { if (v.go) Util.Kill(v.go); dying.Remove(v); if (hook) Util.Kill(hook.gameObject); if (rope) Util.Kill(rope.gameObject); }
                    if (w.cloud) Util.Kill(w.cloud.gameObject);
                    tows.RemoveAt(i);
                }
            }
        }

        static float BackOut(float x) { const float s = 1.9f; x -= 1; return 1 + x * x * ((s + 1) * x + s); }

        // ---------------- 等太久（11-27 用户：等太久要有惩罚 → 规则不变，让它看得见） ----------------
        // 规则层：车停着耗耐心（出租车 8 s，其余 12–16 s；被手挡太久耗得快一倍），耗光 = 生气按喇叭（扣分、连击清零、喇叭超过 2 次没有 3 星）。
        // 表现：车顶上方一张表情贴纸，正对玩家 —— 等到一半：不耐烦脸（冒汗）；快耗光 / 已生气：冒气的生气脸，越急抖得越厉害；按喇叭那下弹一下。
        // 车开起来、耐心回升就收掉。救护车不显示（它不等人）。
        void Mood(V v, Car c, float dt)
        {
            int want = 0;
            if (c.state == "drive" && c.kind != "ambulance" && !v.crashed)
            {
                if (c.angry || c.patience < 0.22f) want = 2;
                else if (c.patience < 0.55f && c.v < 0.03f) want = 1;
            }
            if (want > 0 && want != v.moodKind)
            {
                var tex = kit ? kit.Menu(want == 2 ? "hud_face_mad" : "hud_face_meh") : null;
                if (tex)
                {
                    if (v.mood == null)
                    {
                        v.mood = new GameObject("Mood").transform; v.mood.SetParent(v.go.transform, false);
                        v.moodR = UIK.Sprite(v.mood, "Face", tex, Vector3.zero, 1f, null, 3095);
                        v.moodR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    else v.moodR.sharedMaterial.SetTexture("_BaseMap", tex);
                    v.moodKind = want; v.moodBump = 0;
                }
            }
            if (v.mood == null) return;
            v.moodK = Mathf.MoveTowards(v.moodK, want > 0 ? 1 : 0, dt / 0.15f);
            if (v.moodK <= 0) { v.moodKind = 0; v.mood.gameObject.SetActive(false); return; }
            v.mood.gameObject.SetActive(true);
            v.moodBump += dt;
            float pop = v.moodBump < 0.3f ? 1 + 0.35f * Mathf.Sin(v.moodBump / 0.3f * Mathf.PI) : 1;      // 换脸 / 按喇叭时弹一下
            float urgency = want == 2 ? Mathf.Clamp01(1 - c.patience / 0.22f) : 0;                       // 越急抖得越厉害
            float shake = want == 2 ? Mathf.Sin(clock * (14 + 10 * urgency) + c.id) * (5 + 9 * urgency) : Mathf.Sin(clock * 3 + c.id) * 4;
            float size = (want == 2 ? 0.036f : 0.03f) * BackOut(v.moodK) * pop;          // 11-27 实测：2.6 cm 在桌边视距下只有米粒大 → 3.6 cm
            var e = eye ? eye : (Camera.main ? Camera.main.transform : null);
            var up = transform.up;
            v.mood.position = v.go.transform.position + up * (0.075f + (want == 2 ? Mathf.Abs(Mathf.Sin(clock * 9)) * 0.004f : 0));
            if (e) v.mood.rotation = Quaternion.LookRotation(v.mood.position - e.position, up) * Quaternion.Euler(0, 0, shake);
            var ls = v.go.transform.lossyScale.x;
            v.mood.localScale = Vector3.one * Mathf.Max(0.0001f, size / Mathf.Max(0.05f, ls));
        }

        // ---------------- 转弯 / 去向（11-26 用户：车转弯不自然；要不要标出每辆车往哪走） ----------------
        // 朝向：路口转弯是 6–10 段折线，原来直接取当前段方向，过一个折点车就“咔”地转 9–15°。
        // 改成真实车的转法：前后轴各取路线上的一点（可跨路段），车头 = 后轴 → 前轴；只改表现，规则层 / 碰撞不变。
        Pose Along(Car c, float ds)
        {
            var P = sim.net.pieces; int i = c.pi; float s = c.s + ds;
            while (i < c.pieces.Count - 1 && s > P[c.pieces[i]].len) { s -= P[c.pieces[i]].len; i++; }
            while (i > 0 && s < 0) { i--; s += P[c.pieces[i]].len; }
            return Net.PointAt(P[c.pieces[i]], s);
        }
        float AxleYaw(Car c, Pose q)
        {
            float d = c.len * 0.32f;
            var f = Along(c, d); var r = Along(c, -d);
            float dx = f.x - r.x, dz = f.z - r.z;
            if (dx * dx + dz * dz < 1e-10f) return Mathf.Atan2(q.hx, -q.hz) * Mathf.Rad2Deg;
            return Mathf.Atan2(dx, -dz) * Mathf.Rad2Deg;
        }

        /// 前方路口的转向（L / R / S）；快到路口（0.16 m 内）或正在路口里才显示
        string UpcomingTurn(Car c, out bool show)
        {
            show = false;
            if (c.state != "drive") return null;
            var P = sim.net.pieces; float dist = P[c.pieces[c.pi]].len - c.s;
            for (int k = c.pi; k < c.pieces.Count; k++)
            {
                var p = P[c.pieces[k]];
                if (p.kind == "conn") { show = k == c.pi || dist < 0.16f; return p.turn; }
                if (k > c.pi) dist += p.len;
                if (dist > 0.3f) break;
            }
            return null;
        }

        /// 车顶上方的去向箭头：平放、跟着车，左转洋红斜指左前、右转青色斜指右前、直行白色小箭头；闪着提醒，出了路口收起
        void TurnArrow(V v, Car c, float dt)
        {
            string turn = UpcomingTurn(c, out bool show);
            if (v.arrow == null)
            {
                if (!show) return;
                var tex = kit && kit.arrow ? kit.arrow.GetTexture("_BaseMap") as Texture2D : null; if (tex == null) return;
                v.arrow = new GameObject("TurnArrow").transform; v.arrow.SetParent(v.go.transform, false);
                // 深紫描边（同形、大一圈、垫在下面）+ 彩色箭头：和涂鸦字同一套描边色，压在任何车漆 / 路面上都看得清
                var o = UIK.Sprite(v.arrow, "Outline", tex, new Vector3(0, -0.0008f, -0.002f), 0.041f, Quaternion.Euler(90, 0, 0), 3089);
                o.sharedMaterial.SetFloat("_Cull", 0); o.sharedMaterial.SetColor("_Tint", new Color(0.2f, 0.08f, 0.3f)); o.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var r = UIK.Sprite(v.arrow, "Face", tex, Vector3.zero, 0.032f, Quaternion.Euler(90, 0, 0), 3090);
                r.sharedMaterial.SetFloat("_Cull", 0); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                v.arrowR = r;
            }
            if (turn != null && turn != v.arrowTurn)
            {
                v.arrowTurn = turn;
                v.arrow.localRotation = Quaternion.Euler(0, turn == "L" ? -50 : turn == "R" ? 50 : 0, 0);
                v.arrowR.sharedMaterial.SetColor("_Tint", turn == "L" ? new Color(1f, 0.3f, 0.66f) : turn == "R" ? new Color(0.3f, 0.86f, 1f) : new Color(0.72f, 1f, 0.3f));   // 直行青柠（白色会和白车混在一起）
            }
            v.arrowK = Mathf.MoveTowards(v.arrowK, show ? 1 : 0, dt * 6);
            bool blink = Mathf.Repeat(clock * 2.5f + c.id * 0.37f, 1) < 0.55f;
            float size = (v.arrowTurn == "S" ? 0.75f : 1f) * (blink ? 1f : 0.72f);
            v.arrow.localPosition = new Vector3(0, 0.045f + Mathf.Sin(clock * 6 + c.id) * 0.002f, 0);
            v.arrow.localScale = Vector3.one * Mathf.Max(0.0001f, v.arrowK * size);
        }

        // ---------------- 撞车加强（11-26 用户：撞车效果表现不够，要加强） ----------------
        // 爆炸星：黄 + 洋红两张爆炸星贴纸叠着从撞点弹出（冲过头 → 定住 → 收掉），永远画在最前；
        // 晕眩星星：撞坏的车头顶绕 3 颗小黄星，跟着车一起被吊走。不闪屏、不震镜头（头显里不舒服）。
        class Burst { public Transform t; public float age; public float size; public float spin; }
        readonly List<Burst> bursts = new List<Burst>();

        MeshRenderer Sticker(Transform parent, string tex, float width, int queue)
        {
            var tx = kit ? kit.Menu(tex) : null; if (tx == null) return null;
            var r = UIK.Sprite(parent, tex, tx, Vector3.zero, width, null, queue);
            r.sharedMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);   // 真正起作用的是 _ZTest（_ZTestAlways 是没接上的旧开关）
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        void BurstAt(Vector3 local)
        {
            var root = new GameObject("CrashBurst").transform; root.SetParent(transform, false);
            root.localPosition = local + Vector3.up * 0.1f;                  // 在车的上方，车从星星下面露出来（看得出是哪两辆撞的）
            var a = Sticker(root, "menu_prop_star1", 0.11f, 3144);
            var b = Sticker(root, "menu_prop_star2", 0.075f, 3145);
            if (a) a.sharedMaterial.SetColor("_Tint", new Color(1f, 0.86f, 0.2f));
            if (b) { b.sharedMaterial.SetColor("_Tint", new Color(1f, 0.25f, 0.6f)); b.transform.localRotation = Quaternion.Euler(0, 0, 20); b.transform.localPosition = new Vector3(0, 0, -0.002f); }
            root.localScale = Vector3.one * 0.0001f;
            bursts.Add(new Burst { t = root, size = 1, spin = (Random.value < 0.5f ? 1 : -1) * 25f });
        }

        void Dizzy(V v)
        {
            var root = new GameObject("Dizzy").transform; root.SetParent(v.go.transform, false);
            root.localPosition = Vector3.up * 0.034f;
            for (int i = 0; i < 3; i++)
            {
                var s = Sticker(root, "hud_star_on", 0.016f, 3142); if (!s) continue;
                float a = i * Mathf.PI * 2 / 3;
                s.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.024f, 0, Mathf.Sin(a) * 0.024f);
            }
            v.dizzy = root;
        }

        void TickBursts(float dt)
        {
            var e = eye ? eye : (Camera.main ? Camera.main.transform : null);
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var b = bursts[i]; b.age += dt;
                if (!b.t) { bursts.RemoveAt(i); continue; }
                const float In = 0.22f, Hold = 1.0f, Out = 0.35f;   // 11-27：停留 0.55 → 1.0 s
                float s = b.age < In ? BackOut(b.age / In) * 1.1f : b.age < In + Hold ? 1.1f - 0.1f * Mathf.Clamp01((b.age - In) / 0.15f) : 1 - Mathf.Clamp01((b.age - In - Hold) / Out);
                b.t.localScale = Vector3.one * Mathf.Max(0.0001f, s);
                if (e) b.t.rotation = Quaternion.LookRotation(b.t.position - e.position, Vector3.up) * Quaternion.Euler(0, 0, b.age * b.spin);
                if (b.age > In + Hold + Out) { Util.Kill(b.t.gameObject); bursts.RemoveAt(i); }
            }
            // 晕眩星星：绕车顶转，每颗都朝玩家
            foreach (var v in crashedById.Values)
            {
                if (v.dizzy == null) continue;
                v.dizzy.localRotation = Quaternion.Euler(0, clock * 300f, 0);
                if (e) foreach (Transform s in v.dizzy) s.rotation = Quaternion.LookRotation(s.position - e.position, Vector3.up);
            }
        }

        /// 通关派对的漆雾烟花：从 from（本地坐标）升起一串小烟团，到顶 0.5 秒后炸成一圈彩色烟团
        public void Firework(Vector3 from, float rise)
        {
            var rnd = new System.Random((int)(Time.realtimeSinceStartup * 1000) ^ (int)(from.x * 1e4f));
            var col = PaintCols[rnd.Next(PaintCols.Length)];
            rockets.Add(new Rocket { from = from, to = from + Vector3.up * rise, col = col, seed = rnd.Next() });
            sfx?.Invoke("sfx_launch", transform.TransformPoint(from), 0.3f, 0.92f + (float)rnd.NextDouble() * 0.16f);   // 11-28：升空“咻”（原来借喷漆嘶声、音高 1.3 很尖）
        }
        class Rocket { public Vector3 from, to; public Color col; public float t; public int seed; public float trail; }
        readonly List<Rocket> rockets = new List<Rocket>();
        void TickRockets(float dt)
        {
            for (int i = rockets.Count - 1; i >= 0; i--)
            {
                var r = rockets[i]; r.t += dt; r.trail += dt;
                float k = Mathf.Clamp01(r.t / 0.5f); var p = Vector3.Lerp(r.from, r.to, 1 - (1 - k) * (1 - k));
                if (r.trail > 0.04f && k < 1) { r.trail = 0; PuffAt(p, r.col, 0.006f, 0.5f, Vector3.zero); }      // 上升的尾巴
                if (k >= 1)
                {
                    var rnd = new System.Random(r.seed);
                    for (int n = 0; n < 22; n++)
                    {
                        // 炸开：球面上均匀撒，带一点向下的重力感（在烟团的上飘里抵消）
                        float u = (float)rnd.NextDouble() * 2 - 1, a = (float)rnd.NextDouble() * Mathf.PI * 2, rr = Mathf.Sqrt(1 - u * u);
                        var dir = new Vector3(rr * Mathf.Cos(a), u, rr * Mathf.Sin(a));
                        var c = n % 3 == 0 ? PaintCols[rnd.Next(PaintCols.Length)] : r.col;
                        PuffAt(p, c, 0.007f + (float)rnd.NextDouble() * 0.007f, 1.1f + (float)rnd.NextDouble() * 0.6f, dir * (0.16f + (float)rnd.NextDouble() * 0.1f));
                    }
                    sfx?.Invoke("sfx_firework", transform.TransformPoint(p), 0.5f, 0.9f + (float)rnd.NextDouble() * 0.2f);   // 11-28：闷的“噗”（原来借放行“叮”、音高随机到 1.4 倍）
                    rockets.RemoveAt(i);
                }
            }
        }
        // 烟团对象池（11-27 掉帧巡检）：撞车一次 46 团、结局烟花每朵 22 团 + 尾巴，原来每团都新建物体、用完就删 → 一帧几十个，头显上会顿。
        // 现在用完只隐藏、放回池子；开局预先备好 60 个（Init 里），之后不够再建。
        readonly Stack<MeshRenderer> puffPool = new Stack<MeshRenderer>();
        MeshRenderer NewPuff()
        {
            MeshRenderer r = null;
            while (puffPool.Count > 0 && r == null) r = puffPool.Pop();
            if (r == null)
            {
                var g = Util.Prim(PrimitiveType.Sphere, "Puff"); g.transform.SetParent(transform, false);
                r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = puffMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }
            r.transform.localRotation = Quaternion.identity; r.transform.localScale = Vector3.zero;
            r.gameObject.SetActive(true);
            return r;
        }
        void FreePuff(Transform t)
        {
            if (!t) return;
            t.gameObject.SetActive(false);
            puffPool.Push(t.GetComponent<MeshRenderer>());
        }
        public void PrewarmPuffs(int n)
        {
            var tmp = new List<MeshRenderer>();
            for (int i = 0; i < n; i++) tmp.Add(NewPuff());
            foreach (var r in tmp) FreePuff(r.transform);
        }

        void PuffAt(Vector3 at, Color c, float size, float life, Vector3 v)
        {
            var r = NewPuff(); var g = r.gameObject; g.transform.localPosition = at;
            mpb.Clear(); mpb.SetColor("_BaseColor", c); mpb.SetColor("_EmissionColor", c * 0.6f); r.SetPropertyBlock(mpb);
            puffs.Add(new Puff { t = g.transform, v = v, life = life, size = size, ring = false, seed = Random.value * 10 });
        }

        void SprayCloud(Vector3 at)
        {
            var rnd = new System.Random((int)(at.x * 1e5f) ^ (int)(at.z * 1e5f));
            // 11-27 用户：卡通烟雾要做好、特效持续久一点（保留原来的彩色漆雾，不换样式）——
            //   ① 尘环：18 团贴地往四周推开（速度、起点都打散），大、留得久；② 炸开：28 团带向上的初速度，往上飘散。
            //   每团：0.14 s 回弹冒出 → 轻微呼吸、慢慢上飘 → 最后 40% 的时间缩没（一团团先后散掉，不是一起消失）。
            for (int i = 0; i < 46; i++)
            {
                bool ring = i < 18;
                var r = NewPuff(); var g = r.gameObject;
                var c = PaintCols[i % PaintCols.Length];
                mpb.Clear(); mpb.SetColor("_BaseColor", c); mpb.SetColor("_EmissionColor", c * 0.45f); r.SetPropertyBlock(mpb);
                float ang = ring ? (i / 18f + (float)rnd.NextDouble() * 0.05f) * Mathf.PI * 2 : (float)rnd.NextDouble() * Mathf.PI * 2;
                Vector3 dir; float speed, psize, life;
                if (ring) { dir = new Vector3(Mathf.Cos(ang), 0.05f, Mathf.Sin(ang)); speed = 0.13f + (float)rnd.NextDouble() * 0.17f; psize = 0.013f + (float)rnd.NextDouble() * 0.011f; life = 2.3f + (float)rnd.NextDouble() * 0.8f; }
                else { float up = 0.4f + (float)rnd.NextDouble() * 0.8f; dir = new Vector3(Mathf.Cos(ang), up, Mathf.Sin(ang)).normalized; speed = 0.1f + (float)rnd.NextDouble() * 0.17f; psize = 0.009f + (float)rnd.NextDouble() * 0.011f; life = 1.7f + (float)rnd.NextDouble() * 0.9f; }
                var jit = new Vector3((float)rnd.NextDouble() - 0.5f, 0, (float)rnd.NextDouble() - 0.5f) * 0.02f;   // 起点打散一点，不排成整齐的圈
                g.transform.localPosition = at + jit + (ring ? new Vector3(0, -0.012f, 0) : Vector3.zero);
                puffs.Add(new Puff { t = g.transform, v = dir * speed, life = life, size = psize, ring = ring, seed = (float)rnd.NextDouble() * 10 });
            }
            // 漆印：一块彩色圆斑贴在路面上
            var st = Util.Prim(PrimitiveType.Quad);
            st.transform.SetParent(transform, false);
            st.transform.localPosition = new Vector3(at.x, CityBuilder.Y0 + 0.0004f, at.z); st.transform.localRotation = Quaternion.Euler(90, (float)rnd.NextDouble() * 360, 0);
            var size = new Vector3(0.055f, 0.055f, 1); st.transform.localScale = size;
            var sr = st.GetComponent<MeshRenderer>(); sr.sharedMaterial = splatMat ? splatMat : puffMat; sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var sc = PaintCols[rnd.Next(PaintCols.Length)]; mpb.Clear(); mpb.SetColor("_BaseColor", sc); sr.SetPropertyBlock(mpb);
            stains.Add(new Stain { t = st.transform, size = size });
        }

        /// 找手附近能拎的车（拎起判定用）
        public Car NearestCar(Vector3 worldPos, float radius)
        {
            Car best = null; float bd = radius;
            foreach (var c in sim.cars)
            {
                if (c.state != "drive" || !live.TryGetValue(c.id, out var v)) continue;
                float d = Vector3.Distance(v.go.transform.position, worldPos);
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }
    }
}
