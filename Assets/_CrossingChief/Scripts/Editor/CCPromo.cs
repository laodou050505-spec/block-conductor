// Vibe Lab 宣传图（海报 / 详情截图）实拍工具（11-28），照《木垒》PromoShots / 《将军沙盘》的做法：
//   游戏画面一律引擎实拍：同一机位黑底、白底各拍一张（Python 里差分取透明度，发光的烟花 / 漆雾也保得住）；
//   再拍一张“白模房间”（地面 + 墙 + 一张真实尺寸的桌子，游戏内容全藏），交给 banana_pro 转成写实房间照片当 MR 透视背景。
// 合成：Tools/promo/cc_compose.py。生成模型只画房间，不碰游戏内容（城市、车、贴纸、字都是引擎原像素）。
// 不进播放模式，逐帧推进流程（和 CCMenuShot 一样）。cs.py 'result.Log(CrossingChief.EditorTools.CCPromo.All());'
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CrossingChief;
using UnityEngine;

namespace CrossingChief.EditorTools
{
    public static class CCPromo
    {
        public const int W = 2560, H = 1440;
        public static string Dir = "/tmp/cc_promo/shots";
        const float Step = 1 / 60f;

        static CCFlow flow; static CCGame g; static Transform eye; static HandGhost ghost;
        static readonly List<GameObject> room = new List<GameObject>();
        // 真实桌子（白模房间里画出来；游戏层里藏掉试玩场景的桌子）：比城市底板每边宽一圈
        static float deskW = 1.55f, deskD = 1.05f; const float DeskH = CCCityPreview.TableH;
        static Vector3 Head => new Vector3(0, 1.6f, -(deskD / 2 + 0.28f));   // 站在桌前，眼高 1.6 m

        // ───────── 场景 ─────────
        static void Setup()
        {
            CCMenuShot.Setup(true);
            flow = Object.FindAnyObjectByType<CCFlow>(); g = flow.game; eye = flow.eye;
            ghost = g.GetComponent<HandGhost>() ?? g.gameObject.AddComponent<HandGhost>(); ghost.game = g;
            foreach (var k in new[] { "palm", "pinch", "lift" }) PlayerPrefs.SetInt("cc_coach_" + k, 1);   // 教学贴纸不挡画面
            var t = GameObject.Find("Table"); if (t) t.SetActive(false);                                  // 真实桌子在照片里
        }

        static void Eye(Vector3 pos, Vector3 look) { eye.position = pos; eye.rotation = Quaternion.LookRotation(look - pos, Vector3.up); }

        static void Tick(float seconds, System.Action each = null)
        {
            for (float t = 0; t < seconds; t += Step)
            {
                var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
                if (grow) grow.Tick(Step);
                flow.Tick(Step); g.Tick(Step);
                foreach (var p in Object.FindObjectsByType<GraffitiPop>(FindObjectsInactive.Exclude)) p.Tick(Step);
                each?.Invoke();
                ghost.Flush(Step);
            }
        }

        // ───────── 拍 ─────────
        static void Render(string path, Vector3 pos, Vector3 look, float fov, Color bg)
        {
            var go = new GameObject("PromoCam"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 30;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = bg;
            var urp = go.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(go);
        }

        /// 游戏层：黑底 / 白底各一张（房间替身全藏）
        static string Pair(string name, Vector3 pos, Vector3 look, float fov)
        {
            foreach (var r in room) if (r) r.SetActive(false);
            Render($"{Dir}/{name}_k.png", pos, look, fov, Color.black);
            Render($"{Dir}/{name}_w.png", pos, look, fov, Color.white);
            return name;
        }

        /// 白模房间：只留替身地面 / 墙 / 桌子（统一浅灰、桌子木色），游戏内容全藏
        static string Room(string name, Vector3 pos, Vector3 look, float fov)
        {
            BuildRoom();
            var off = new List<Renderer>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.gameObject.activeInHierarchy && !room.Any(x => x && r.transform.IsChildOf(x.transform))) { r.enabled = false; off.Add(r); }
            foreach (var r in room) if (r) r.SetActive(true);
            try { Render($"{Dir}/{name}_room.png", pos, look, fov, new Color(0.9f, 0.9f, 0.92f)); }
            finally { foreach (var r in off) if (r) r.enabled = true; foreach (var r in room) if (r) r.SetActive(false); }
            return name + " 白模";
        }

        static void BuildRoom()
        {
            foreach (var r in room) if (r) Object.DestroyImmediate(r); room.Clear();
            Material M(Color c) { var m = new Material(Shader.Find("Universal Render Pipeline/Lit")); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.1f); return m; }
            var grey = M(new Color(0.82f, 0.82f, 0.8f)); var wood = M(new Color(0.62f, 0.5f, 0.38f)); var glass = M(new Color(0.75f, 0.85f, 0.95f));
            GameObject Box(string n, Vector3 c, Vector3 s, Material m)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.name = "PromoRoom_" + n;
                b.transform.position = c; b.transform.localScale = s; b.GetComponent<Renderer>().sharedMaterial = m;
                Object.DestroyImmediate(b.GetComponent<Collider>()); room.Add(b); return b;
            }
            Box("Floor", new Vector3(0, -0.05f, 0.6f), new Vector3(7f, 0.1f, 7f), grey);
            Box("Back", new Vector3(0, 1.4f, 2.4f), new Vector3(7f, 2.8f, 0.1f), grey);
            Box("Left", new Vector3(-3.0f, 1.4f, 0.6f), new Vector3(0.1f, 2.8f, 7f), grey);
            Box("Right", new Vector3(3.0f, 1.4f, 0.6f), new Vector3(0.1f, 2.8f, 7f), grey);
            Box("Ceil", new Vector3(0, 2.8f, 0.6f), new Vector3(7f, 0.1f, 7f), grey);
            Box("Window", new Vector3(1.3f, 1.55f, 2.34f), new Vector3(1.7f, 1.5f, 0.02f), glass);
            // 桌子：桌面 4 cm 厚 + 四条腿（城市底板正好放在桌面中间）
            Box("DeskTop", new Vector3(0, DeskH - 0.02f, 0), new Vector3(deskW, 0.04f, deskD), wood);
            foreach (var sx in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 })
                Box("DeskLeg", new Vector3(sx * (deskW / 2 - 0.06f), (DeskH - 0.04f) / 2, sz * (deskD / 2 - 0.06f)), new Vector3(0.05f, DeskH - 0.04f, 0.05f), wood);
            foreach (var r in room) r.SetActive(false);
        }

        static string Both(string name, Vector3 pos, Vector3 look, float fov) { Pair(name, pos, look, fov); return Room(name, pos, look, fov); }

        static Bounds BoundsOf(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToList();
            var b = rs.Count > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // ───────── 手套 ─────────
        static void Glove(HandGhost.Shape shape, Vector3 at, Color col, float alpha = 1, float yaw = -8)
            => ghost.Pose(1, HandGhost.Synth(shape, at, Quaternion.Euler(0, yaw, 0)), col, alpha);

        // ───────── 各机位 ─────────
        public static string All()
        {
            var log = new System.Text.StringBuilder();
            log.AppendLine(Title());
            log.AppendLine(City());
            log.AppendLine(Crash());
            log.AppendLine(Lift());
            log.AppendLine(Coach());
            log.AppendLine(Finale());
            foreach (var r in room) if (r) Object.DestroyImmediate(r); room.Clear();
            CCCoach.ResetAll();
            return log.ToString();
        }

        /// ① 开始界面（海报 / 截图_01）：站在桌前平视，菜单浮在面前；相机退后一步偏右，把桌子和房间带进来
        public static string Title()
        {
            Setup();
            var head = Head; Eye(head, head + new Vector3(0, -0.18f, 1f));
            flow.ToTitle();
            Tick(4f);
            var c = BoundsOf(Object.FindAnyObjectByType<CCTitleMenu>().transform).center;
            // 退后一步、偏右一点：菜单在画面中间偏上，下面带出桌子
            var dir = (c - head).normalized;
            var cam = c - dir * 1.05f + new Vector3(0.2f, 0.06f, 0);
            Both("title", cam, c + new Vector3(0, -0.12f, 0), 50f);
            return $"title 菜单中心 {c}";
        }

        /// ② 第 12 关大城：自动打 40 秒，手套平掌挡在机器人正挡着的那个入口上（青柠色 = 正在挡车）
        public static string City()
        {
            Setup(); g.autoBot = true;
            Eye(Head, new Vector3(0, DeskH, 0.05f));
            flow.StartLevel(12);
            Vector3 palm = Vector3.zero; bool has = false;
            Tick(42f, () =>
            {
                has = false;
                foreach (var h in g.sim.hands)
                    if (h.arm != null) { var b = g.sim.net.boxes.FirstOrDefault(x => x.Key == h.arm); if (b != null) { palm = g.ToWorld(b.cx, b.cz, CityBuilder.Y0 + 0.07f); has = true; break; } }
                if (has) Glove(HandGhost.Shape.Flat, palm, HandGhost.Lime);
            });
            var cam = new Vector3(-0.1f, 1.56f, -0.86f);
            Both("city", cam, new Vector3(0.02f, DeskH + 0.1f, 0.0f), 54f);
            return $"city 车 {g.sim.cars.Count} 放行 {g.sim.passed} 手套 {has} 入夜 {g.fx.night:0.00}";
        }

        /// ③ 撞车：第 3 关不管它，第一次撞车后 0.45 秒（漆雾炸开、吊钩下来）；相机凑到撞点斜上方
        public static string Crash()
        {
            // 不加手会先堵死判负、等不到撞车 → 第 12 关让机器人打，等它自然撞上一次
            Setup(); g.autoBot = true;
            Eye(Head, new Vector3(0, DeskH, 0));
            flow.StartLevel(12);
            float t = 0; while (t < 220 && (g.sim == null || g.sim.crashes == 0)) { Tick(Step); t += Step; }
            if (g.sim.crashes == 0) return "crash：220 秒内没撞车";
            Tick(0.5f);
            // 对准撞车特效本身（CarView.BurstAt 建的 CrashBurst）；找不到就退回撞坏的车
            var burst = g.cars.transform.Cast<Transform>().FirstOrDefault(x => x.name == "CrashBurst");
            var c = burst ? burst.position : g.cars.transform.position;
            c.y = g.ToWorld(0, 0, CityBuilder.Y0).y;
            // 从玩家这一侧斜上方凑近（避开前面的楼挡住）
            var cam = c + new Vector3(-0.07f, 0.24f, -0.32f);
            Both("crash", cam, c + new Vector3(0, 0.035f, 0), 46f);
            return $"crash 第 {t:0.0} 秒撞车";
        }

        /// ④ 拎车：第 4 关，捏起一辆正在开的车举到路口上方（手套粉色 = 捏着；拎着时半透明，和游戏一致）
        public static string Lift()
        {
            Setup(); g.autoBot = true;
            Eye(Head, new Vector3(0, DeskH, 0));
            flow.StartLevel(4);
            Tick(22f);
            // 挑路段中间、离路口远一点的车（贴着路口会被红绿灯杆挡住）；离玩家近的优先
            var node = g.sim.net.nodes.Values.First();
            var car = g.sim.cars.Where(x => x.state == "drive" && x.age > 1f)
                .Select(x => (c: x, q: g.sim.CarPos(x)))
                .Where(p => Mathf.Max(Mathf.Abs(p.q.x - node.x), Mathf.Abs(p.q.z - node.z)) > 0.13f)
                .OrderByDescending(p => p.q.z).Select(p => p.c).FirstOrDefault();
            if (car == null) return "lift：路上没车";
            g.autoBot = false; g.bot = (s, d, m) => { };
            var q0 = g.sim.CarPos(car);
            if (!g.sim.LiftCar(car.id)) return "lift：拎不起来";
            var anchor = new GameObject("PromoLiftAnchor").transform;
            anchor.position = g.ToWorld(q0.x, q0.z, CityBuilder.Y0 + 0.16f);
            g.cars.liftTarget = anchor;
            // 手从右边伸过来捏住（侧面看得到拇指和食指捏着），车挂在捏合点下面 2.2 cm
            Tick(0.8f, () => Glove(HandGhost.Shape.Pinch, anchor.position + Vector3.up * 0.022f, HandGhost.Pink, 0.5f, -75f));
            // 侧前方、比手低一点看过去：车挂在手下面露出来，后面是路口和楼
            var cam = anchor.position + new Vector3(-0.03f, -0.015f, -0.3f);
            Both("lift", cam, anchor.position + new Vector3(0.03f, -0.035f, 0.02f), 44f);
            Object.DestroyImmediate(anchor.gameObject);
            return $"lift 车 {car.id} {car.kind}";
        }

        /// ⑥ 第 1 关教学：路口入口上贴着会动的“平掌”手势贴纸 + 胶带便条，手套正往那儿伸（白色 = 还没挡住）
        public static string Coach()
        {
            Setup(); g.autoBot = false; g.bot = (s, d, m) => { };
            PlayerPrefs.DeleteKey("cc_coach_palm");                       // 只放开这一条教学
            Eye(Head, new Vector3(0, DeskH, 0));
            flow.StartLevel(1);
            Tick(6.5f);
            var co = Object.FindAnyObjectByType<CCCoach>();
            var target = co ? BoundsOf(co.transform).center : new Vector3(0, DeskH, 0);
            var palm = target + new Vector3(0.15f, 0.085f, -0.07f);           // 在贴纸右边、往它伸过去，不挡左边的胶带便条
            Tick(0.5f, () => Glove(HandGhost.Shape.Hover, palm, HandGhost.Idle));
            var cam = target + new Vector3(-0.12f, 0.44f, -0.64f);
            Both("coach", cam, target + new Vector3(0.03f, 0.03f, 0.02f), 46f);
            PlayerPrefs.SetInt("cc_coach_palm", 1);
            return $"coach 教学贴纸 {(co ? "有" : "无")} 位置 {target}";
        }

        /// ⑤ 结局：第 12 关城市里直接演全城涂鸦派对，第 7.5 秒（壁画、出品胶带都出来了，烟花正密）
        public static string Finale()
        {
            Setup(); g.autoBot = true;
            Eye(Head, new Vector3(0, DeskH + 0.1f, 0.1f));
            flow.StartLevel(12);
            Tick(8f);
            flow.DebugFinale();
            Tick(7.5f);
            var cam = new Vector3(0.06f, 1.5f, -0.72f);
            Both("finale", cam, new Vector3(0, DeskH + 0.16f, 0.12f), 56f);
            return $"finale {flow.mode} {flow.finale.Debug} 入夜 {g.fx.night:0.00}";
        }
    }
}
