using System.Collections.Generic;
// 界面公共件（全部做成场景里的实物，见用户偏好：界面不要玻璃牌 / 发光描边）：
//   CCLang：中英切换（默认按系统语言），T(中, 英)
//   StickerButton：贴在桌上 / 墙上的模切贴纸按钮。捏（头显）或点（编辑器鼠标）触发；手靠近时贴纸翘起来一点、按下压扁
//   Sprite：一张贴图的四边形（Sticker 着色器，可以“喷出来”）
//   Label：TextMeshPro 文字（中文用站酷快乐体，英文用 Bungee），有粗描边
using System;
using TMPro;
using UnityEngine;

namespace CrossingChief
{
    public static class CCLang
    {
        static int zh = -1;
        public static bool Zh { get { if (zh < 0) zh = Application.systemLanguage == SystemLanguage.Chinese || Application.systemLanguage == SystemLanguage.ChineseSimplified || Application.systemLanguage == SystemLanguage.ChineseTraditional ? 1 : 0; return zh == 1; } set => zh = value ? 1 : 0; }
        public static string T(string c, string e) => Zh ? c : e;
        public static string T(string[] pair) => pair == null ? "" : Zh ? pair[0] : pair[Math.Min(1, pair.Length - 1)];
    }

    public static class UIK
    {
        public static Shader sticker;
        public static TMP_FontAsset fontZh, fontEn;

        /// 一张贴图的四边形；width 是宽（米），高按贴图比例
        public static MeshRenderer Sprite(Transform parent, string name, Texture2D tex, Vector3 localPos, float width, Quaternion? localRot = null, int queue = 3050)
        {
            var q = Util.Prim(PrimitiveType.Quad);
            q.name = name; q.transform.SetParent(parent, false); q.transform.localPosition = localPos;
            q.transform.localRotation = localRot ?? Quaternion.identity;
            float aspect = tex ? (float)tex.width / tex.height : 1;
            q.transform.localScale = new Vector3(width, width / aspect, 1);
            if (sticker == null) sticker = Shader.Find("CrossingChief/Sticker");   // 11-26：播放时出现过静态引用为空、整组纸片建不出来（中间一块灰板）
            var m = new Material(sticker); if (tex) m.SetTexture("_BaseMap", tex); m.renderQueue = queue;
            var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        /// 平放在桌上、字头朝玩家（实测：绕 X 转 +90° 后从前上方看字是正的；再绕 Y 转 180° 反而倒过来）
        public static Quaternion Flat(float roll = 0) => Quaternion.Euler(90, 0, roll);
        /// 立在墙上、朝向玩家。TextMeshPro 和 Quad 一样，不转时就是从 −Z（玩家这边）看是正字；
        /// 11-25 实测：原来转 180° 的写法让墙上计分板和结算战绩全部镜像
        public static Quaternion Upright(float roll = 0) => Quaternion.Euler(0, 0, roll);

        public static TextMeshPro Label(Transform parent, string name, string text, Vector3 localPos, float size, Color color, Quaternion? localRot = null, TextAlignmentOptions align = TextAlignmentOptions.Center, float width = 0.6f)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = localPos; go.transform.localRotation = localRot ?? Quaternion.identity;
            var t = go.AddComponent<TextMeshPro>();
            t.font = CCLang.Zh ? fontZh : fontEn; t.fontSize = size; t.color = color; t.alignment = align; t.text = text;
            t.rectTransform.sizeDelta = new Vector2(width, 0.2f); t.enableWordWrapping = true;
            t.outlineWidth = 0.3f; t.outlineColor = new Color32(34, 18, 48, 255);
            t.fontMaterial.EnableKeyword("OUTLINE_ON");
            // 朝向由调用方给（墙上用 UIK.Upright()，桌上用 UIK.Flat() 或跟随贴纸的 identity）
            return t;
        }
        public static TMP_FontAsset noteZh, noteEn;

        /// 便条字：手写体、深色墨水、不描边、靠左、限宽自动换行；排在纸片上时 width 要扣掉纸的边距
        public static TextMeshPro Note(Transform parent, string name, string text, Vector3 localPos, float size, float width, float height, float roll = 0)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = localPos; go.transform.localRotation = Quaternion.Euler(0, 0, roll);
            var t = go.AddComponent<TextMeshPro>();
            t.font = CCLang.Zh ? (noteZh ? noteZh : fontZh) : (noteEn ? noteEn : fontEn);
            t.fontSize = size; t.color = new Color(0.13f, 0.09f, 0.18f); t.alignment = TextAlignmentOptions.TopLeft; t.text = text;
            t.rectTransform.sizeDelta = new Vector2(width, height); t.enableWordWrapping = true;
            t.enableAutoSizing = true; t.fontSizeMin = size * 0.5f; t.fontSizeMax = size;
            t.lineSpacing = CCLang.Zh ? 8 : -6; t.characterSpacing = CCLang.Zh ? 2 : 0;
            t.outlineWidth = 0;
            t.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, 0.18f);   // 手写体笔画细，压在纸片上发灰 → 加粗一点，像马克笔写的
            t.fontMaterial.renderQueue = 3140;
            return t;
        }

        /// 排字（11-27 用户：便条上的字伸出纸面、边距不够）：把一段字整块放进矩形 r（space 的局部坐标，米；space 必须是等比缩放）。
        /// 先按 maxSize 量，整块（含 roll 倾斜后的外框）放不下就逐步缩字号；字块中心 = 矩形中心，四周至少留 margin。
        /// 多行时各行左对齐（像手写便条），但整块在纸上居中；单行居中。不自动换行——换行由文案里的 \n 决定。
        public static string lastFit = "";
        // 排字结果缓存（11-27 掉帧巡检）：同一段字、同一块区域、同样参数排出来一定一样（开局提示、按钮字、结算便条每次都一样），
        // 第一次排完记下最终的 文字（可能插了换行）/ 字号 / 是否自动换行 / 排字框宽 / 位置，之后直接套用，不再反复试排。
        struct Fit { public string text; public float size, boxW; public bool wrap; public Vector3 pos; }
        static readonly Dictionary<string, Fit> fitCache = new Dictionary<string, Fit>();
        public static int FitHits, FitMiss;
        static readonly System.Text.StringBuilder fitKey = new System.Text.StringBuilder();

        public static void FitIn(TextMeshPro t, Transform space, Rect r, float z, float maxSize, float margin, bool leftLines, float roll, bool wrap = false, int depth = 0)
        {
            string key = null;
            if (depth == 0)
            {
                fitKey.Clear();
                fitKey.Append(t.font ? t.font.name : "").Append('|').Append(t.characterSpacing).Append('|').Append(t.lineSpacing).Append('|')
                      .Append(r.x.ToString("R")).Append(',').Append(r.y.ToString("R")).Append(',').Append(r.width.ToString("R")).Append(',').Append(r.height.ToString("R")).Append('|')
                      .Append(z.ToString("R")).Append('|').Append(maxSize.ToString("R")).Append('|').Append(margin.ToString("R")).Append('|').Append(leftLines).Append('|').Append(roll.ToString("R")).Append('|').Append(wrap).Append('|').Append(t.text);
                key = fitKey.ToString();
                if (fitCache.TryGetValue(key, out var hit))
                {
                    FitHits++;
                    t.transform.SetParent(space, false); t.transform.localScale = Vector3.one;
                    t.enableAutoSizing = false;
                    t.alignment = leftLines ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
                    t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    t.text = hit.text; t.fontSize = hit.size; t.enableWordWrapping = hit.wrap;
                    t.rectTransform.sizeDelta = new Vector2(hit.boxW, 1000);
                    t.transform.localRotation = Quaternion.Euler(0, 0, roll);
                    t.transform.localPosition = hit.pos;
                    return;
                }
                FitMiss++;
            }
            FitInRaw(t, space, r, z, maxSize, margin, leftLines, roll, wrap, depth);
            if (key != null) fitCache[key] = new Fit { text = t.text, size = t.fontSize, wrap = t.enableWordWrapping, boxW = t.rectTransform.sizeDelta.x, pos = t.transform.localPosition };
        }

        static void FitInRaw(TextMeshPro t, Transform space, Rect r, float z, float maxSize, float margin, bool leftLines, float roll, bool wrap, int depth)
        {
            t.transform.SetParent(space, false);
            t.transform.localScale = Vector3.one;
            t.enableAutoSizing = false;
            t.alignment = leftLines ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
            t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            float aw = Mathf.Max(0.001f, r.width - 2 * margin), ah = Mathf.Max(0.001f, r.height - 2 * margin);
            float c = Mathf.Abs(Mathf.Cos(roll * Mathf.Deg2Rad)), s = Mathf.Abs(Mathf.Sin(roll * Mathf.Deg2Rad));
            float boxW = aw * 0.97f;                                  // 倾斜后外框 = w·cos + h·sin：排字宽度先扣一点
            bool Fits(Vector2 p) => p.x * c + p.y * s <= aw && p.x * s + p.y * c <= ah;
            // 行宽用 lineInfo.length（这一行字的实际长度）；lineInfo.width 是排字框的宽度，不换行时是 1000（11-27 查出的坑）
            float LongestLine() { float lw = 0; var ti = t.textInfo; for (int k = 0; k < ti.lineCount; k++) lw = Mathf.Max(lw, ti.lineInfo[k].length); return lw; }

            // 量：给定是否自动换行，从 maxSize 往下找能放进去的最大字号
            (float size, Vector2 pref, int lines) Measure(bool autoWrap)
            {
                Vector2 At(float sz)
                {
                    t.fontSize = sz;
                    t.enableWordWrapping = autoWrap;
                    t.rectTransform.sizeDelta = new Vector2(autoWrap ? boxW : 1000, 1000); t.ForceMeshUpdate();
                    return new Vector2(Mathf.Max(LongestLine(), t.textBounds.size.x), Mathf.Max(t.preferredHeight, t.textBounds.size.y));   // 实际渲染的字形外框（行尾全角标点会让 length 偏小）
                }
                // 找最小的 n 使 maxSize·0.96ⁿ 放得下（n ≤ 79）。
                // 11-27 掉帧巡检：原来一档档试，短标签要整段重排四十来次（一段字 1–2 ms）。单行字的外框大致和字号成正比：
                // 先按放不下的比例跳到预计的档位附近，放得下就往回一档档试大，放不下就继续往下 —— 结果和逐档试一样
                int n = 0; var pref = At(maxSize);
                if (!Fits(pref))                                            // 自动换行的字外框和字号不严格成正比，但“跳过去 → 放得下就往回试大”仍然落在同一档
                {
                    float need = Mathf.Min(aw / Mathf.Max(1e-6f, pref.x * c + pref.y * s), ah / Mathf.Max(1e-6f, pref.x * s + pref.y * c));
                    if (need > 0 && need < 1) n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Log(need) / Mathf.Log(0.96f)) - 1, 0, 79);
                    if (n > 0)
                    {
                        pref = At(maxSize * Mathf.Pow(0.96f, n));
                        if (Fits(pref))
                        {
                            while (n > 0) { var up = At(maxSize * Mathf.Pow(0.96f, n - 1)); if (!Fits(up)) break; n--; pref = up; }
                            pref = At(maxSize * Mathf.Pow(0.96f, n));            // 把 TMP 状态恢复到选定的字号
                            return (maxSize * Mathf.Pow(0.96f, n), pref, t.textInfo.lineCount);
                        }
                    }
                }
                while (!Fits(pref) && n < 79) { n++; pref = At(maxSize * Mathf.Pow(0.96f, n)); }
                return (maxSize * Mathf.Pow(0.96f, n), pref, t.textInfo.lineCount);
            }

            string orig = t.text;
            var best = Measure(wrap);
            float wrapW = boxW; bool autoWrapped = wrap;      // 自动换行时最后要保留测量用的宽度，否则收窄后会再折出一行
            if (wrap && best.lines > 1)
            {
                // 中文：优先在标点后断行（不把“大局”“上方”拆开）；字号不小于自动断行的 88% 就用它
                var manual = HasCJK(orig) ? BreakAtPunct(orig, best.lines) : null;
                bool useManual = false;
                if (manual != null)
                {
                    t.text = manual; var m = Measure(false);
                    if (m.size >= best.size * 0.88f) { best = m; useManual = true; autoWrapped = false; } else t.text = orig;
                }
                if (!useManual)
                {
                    // 行长均匀：行数定了，把宽度收到“行数刚好不变”的最窄宽度 —— 不剩孤字单独一行
                    t.fontSize = best.size; t.enableWordWrapping = true;
                    int n = best.lines; float lo = boxW / n, hi = boxW;
                    for (int k = 0; k < 14; k++) { float mid = (lo + hi) / 2; t.rectTransform.sizeDelta = new Vector2(mid, 1000); t.ForceMeshUpdate(); if (t.textInfo.lineCount > n) lo = mid; else hi = mid; }
                    t.rectTransform.sizeDelta = new Vector2(hi, 1000); t.ForceMeshUpdate(); wrapW = hi;
                    best.pref = new Vector2(Mathf.Max(LongestLine(), t.textBounds.size.x), Mathf.Max(t.preferredHeight, t.textBounds.size.y));
                }
            }
            t.fontSize = best.size;
            t.enableWordWrapping = autoWrapped;
            // 不换行：排字框收到最长那一行；自动换行：保留测量时的宽度（行数不变）。居中由下面按字形外框对齐负责
            t.rectTransform.sizeDelta = new Vector2(autoWrapped ? wrapW + 0.001f : best.pref.x * 1.02f + 0.0005f, 1000);
            t.ForceMeshUpdate();
            t.transform.localRotation = Quaternion.Euler(0, 0, roll);
            // 按实际字形外框的中心对齐到可写区中心（量法有偏差也保证真正居中）
            lastFit = $"区 {r.width * 1000:0}×{r.height * 1000:0} mm 边距 {margin * 1000:0.0} 可用高 {ah * 1000:0.0} 测量高 {best.pref.y * 1000:0.0} 测量行 {best.lines} 最终行 {t.textInfo.lineCount} 最终外框高 {t.textBounds.size.y * 1000:0.0} 换行 {autoWrapped}";
            var bc = t.transform.localRotation * (Vector3)(Vector2)t.textBounds.center;
            t.transform.localPosition = new Vector3(r.center.x - bc.x, r.center.y - bc.y, z);
            // 最终以实际渲染为准：字形外框（含倾斜）放不进可用区，就缩 4% 整个重排（TMP 的 preferredHeight 在这里不可靠）
            var fb = t.textBounds.size;
            if (!Fits(new Vector2(fb.x, fb.y)) && depth < 40)
            {
                t.text = orig;
                FitInRaw(t, space, r, z, t.fontSize * 0.96f, margin, leftLines, roll, wrap, depth + 1);
            }
        }

        public static bool HasCJK(string s) { foreach (var ch in s) if (ch >= 0x4E00 && ch <= 0x9FFF) return true; return false; }

        /// 把中文句子在标点后切成 n 行，让最长一行尽量短（候选不够就返回 null）
        public static string BreakAtPunct(string s, int n)
        {
            s = s.Replace("\n", "");
            var cand = new List<int>();
            for (int i = 0; i < s.Length - 1; i++)
            {
                if ("，。！？；：、".IndexOf(s[i]) >= 0) cand.Add(i + 1);
                else if (s[i] == '—' && i + 1 < s.Length && s[i + 1] == '—' && i + 2 < s.Length) { cand.Add(i + 2); i++; }
            }
            if (cand.Count < n - 1) return null;
            int bestMax = int.MaxValue; int[] bestCut = null;
            void Search(int from, int prev, List<int> cut)
            {
                if (cut.Count == n - 1)
                {
                    int mx = 0, p = 0; foreach (var k in cut) { mx = Mathf.Max(mx, k - p); p = k; } mx = Mathf.Max(mx, s.Length - p);
                    if (mx < bestMax) { bestMax = mx; bestCut = cut.ToArray(); }
                    return;
                }
                for (int i = from; i < cand.Count; i++) { if (cand[i] <= prev) continue; cut.Add(cand[i]); Search(i + 1, cand[i], cut); cut.RemoveAt(cut.Count - 1); }
            }
            Search(0, 0, new List<int>());
            if (bestCut == null) return null;
            var sb = new System.Text.StringBuilder(); int q = 0;
            foreach (var k in bestCut) { sb.Append(s, q, k - q).Append('\n'); q = k; }
            sb.Append(s, q, s.Length - q);
            return sb.ToString();
        }

        /// 写在一张纸片上：可写区域 = PaperSafe（贴图不透明区域的最大内接矩形），可再用 uvLimit（UV）收窄；边距 = 可写区较短边的 margin 倍
        public static void FitPaper(TextMeshPro t, MeshRenderer paper, string tex, float maxSize, bool leftLines, float roll, float margin = 0.16f, Rect? uvLimit = null, bool wrap = false)
        {
            var pt = paper.transform;
            string key = "InkSpace_" + paper.name + "_" + pt.GetSiblingIndex();
            var space = pt.parent.Find(key);
            if (space == null)
            {
                space = new GameObject(key).transform; space.SetParent(pt.parent, false);
                space.localPosition = pt.localPosition; space.localRotation = pt.localRotation; space.localScale = Vector3.one;
                var ink = space.gameObject.AddComponent<InkSpace>(); ink.paper = paper; ink.tex = tex;
            }
            var uv = CrossingChief.PaperSafe.Of(tex);
            if (uvLimit.HasValue) { var l = uvLimit.Value; uv = Rect.MinMaxRect(Mathf.Max(uv.xMin, l.xMin), Mathf.Max(uv.yMin, l.yMin), Mathf.Min(uv.xMax, l.xMax), Mathf.Min(uv.yMax, l.yMax)); }
            float w = pt.localScale.x, h = pt.localScale.y;
            var r = Rect.MinMaxRect((uv.xMin - 0.5f) * w, (uv.yMin - 0.5f) * h, (uv.xMax - 0.5f) * w, (uv.yMax - 0.5f) * h);
            // 边距：可写区短边的 margin 倍，但至少 3 mm（提示区很矮时按比例算出来太小）
            FitIn(t, space, r, -0.0006f, maxSize, Mathf.Max(margin * Mathf.Min(r.width, r.height), 0.003f), leftLines, roll, wrap);
        }

        public static void Relang(TextMeshPro t) { if (!t) return; int q = t.fontMaterial.renderQueue; t.font = CCLang.Zh ? fontZh : fontEn; t.fontMaterial.renderQueue = q; }
    }

    /// 排字空间：记下这些字写在哪张纸上（边距巡检 CCMenuShot.InkAudit 用）
    public class InkSpace : MonoBehaviour { public MeshRenderer paper; public string tex; }

    public class StickerButton : MonoBehaviour
    {
        public Action onPress;
        public float radius = 0.045f;                 // 捏合点离贴纸中心多近算按到（米）
        public MeshRenderer face;
        float hover, press, cool;
        public bool Enabled = true;
        Vector3 baseScale;

        public static StickerButton Make(Transform parent, string name, Texture2D tex, Vector3 localPos, float width, Action onPress, Quaternion? rot = null)
        {
            var root = new GameObject(name).transform; root.SetParent(parent, false); root.localPosition = localPos; root.localRotation = rot ?? Quaternion.identity;
            var b = root.gameObject.AddComponent<StickerButton>();
            b.face = UIK.Sprite(root, "Face", tex, Vector3.zero, width);
            var col = root.gameObject.AddComponent<BoxCollider>(); col.size = new Vector3(width, width / (tex ? (float)tex.width / tex.height : 1), 0.01f);
            b.onPress = onPress; b.radius = Mathf.Max(0.035f, width * 0.45f);
            b.baseScale = root.localScale;
            return b;
        }

        /// 手（捏合点）离贴纸多近：0–1，用来做“翘起来”的反馈
        public void Hover(float k) { hover = Mathf.Max(hover, k); }
        public bool TryPress(Vector3 worldPoint)
        {
            if (!Enabled || cool > 0 || !gameObject.activeInHierarchy) return false;
            if (Vector3.Distance(worldPoint, transform.position) > radius) return false;
            Press(); return true;
        }
        public void Press() { if (!Enabled || cool > 0) return; press = 1; cool = 0.5f; onPress?.Invoke(); }

        void Update()
        {
            float dt = Time.deltaTime; cool -= dt;
            press = Mathf.MoveTowards(press, 0, dt * 4);
            hover = Mathf.MoveTowards(hover, 0, dt * 3);
            float s = 1 + hover * 0.08f - press * 0.15f;
            transform.localScale = baseScale * s;
            if (face) face.sharedMaterial.SetColor("_Tint", Color.Lerp(Color.white, new Color(0.75f, 0.75f, 0.8f), press));
        }
    }
}
