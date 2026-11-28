// 城市素材清单：楼房 / 道具预制体 + 地面材质 + 墙面配色。由编辑器导入工具（CCCityImport）填写。
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public static class Util
    {
        /// 播放模式用 Destroy，编辑器里（截图 / 试玩工具不进播放模式）用 DestroyImmediate
        public static void Kill(UnityEngine.Object o) { if (o == null) return; if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }

        /// 代替 GameObject.CreatePrimitive（11-27 掉帧巡检）：CreatePrimitive 会顺带建碰撞体——片 / 圆柱是网格碰撞体，要现场烘焙碰撞网格，
        /// 一张贴纸 2 ms 多（随后又被删掉）。这里只建 MeshFilter + MeshRenderer，网格用缓存的内置网格，外观完全一样。
        static readonly System.Collections.Generic.Dictionary<PrimitiveType, Mesh> primMeshes = new System.Collections.Generic.Dictionary<PrimitiveType, Mesh>();
        public static Mesh PrimMesh(PrimitiveType t)
        {
            if (primMeshes.TryGetValue(t, out var m) && m) return m;
            var g = GameObject.CreatePrimitive(t); m = g.GetComponent<MeshFilter>().sharedMesh; Kill(g);
            primMeshes[t] = m; return m;
        }
        public static GameObject Prim(PrimitiveType t, string name = null)
        {
            var g = new GameObject(name ?? t.ToString());
            g.AddComponent<MeshFilter>().sharedMesh = PrimMesh(t);
            g.AddComponent<MeshRenderer>();
            return g;
        }
    }

    [CreateAssetMenu(menuName = "街口指挥家/城市素材清单")]
    public class CityKit : ScriptableObject
    {
        [Serializable] public class Entry { public string key; public GameObject prefab; }

        public List<Entry> buildings = new List<Entry>();   // key = b<占地><层数>，如 b884
        public List<Entry> props = new List<Entry>();       // key = trafficlight / streetlamp / hydrant / ...

        // mat = 跟节拍回弹（贴在楼上，和楼的 B_ 材质一起动）；matStatic = 不回弹（底板侧面等不动的地方）
        [Serializable] public class GSheet { public string name, category; public Material mat, matStatic; public List<Vector4> rects = new List<Vector4>(); public List<float> aspects = new List<float>(); }
        [Serializable] public class GMural { public string name; public Material mat, matStatic; public float aspect; }
        [Header("涂鸦")]
        public List<GSheet> gSheets = new List<GSheet>();   // 贴片图集：letters / characters / tags；rects = (u0, v0, u1, v1)
        public List<GMural> gMurals = new List<GMural>();

        [Header("警戒胶带")]
        public Material tapeMat, postMat, puffMat, splatMat;
        [Header("车")]
        public List<Entry> cars = new List<Entry>();          // key = sedan / taxi / ...
        public GameObject Car(string key) => cars.Find(e => e.key == key)?.prefab;

        [Header("界面")]
        public Shader stickerShader;
        public TMPro.TMP_FontAsset fontZh, fontEn;
        // 说明文字（开局提示、结算战绩这类长一点的字）：手写感但读得清 —— 中文霞鹜文楷、英文 Covered By Your Grace（都是 OFL）。
        // 短的展示字（关卡名、结算大字、弹出字）一律用生成的马克笔手写字贴图，不用字体加粗描边（11-25 用户：字体排版不要 AI 味）。
        public TMPro.TMP_FontAsset noteZh, noteEn;
        public List<Texture2D> lvStickers = new List<Texture2D>();
        public Texture2D starOn, starOff;

        [Header("声音")]
        public AudioClip musicDay, musicNight;
        public List<AudioClip> sfx = new List<AudioClip>();
        [Header("涂鸦字（界面字，中英各一张）")]
        public List<Texture2D> gtext = new List<Texture2D>();   // 名字 gt_<键>_zh / gt_<键>_en
        public Texture2D GText(string key, bool zh) => ByName(gtext, ref gtextMap, $"gt_{key}_{(zh ? "zh" : "en")}");
        [Header("开始界面（分层纸片菜单）")]
        public List<Texture2D> menu = new List<Texture2D>();    // menu_back / menu_title_zh / menu_prop_* / menu_btn_* 及各自的 _sh 阴影
        public Texture2D Menu(string name) => ByName(menu, ref menuMap, name);
        // 按名字查贴图：原来每次遍历整张表、逐个读 .name（跨到原生层 + 分配字符串），一次 0.04 ms，计分界面一建要查六十来次。
        // 改成第一次用时建字典（表的张数变了就重建，编辑器里改了清单也对）（11-27 掉帧巡检）
        [NonSerialized] Dictionary<string, Texture2D> menuMap, gtextMap; [NonSerialized] int menuN = -1, gtextN = -1;
        Texture2D ByName(List<Texture2D> list, ref Dictionary<string, Texture2D> map, string name)
        {
            ref int n = ref (list == menu ? ref menuN : ref gtextN);
            if (map == null || n != list.Count)
            {
                map = new Dictionary<string, Texture2D>();
                foreach (var t in list) if (t && !map.ContainsKey(t.name)) map[t.name] = t;
                n = list.Count;
            }
            return map.TryGetValue(name, out var r) && r ? r : null;
        }

        [Header("电线 / 彩旗")]
        public Material wireMat;
        public Material[] flagMats;

        [Header("地面")]
        public Material asphalt, sidewalk, boardSide, boardTrim, lineWhite, lineYellow, arrow, court, fence;

        [Header("墙面配色（乘在砖墙贴图 / 抹灰白上）")]
        public Color[] brickTints = { new Color(0.86f, 0.52f, 0.42f), new Color(0.93f, 0.7f, 0.48f), new Color(0.78f, 0.6f, 0.78f), new Color(0.62f, 0.74f, 0.82f), new Color(0.92f, 0.62f, 0.62f) };
        public Color[] stuccoTints = { new Color(0.62f, 0.83f, 0.78f), new Color(0.95f, 0.76f, 0.31f), new Color(0.78f, 0.64f, 1f), new Color(1f, 0.62f, 0.71f), new Color(0.66f, 0.82f, 0.56f), new Color(0.56f, 0.72f, 1f), new Color(0.95f, 0.64f, 0.48f) };
        [Header("路灯灯罩颜色")]
        public Color[] globeTints = { new Color(1f, 0.7f, 0.36f), new Color(1f, 0.48f, 0.78f), new Color(0.37f, 0.95f, 0.91f) };

        public GameObject Building(string key) => buildings.Find(e => e.key == key)?.prefab;
        public GameObject Prop(string key) => props.Find(e => e.key == key)?.prefab;
    }
}
