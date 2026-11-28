using System.Collections.Generic;
// 开始界面截图自检：搭好试玩场景 → 打开开始界面 → 推进出场动画 → 从玩家眼睛 / 斜侧 渲染（透明背景，之后叠到房间照片上看 MR 效果）
// cs.py 'result.Log(CrossingChief.EditorTools.CCMenuShot.Shoot("/tmp/cc_dbg/menu", 2.0f, 0, "", false));'
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using CrossingChief;

namespace CrossingChief.EditorTools
{
    public static class CCMenuShot
    {
        static CCFlow flow;
        static Transform eye;

        public static string Setup(bool zh = true)
        {
            var g = CCPlaytest.Setup(2);
            g.autoBot = false;
            CCLang.Zh = zh;
            eye = new GameObject("Eye").transform;
            eye.position = new Vector3(0, CCCityPreview.TableH + 0.62f, -0.78f);
            eye.rotation = Quaternion.Euler(18, 0, 0);
            flow = g.gameObject.AddComponent<CCFlow>();
            flow.game = g; flow.kit = g.kit; flow.eye = eye; g.flow = flow;
            flow.ToTitle();
            return "开始界面已打开";
        }

        /// 游戏画面：从开始界面走流程开第 level 关，推进 seconds 秒，从桌面试玩相机（或给定机位）截图
        public static string Game(string dir, int level, float seconds, string tag = "", float eyeY = 0.62f, float eyeZ = -0.78f, float pitch = 40, bool zh = true)
        {
            Setup(zh);
            var g = flow.game; g.autoBot = true;
            flow.StartLevel(level);
            float step = 1 / 60f;
            var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
            for (float t = 0; t < seconds; t += step) { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); }
            var table = GameObject.Find("Table");
            var camGO = new GameObject("GameCam"); var cam = camGO.AddComponent<Camera>();
            cam.fieldOfView = 55; cam.nearClipPlane = 0.02f; cam.farClipPlane = 20;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.42f, 0.38f, 0.36f);
            var urp = camGO.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? camGO.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;              // 和桌面试玩场景的相机一致（它没开后期）
            cam.transform.position = new Vector3(0, CCCityPreview.TableH + eyeY, eyeZ);
            cam.transform.rotation = Quaternion.Euler(pitch, 0, 0);
            const int W = 1600, H = 1000;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            Directory.CreateDirectory(dir);
            string name = $"game_l{level}_t{seconds:0}{tag}.png";
            File.WriteAllBytes(Path.Combine(dir, name), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGO);
            var s = g.sim;
            return $"{name}  模式 {flow.mode}  车 {s.cars.Count}  放行 {s.passed}  状态 {s.state}";
        }

        /// 任意流程画面：mode = select / result_win / result_lose；推进 seconds 秒后从玩家眼睛截图
        public static string Screen(string dir, string mode, float seconds = 3f, bool zh = true, int level = 4)
        {
            Setup(zh);
            var g = flow.game; float step = 1 / 60f;
            if (mode == "select") flow.ToSelect();
            else
            {
                g.autoBot = mode == "result_win"; if (mode == "result_lose") g.bot = (s, d, m) => { };
                flow.StartLevel(level);
                var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
                for (float t = 0; t < 400 && flow.mode != CCFlow.Mode.Result; t += step) { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); }
            }
            for (float t = 0; t < seconds; t += step) { flow.Tick(step); g.Tick(step); }
            var camGO = new GameObject("ScreenCam"); var cam = camGO.AddComponent<Camera>();
            cam.fieldOfView = 55; cam.nearClipPlane = 0.02f; cam.farClipPlane = 20;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.42f, 0.38f, 0.36f);
            var urp = camGO.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? camGO.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;
            cam.transform.position = eye.position; cam.transform.rotation = eye.rotation;
            const int W = 1600, H = 1000;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            Directory.CreateDirectory(dir);
            string name = $"screen_{mode}_{(zh ? "zh" : "en")}_t{seconds:0.0}.png";
            File.WriteAllBytes(Path.Combine(dir, name), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGO);
            return $"{name}  模式 {flow.mode}  状态 {(g.sim != null ? g.sim.state : "")}";
        }

        /// 弹出字逐帧：第 level 关不操作（车会撞），等到第一次出事件 key（crash / jam …）那一刻，之后按 times 秒各拍一张（玩家视角）
        public static string PopFrames(string dir, int level, string times, bool zh = true)
        {
            Setup(zh);
            var g = flow.game; g.autoBot = false; g.bot = (s, d, m) => { };
            flow.StartLevel(level);
            float step = 1 / 60f;
            var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
            void Step() { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); foreach (var p in Object.FindObjectsByType<GraffitiPop>(FindObjectsInactive.Exclude)) p.Tick(step); }
            float t0 = 0; int c0 = 0;
            for (float t = 0; t < 120; t += step)
            {
                Step();
                if (flow.mode == CCFlow.Mode.Play && Object.FindObjectsByType<GraffitiPop>(FindObjectsInactive.Exclude).Length > 0) { t0 = t; break; }
            }
            if (t0 == 0) return "120 秒内没有弹出字（模式 " + flow.mode + "，状态 " + g.sim.state + "）";
            var log = new System.Text.StringBuilder();
            float done = 0;
            foreach (var ts in times.Split(','))
            {
                float at = float.Parse(ts);
                while (done < at) { Step(); done += step; }
                var pops = Object.FindObjectsByType<GraffitiPop>(FindObjectsInactive.Exclude);
                log.AppendLine($"+{at:0.00}s 弹出字 {pops.Length} 个 " + (pops.Length > 0 ? pops[0].name + " 宽 " + pops[0].transform.lossyScale.x.ToString("0.000") : ""));
                Snap(dir, $"pop_{(zh ? "zh" : "en")}_{at:0.00}.png");
            }
            return log.ToString();
        }

        /// 一只固定不动的手（测试用）：按在规则平面 (x, z) 上方 h 高处
        class FixedHand : IHands
        {
            public float x, z, h = 0.05f; public bool active;
            public void Poll(CCGame g, float dt) { g.sim.SetHands(new HandInput { x = x, z = z, h = h, active = active }); }
        }

        /// 手势教学逐帧：第 level 关（1 平掌 / 2 捏灯 / 4 拎车）清掉“已学会”，进入游戏后按 times 各拍一张；
        /// 再模拟做对动作（挡车 / 换灯 / 拎起再放下），拍“对！”和收起，返回每一步教学是否还在
        public static string CoachFrames(string dir, int level, string times, bool zh = true)
        {
            CCCoach.ResetAll();
            Setup(zh);
            var g = flow.game; g.autoBot = false; g.bot = (s, d, m) => { };
            var hand = new FixedHand(); g.hands = hand;
            flow.StartLevel(level);
            float step = 1 / 60f;
            var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
            void Step() { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); foreach (var p in Object.FindObjectsByType<GraffitiPop>(FindObjectsInactive.Exclude)) p.Tick(step); }
            for (float t = 0; t < 10 && flow.mode != CCFlow.Mode.Play; t += step) Step();
            var log = new System.Text.StringBuilder($"进入游戏，教学 {(flow.coach.Active ? "出现" : "没出现")}\n");
            float done = 0; string L = zh ? "zh" : "en";
            foreach (var ts in times.Split(','))
            {
                float at = float.Parse(ts);
                while (done < at) { Step(); done += step; }
                Snap(dir, $"coach_l{level}_{L}_{at:0.00}.png");
            }
            // 做对动作
            var sim = g.sim;
            if (level == 1) { var b = sim.net.boxes.First(x => x.Key == "A:N"); hand.x = b.cx; hand.z = b.cz; hand.active = true; }
            else if (level == 2) sim.ToggleLight(sim.net.nodes.Keys.First());
            else
            {
                Car c = null;
                for (float t = 0; t < 20 && c == null; t += step) { Step(); c = sim.cars.FirstOrDefault(x => x.state == "drive"); }
                if (c != null) { sim.LiftCar(c.id); for (int i = 0; i < 30; i++) Step(); Snap(dir, $"coach_l{level}_{L}_lifted.png"); var q = sim.CarPos(c); sim.DropCar(c.id, q.x, q.z, true); }
            }
            for (int i = 0; i < 24; i++) Step();
            Snap(dir, $"coach_l{level}_{L}_done.png");
            log.AppendLine($"做对后 0.4 秒：教学 {(flow.coach.Active ? "还在（显示“对！”）" : "已收")}");
            for (int i = 0; i < 90; i++) Step();
            log.AppendLine($"做对后 1.9 秒：教学 {(flow.coach.Active ? "还在" : "已收")}，已记住 {CCCoach.Learned(level == 1 ? "palm" : level == 2 ? "pinch" : "lift")}");
            return log.ToString();
        }

        /// 撞车逐帧：第 level 关不操作，等第一次撞车那一刻，按 times 秒各拍一张（玩家视角）；返回每一刻吊钩 / 云 / 撞坏的车的高度
        public static string CrashFrames(string dir, int level, string times, bool zh = true) => CrashFrames(dir, level, times, zh, false);

        /// close = true：教学先标成已学会（不挡画面），相机凑到撞点斜上方 35 cm 拍特写
        public static string CrashFrames(string dir, int level, string times, bool zh, bool close)
        {
            Setup(zh);
            var g = flow.game; g.autoBot = false; g.bot = (s, d, m) => { };
            if (close) foreach (var k in new[] { "palm", "pinch", "lift" }) PlayerPrefs.SetInt("cc_coach_" + k, 1);
            flow.StartLevel(level);
            float step = 1 / 60f;
            var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
            void Step() { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); foreach (var p in Object.FindObjectsByType<GraffitiPop>(FindObjectsInactive.Exclude)) p.Tick(step); }
            bool hit = false;
            for (float t = 0; t < 120 && !hit; t += step) { Step(); hit = g.sim != null && g.sim.crashes > 0; }
            if (!hit) return "120 秒内没撞车";
            if (close)
            {
                var wr = g.cars.GetComponentsInChildren<Transform>().Where(x => x.parent == g.cars.transform && x.name.StartsWith("Car")).ToList();
                var c = Vector3.zero; foreach (var w in wr) c += w.position; if (wr.Count > 0) c /= wr.Count;
                eye.position = c + new Vector3(0.0f, 0.24f, -0.26f); eye.rotation = Quaternion.LookRotation(c + Vector3.up * 0.03f - eye.position);
            }
            var log = new System.Text.StringBuilder();
            float done = 0;
            foreach (var ts in times.Split(','))
            {
                float at = float.Parse(ts);
                while (done < at) { Step(); done += step; }
                var hooks = g.cars.GetComponentsInChildren<Transform>().Where(x => x.name == "TowHook").ToList();
                var wrecks = g.cars.GetComponentsInChildren<Transform>().Where(x => x.parent == g.cars.transform && x.name.StartsWith("Car")).ToList();
                float y0 = g.city.transform.TransformPoint(new Vector3(0, CityBuilder.Y0, 0)).y;
                log.AppendLine($"+{at:0.00}s 吊钩 {hooks.Count} 云 {g.cars.GetComponentsInChildren<Transform>().Count(x => x.name == "TowCloud")} 车 {wrecks.Count}，最低车离路面 " + (wrecks.Count > 0 ? (wrecks.Min(w => w.position.y) - y0).ToString("0.000") : "-"));
                Snap(dir, $"crash_{at:0.00}.png");
            }
            return log.ToString();
        }

        /// 纸片天空：第 level 关进入游戏后把时间跳到 frac（0–1）的进度，再走 1.5 秒（换太阳 / 月亮要 0.65 秒），从玩家眼睛拍
        public static string SkyShot(string dir, int level, float frac, bool zh = true)
        {
            Setup(zh);
            var g = flow.game; g.autoBot = true;
            flow.StartLevel(level);
            float step = 1 / 60f;
            var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
            void Step() { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); }
            for (float t = 0; t < 10 && flow.mode != CCFlow.Mode.Play; t += step) Step();
            for (int i = 0; i < 60; i++) Step();
            g.sim.t = g.sim.level.time * frac;
            for (int i = 0; i < 90; i++) Step();
            string name = $"sky_l{level}_{frac:0.00}.png";
            Snap(dir, name);
            return $"{name} 模式 {flow.mode} 入夜 {g.fx.night:0.00}";
        }

        /// 桌子方案（头显里才走 CCXRBoot，这里在编辑器摆出来看）：mode = stand / board / real。
        /// 藏起试玩场景的桌子、铺一块地面；board / real 放一张灰色替身桌代表扫描到的真实桌子。
        /// times：开局后的时间点（秒），每个时间点从斜侧后方拍一张看搭台过程；最后从玩家眼睛（站着，眼高 1.62 m）拍一张。
        public static string TableShot(string dir, int level, string mode, string times)
        {
            Setup(true);
            var g = flow.game; g.autoBot = false;
            var old = GameObject.Find("Table"); if (old) old.SetActive(false);
            Material Mat(Color c) { var m = new Material(Shader.Find("Universal Render Pipeline/Lit")); m.color = c; m.SetFloat("_Smoothness", 0.1f); return m; }
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.name = "ShotFloor";
            floor.transform.localScale = Vector3.one * 0.6f; floor.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.55f, 0.52f, 0.5f));
            var lv = Levels.All.Find(l => l.id == level) ?? Levels.All[0];
            var (bw, bd) = TablePlan.BoardSize(lv.map.bx, lv.map.bz);
            RealTable? real = null;
            if (mode == "board") real = new RealTable { w = (bw + 0.02f) * 0.8f, d = (bd + 0.02f) * 0.75f, h = 0.74f, dist = 0.5f };
            if (mode == "real") real = new RealTable { w = bw + 0.3f, d = bd + 0.2f, h = 0.74f, dist = 0.5f };
            var plan = TablePlan.Choose(real, lv.map.bx, lv.map.bz, 1.62f);
            if (real != null)
            {
                var desk = GameObject.CreatePrimitive(PrimitiveType.Cube); desk.name = "ShotRealDesk";
                desk.transform.localScale = new Vector3(real.Value.w, real.Value.h, real.Value.d);
                desk.transform.position = new Vector3(0, real.Value.h / 2, 0);
                desk.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.35f, 0.36f, 0.4f));
            }
            var rig = new GameObject("ShotTableRig").AddComponent<CCTableRig>(); rig.kit = flow.kit; rig.tableTop = g.tableTop;
            flow.onLevel = _ => { rig.Apply(plan, Vector3.zero, 0, Vector3.forward, g.LeaveWait); flow.cityWait = rig.CityWait; };
            var playerEye = new Vector3(0, 1.62f, -(0.22f + plan.d / 2));
            eye.position = playerEye; eye.rotation = Quaternion.Euler(42, 0, 0);
            flow.StartLevel(level);
            float step = 1 / 60f, now = 0;
            var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
            var log = new System.Text.StringBuilder($"第 {level} 关 方案 {plan.mode}：台面 {plan.top:0.00} m，板 {plan.w:0.00}×{plan.d:0.00}，城市底板 {bw:0.00}×{bd:0.00}\n");
            var side = new Vector3(1.5f, 1.35f, -1.7f); var look = Quaternion.LookRotation(new Vector3(0, plan.top * 0.6f, 0) - side);
            foreach (var s in times.Split(','))
            {
                float at = float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
                while (now < at) { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); rig.Tick(step); now += step; }
                string name = $"table_{plan.mode}_l{level}_{at:0.00}.png"; Snap(dir, name, side, look); log.AppendLine(name);
            }
            for (int i = 0; i < 120; i++) { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); rig.Tick(step); }
            string en = $"table_{plan.mode}_l{level}_eye.png"; Snap(dir, en, playerEye, eye.rotation); log.AppendLine(en + "  模式 " + flow.mode);
            return log.ToString();
        }

        /// 换关 / 回标题的过程：虚拟工作台（stand）上打第 from 关 3 秒 → 切到第 to 关（to = 0 回标题），
        /// times：切换后的时间点，每个时间点从斜侧后方拍一张（看旧城市离场 → 旧台子收 → 新台子搭 → 新城市长）。
        public static string TransitionShot(string dir, int from, int to, string times)
        {
            Setup(true);
            var g = flow.game; g.autoBot = true;
            var old = GameObject.Find("Table"); if (old) old.SetActive(false);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.name = "ShotFloor"; floor.transform.localScale = Vector3.one * 0.6f;
            var fm = new Material(Shader.Find("Universal Render Pipeline/Lit")); fm.color = new Color(0.55f, 0.52f, 0.5f); floor.GetComponent<Renderer>().sharedMaterial = fm;
            var rig = new GameObject("ShotTableRig").AddComponent<CCTableRig>(); rig.kit = flow.kit; rig.tableTop = g.tableTop;
            var log = new System.Text.StringBuilder();
            flow.onLevel = lv =>
            {
                var plan = TablePlan.Choose(null, lv.map.bx, lv.map.bz, 1.62f);
                rig.Apply(plan, Vector3.zero, 0, Vector3.forward, g.LeaveWait); flow.cityWait = rig.CityWait;
                log.AppendLine($"第 {lv.id} 关：台子 {plan.w:0.00}×{plan.d:0.00}，旧城市还要 {g.LeaveWait:0.00} s，新城市等 {rig.CityWait:0.00} s");
            };
            flow.onNoLevel = () => rig.Leave(g.LeaveWait);
            float step = 1 / 60f;
            void Step() { var grow = g.city ? g.city.GetComponent<CityGrow>() : null; if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); rig.Tick(step); }
            flow.StartLevel(from);
            for (float t = 0; t < 6; t += step) Step();
            if (to > 0) flow.StartLevel(to); else flow.ToTitle();
            var side = new Vector3(1.5f, 1.35f, -1.7f); var look = Quaternion.LookRotation(new Vector3(0, 0.5f, 0) - side);
            float now = 0;
            foreach (var s in times.Split(','))
            {
                float at = float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
                while (now < at) { Step(); now += step; }
                string name = $"trans_{from}to{to}_{at:0.00}.png"; Snap(dir, name, side, look); log.AppendLine(name);
            }
            log.AppendLine("模式 " + flow.mode + "，场景里剩的离场城市 " + Object.FindObjectsByType<CityLeave>(FindObjectsSortMode.None).Length + "，台子方案 " + rig.Mode);
            return log.ToString();
        }

        /// 性能巡检（头显帧率风险）：第 level 关自动打 seconds 秒（路上有车）后，从玩家眼睛按头显视场角 fov（竖直方向）估算每帧真正画的量：
        /// LOD 组按 Unity 的公式选级（包围尺寸 ÷ (2·距离·tan(fov/2)) × lodBias），不在 LOD 组里的渲染器全算；
        /// 绘制调用 = 渲染器的子网格数之和（没算合批，SRP Batcher 只省 CPU 设置开销，不省调用次数）；投影物体会在阴影图里再画一遍。
        public static string Perf(int level, float seconds, float fov = 95f)
        {
            Setup(true);
            var g = flow.game; g.autoBot = true;
            flow.StartLevel(level);
            float step = 1 / 60f;
            var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
            for (float t = 0; t < seconds; t += step) { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); }
            var cam = eye.position;
            float tanHalf = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            var counted = new HashSet<Renderer>(); var inLod = new HashSet<Renderer>();
            var lodPick = new int[4]; int lodCulled = 0;
            foreach (var lg in Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                if (!lg.enabled || !lg.gameObject.activeInHierarchy) continue;
                var lods = lg.GetLODs();
                foreach (var l in lods) foreach (var r in l.renderers) if (r) inLod.Add(r);
                var ls = lg.transform.lossyScale;
                float size = lg.size * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
                float dist = Vector3.Distance(cam, lg.transform.TransformPoint(lg.localReferencePoint));
                float h = size / (2 * Mathf.Max(0.01f, dist) * tanHalf) * QualitySettings.lodBias;
                int pick = -1;
                for (int i = 0; i < lods.Length; i++) if (h >= lods[i].screenRelativeTransitionHeight) { pick = i; break; }
                if (pick < 0) { lodCulled++; continue; }
                lodPick[Mathf.Min(3, pick)]++;
                foreach (var r in lods[pick].renderers) if (r) counted.Add(r);
            }
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.gameObject.activeInHierarchy && !inLod.Contains(r) && !(r is ParticleSystemRenderer)) counted.Add(r);
            long tris = 0, shadowTris = 0; int draws = 0, shadowDraws = 0, carDraws = 0; long carTris = 0;
            var mats = new HashSet<Material>(); var shaders = new HashSet<Shader>();
            var byGroup = new Dictionary<string, (int n, long tri)>();
            foreach (var r in counted)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                Mesh m = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (m == null) continue;
                long tri = 0; for (int s = 0; s < m.subMeshCount; s++) tri += m.GetIndexCount(s) / 3;
                int sub = Mathf.Max(m.subMeshCount, r.sharedMaterials.Length);
                bool shadowOnly = r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;   // 阴影替身：只在阴影图里画
                if (!shadowOnly) { tris += tri; draws += sub; }
                if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) { shadowTris += tri; shadowDraws += sub; }
                if (shadowOnly) continue;
                foreach (var mt in r.sharedMaterials) if (mt) { mats.Add(mt); if (mt.shader) shaders.Add(mt.shader); }
                // 按城市根下的分组归类（Buildings / Street / Cars …）
                string grp = "其它"; var tr = r.transform;
                while (tr != null) { if (tr.parent != null && tr.parent.GetComponent<CityView>() != null) { grp = tr.name; break; } tr = tr.parent; }
                if (grp == "Cars") { carDraws += sub; carTris += tri; }
                byGroup.TryGetValue(grp, out var v); byGroup[grp] = (v.n + sub, v.tri + tri);
            }
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"第 {level} 关 {seconds:0} 秒，路上车 {g.sim.cars.Count} 辆，视场 {fov}°，lodBias {QualitySettings.lodBias}");
            sb.AppendLine($"每帧（单眼）：三角面 {tris / 1000f:0.0} k，绘制调用 {draws}；阴影图再画 {shadowDraws} 次 / {shadowTris / 1000f:0.0} k 面");
            sb.AppendLine($"材质 {mats.Count} 种，着色器 {shaders.Count} 种：" + string.Join("、", shaders.Select(s => s.name).Distinct().Take(12)));
            sb.AppendLine($"LOD 选级：LOD0 {lodPick[0]}，LOD1 {lodPick[1]}，LOD2 {lodPick[2]}，更低 {lodPick[3]}，剔除 {lodCulled}");
            foreach (var kv in byGroup.OrderByDescending(k => k.Value.tri)) sb.AppendLine($"  {kv.Key}：调用 {kv.Value.n}，面 {kv.Value.tri / 1000f:0.0} k");
            return sb.ToString();
        }

        /// 纸片排字边距巡检（11-27）：场景里每段写在纸上的字（InkSpace 下的 TextMeshPro），
        /// 把字块外框（含倾斜）换算到纸片坐标，量它离纸片可写区（PaperSafe）四边的距离（毫米），出界 / 小于 minMm 都报。
        public static string InkAudit(float minMm = 2f)
        {
            var sb = new System.Text.StringBuilder(); int n = 0, bad = 0;
            foreach (var sp in Object.FindObjectsByType<InkSpace>())
            {
                if (!sp.paper || !sp.gameObject.activeInHierarchy) continue;
                var pt = sp.paper.transform; float w = pt.localScale.x, h = pt.localScale.y;
                var uv = PaperSafe.Of(sp.tex);
                var safe = Rect.MinMaxRect((uv.xMin - 0.5f) * w, (uv.yMin - 0.5f) * h, (uv.xMax - 0.5f) * w, (uv.yMax - 0.5f) * h);
                foreach (var t in sp.GetComponentsInChildren<TMPro.TextMeshPro>())
                {
                    t.ForceMeshUpdate();
                    var b = t.textBounds; float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                    foreach (var c in new[] { new Vector3(b.min.x, b.min.y), new Vector3(b.max.x, b.min.y), new Vector3(b.min.x, b.max.y), new Vector3(b.max.x, b.max.y) })
                    {
                        var p = sp.transform.InverseTransformPoint(t.transform.TransformPoint(c));
                        x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                    }
                    float l = (x0 - safe.xMin) * 1000, r = (safe.xMax - x1) * 1000, d = (y0 - safe.yMin) * 1000, u = (safe.yMax - y1) * 1000;
                    float mn = Mathf.Min(l, r, d, u); n++;
                    bool ok = mn >= minMm; if (!ok) bad++;
                    string txt = t.text.Replace("\n", "/"); if (txt.Length > 16) txt = txt.Substring(0, 16) + "…";
                    sb.AppendLine($"{(ok ? "通过" : "失败")} {sp.tex,-14} 「{txt}」 左 {l:0.0} 右 {r:0.0} 下 {d:0.0} 上 {u:0.0} mm  字号 {t.fontSize:0.000}  左右差 {Mathf.Abs(l - r):0.0} 上下差 {Mathf.Abs(d - u):0.0}");
                }
            }
            return $"纸片排字 {n} 段，边距不足 {minMm} mm 或出界 {bad} 段\n" + sb;
        }

        /// 所有纸上文字的画面走一遍再巡检：12 关开局说明 + 游戏中关卡标签、胜 / 负结算、三种手势教学（含拎车第二步），中英各一遍
        public static string InkAuditAll(float minMm = 2f)
        {
            var sb = new System.Text.StringBuilder(); int bad = 0;
            void Take(string what) { var r = InkAudit(minMm); var head = r.Split('\n')[0]; int k = int.Parse(System.Text.RegularExpressions.Regex.Match(head, @"出界 (\d+)").Groups[1].Value); bad += k; sb.AppendLine($"== {what}：{head}"); foreach (var l in r.Split('\n').Skip(1)) if (l.StartsWith("失败")) sb.AppendLine("   " + l); }
            float step = 1 / 60f;
            foreach (var zh in new[] { true, false })
            {
                string L = zh ? "中" : "英";
                for (int lv = 1; lv <= 12; lv++)
                {
                    Setup(zh); var g = flow.game; g.autoBot = false; g.bot = (s, d, m) => { };
                    CCCoach.ResetAll();
                    flow.StartLevel(lv);
                    var grow = g.city ? g.city.GetComponent<CityGrow>() : null;
                    for (float t = 0; t < 0.6f; t += step) { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); }
                    Take($"{L} 第{lv}关 开局说明");
                    for (float t = 0; t < 4f && flow.mode != CCFlow.Mode.Play; t += step) { if (grow) grow.Tick(step); flow.Tick(step); g.Tick(step); }
                    for (float t = 0; t < 1.2f; t += step) { flow.Tick(step); g.Tick(step); }
                    Take($"{L} 第{lv}关 游戏中" + (lv == 1 || lv == 2 || lv == 4 ? "（含教学便条）" : ""));
                    if (lv == 4)
                    {
                        // 拎车第二步：“放到空路上，再松手”
                        var car = g.sim.cars.FirstOrDefault(c => c.state == "drive");
                        for (int i = 0; i < 600 && car == null; i++) { flow.Tick(step); g.Tick(step); car = g.sim.cars.FirstOrDefault(c => c.state == "drive"); }
                        if (car != null && g.sim.LiftCar(car.id)) { for (int i = 0; i < 6; i++) { flow.Tick(step); g.Tick(step); } Take($"{L} 第4关 拎车第二步"); }
                    }
                }
                foreach (var m in new[] { "result_win", "result_lose" }) { Screen("/tmp/cc_dbg/inkaudit", m, 3f, zh, 4); Take($"{L} {m}"); }
            }
            return $"排字巡检：不合格 {bad} 段\n" + sb;
        }

        /// 开局说明视觉居中巡检（11-27 用户：字排得偏下）：关卡名可见部分 + 提示字形外框的并集，中心离黄纸可写区中心多少毫米；
        /// 同时查整体是否在可写区里（四边余量）。中英 × 12 关。
        public static string IntroBalance(float maxOffMm = 3f)
        {
            var sb = new System.Text.StringBuilder(); int bad = 0;
            foreach (var zh in new[] { true, false })
                for (int lv = 1; lv <= 12; lv++)
                {
                    Setup(zh); flow.StartLevel(lv);
                    for (int i = 0; i < 36; i++) { flow.Tick(1 / 60f); flow.game.Tick(1 / 60f); }
                    var intro = GameObject.Find("HUD_Intro"); if (!intro) { sb.AppendLine($"{(zh ? "中" : "英")} {lv} 没有开局说明"); bad++; continue; }
                    var paper = intro.transform.Cast<Transform>().First(t => t.name == "hud_p_yellow");
                    var name = intro.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("hud_name_"));
                    var tip = intro.GetComponentsInChildren<TMPro.TextMeshPro>().First(t => t.name == "Tip");
                    Vector3 P(Vector3 world) => Quaternion.Inverse(paper.localRotation) * (paper.parent.InverseTransformPoint(world) - paper.localPosition);
                    float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                    void Add(Vector3 p) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y); }
                    tip.ForceMeshUpdate(); var b = tip.textBounds;
                    foreach (var c in new[] { new Vector3(b.min.x, b.min.y), new Vector3(b.max.x, b.min.y), new Vector3(b.min.x, b.max.y), new Vector3(b.max.x, b.max.y) }) Add(P(tip.transform.TransformPoint(c)));
                    if (name) { float vy = zh ? 0.42f : 0.36f; foreach (var c in new[] { new Vector3(-0.45f, -vy), new Vector3(0.45f, -vy), new Vector3(-0.45f, vy), new Vector3(0.45f, vy) }) Add(P(name.TransformPoint(c))); }
                    float w = paper.localScale.x, h = paper.localScale.y; var uv = PaperSafe.Of("hud_p_yellow");
                    var safe = Rect.MinMaxRect((uv.xMin - 0.5f) * w, (uv.yMin - 0.5f) * h, (uv.xMax - 0.5f) * w, (uv.yMax - 0.5f) * h);
                    float offX = ((x0 + x1) / 2 - safe.center.x) * 1000, offY = ((y0 + y1) / 2 - safe.center.y) * 1000;
                    float l = (x0 - safe.xMin) * 1000, r = (safe.xMax - x1) * 1000, d = (y0 - safe.yMin) * 1000, u = (safe.yMax - y1) * 1000;
                    bool ok = Mathf.Abs(offX) <= maxOffMm && Mathf.Abs(offY) <= maxOffMm && Mathf.Min(l, r, d, u) >= 3; if (!ok) bad++;
                    sb.AppendLine($"{(ok ? "通过" : "失败")} {(zh ? "中" : "英")} 第{lv}关 整体中心偏移 横 {offX:+0.0;-0.0} 竖 {offY:+0.0;-0.0} mm  余量 左 {l:0} 右 {r:0} 下 {d:0} 上 {u:0} mm");
                }
            return $"开局说明视觉居中：不合格 {bad} / 24\n" + sb;
        }

        static void Snap(string dir, string name) => Snap(dir, name, eye.position, eye.rotation);

        static void Snap(string dir, string name, Vector3 pos, Quaternion rot)

        {
            var camGO = new GameObject("SnapCam"); var cam = camGO.AddComponent<Camera>();
            cam.fieldOfView = 55; cam.nearClipPlane = 0.02f; cam.farClipPlane = 20;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.42f, 0.38f, 0.36f);
            var urp = camGO.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? camGO.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;
            cam.transform.position = pos; cam.transform.rotation = rot;
            const int W = 1600, H = 1000;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            Directory.CreateDirectory(dir); File.WriteAllBytes(Path.Combine(dir, name), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGO);
        }

        /// 功能自检：每个按钮按下去走到哪；语言来回切；返回原样
        public static string Check()
        {
            var sb = new System.Text.StringBuilder();
            void Expect(string what, bool ok) { sb.AppendLine((ok ? "通过 " : "失败 ") + what); }
            Setup(true); var m = flow.titleMenu; m.Advance(2);
            Expect("打开后是标题模式", flow.mode == CCFlow.Mode.Title && m.IsOpen);
            Expect("旧墙已不存在", GameObject.Find("GraffitiWall") == null);
            m.DebugPress("play"); m.Advance(1.2f);
            Expect("开始游戏 → 开局（第 " + (flow.game.sim != null ? flow.game.sim.level.id : 0) + " 关）", flow.mode == CCFlow.Mode.Intro && !m.IsOpen);
            Setup(true); m = flow.titleMenu; m.Advance(2);
            m.DebugPress("levels"); m.Advance(1.2f);
            Expect("选择关卡 → 选关页（12 张卡 + 返回）", flow.mode == CCFlow.Mode.Select && m.Has("lv1") && m.Has("lv12") && m.Has("back_btn") && !m.Has("play"));
            m.DebugPress("lv3"); m.Advance(1.2f);
            Expect("点第 3 关卡片 → 开第 3 关", flow.mode == CCFlow.Mode.Intro && flow.game.sim != null && flow.game.sim.level.id == 3);
            Setup(true); m = flow.titleMenu; m.Advance(2); m.DebugPress("levels"); m.Advance(1.2f);
            m.DebugPress("back_btn"); m.Advance(1.2f);
            Expect("选关页 返回 → 开始界面", flow.mode == CCFlow.Mode.Title && m.Has("play"));
            Setup(true); m = flow.titleMenu; m.Advance(2);
            m.DebugPress("settings"); m.Advance(1.2f);
            Expect("设置 → 出现语言按钮", m.Has("lang_zh") && m.Has("lang_en") && m.Has("back_btn") && !m.Has("play"));
            m.DebugPress("lang_en"); m.Advance(1.2f);
            Expect("点 ENGLISH → 切成英文，标题换成英文", !CCLang.Zh && m.TexOf("title") == "menu_title_en" && m.TexOf("logo") == "menu_logo_en");
            m.DebugPress("lang_zh"); m.Advance(1.2f);
            Expect("点 中文 → 切回中文", CCLang.Zh && m.TexOf("title") == "menu_title_zh" && m.TexOf("logo") == "menu_logo_zh");
            m.DebugPress("back_btn"); m.Advance(1.2f);
            Expect("返回 → 四个主按钮回来", m.Has("play") && m.Has("levels") && m.Has("settings") && m.Has("quit") && !m.Has("lang_zh"));
            Expect("没有重复的件", m.CountDup() == 0);
            return sb.ToString();
        }

        /// 逐帧：出场 / 收起过程，每个时刻一张（玩家视角）
        public static string Frames(string dir, string times, bool closeAfter)
        {
            var log = new System.Text.StringBuilder();
            foreach (var ts in times.Split(','))
            {
                float t = float.Parse(ts);
                log.AppendLine(closeAfter ? Shoot(dir, 2f, 0, "", true, "levels", t) : Shoot(dir, t, 0, "", true));
            }
            return log.ToString();
        }

        /// seconds：出场后推进多久；yaw：机位绕菜单转多少度（0 = 玩家眼睛）；hover：让哪个按钮处于被看着的状态
        public static string Shoot(string dir, float seconds = 2f, float yaw = 0, string hover = "", bool zhOverride = true, string press = "", float afterPress = 0)
        {
            Setup(zhOverride);
            var menu = flow.titleMenu;
            menu.Advance(seconds);
            if (!string.IsNullOrEmpty(press)) { var r = menu.DebugPress(press); menu.Advance(afterPress); }
            if (!string.IsNullOrEmpty(hover)) { menu.DebugHover(hover); menu.Advance(0.4f); menu.DebugHover(hover); }
            var table = GameObject.Find("Table"); if (table) table.SetActive(false);

            var center = menu.transform.Find("MenuRoot").position;
            var camGO = new GameObject("MenuCam");
            var cam = camGO.AddComponent<Camera>();
            cam.fieldOfView = 50; cam.nearClipPlane = 0.02f; cam.farClipPlane = 20;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            var urp = camGO.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? camGO.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;
            var off = eye.position - center;
            cam.transform.position = center + Quaternion.Euler(0, yaw, 0) * off;
            cam.transform.LookAt(center);
            const int W = 1600, H = 1200;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.ARGB32, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            Directory.CreateDirectory(dir);
            string name = $"menu_{(zhOverride ? "zh" : "en")}_y{yaw:0}{(hover != "" ? "_h" + hover : "")}{(press != "" ? "_p" + press + $"{afterPress:0.00}" : "")}_t{seconds:0.00}.png";
            File.WriteAllBytes(Path.Combine(dir, name), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGO);
            if (table) table.SetActive(true);
            return "已存 " + name;
        }
    }
}
