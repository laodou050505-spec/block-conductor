// 声音：背景音乐（白天 / 夜晚两版交叉淡入）+ 规则事件 → 音效（3D 定位在桌上发生的位置）。
// 全部音频由 Tools/cc_audio.py 程序合成（无采样、可商用），见 ArtSource/Audio/CREDITS.txt。
using System.Collections.Generic;
using UnityEngine;

namespace CrossingChief
{
    public class CCAudio : MonoBehaviour
    {
        public AudioClip musicDay, musicNight;
        public List<AudioClip> clips = new List<AudioClip>();     // 名字 = sfx_xxx
        // 11-28 音量配平：音效文件统一到短时响度 -13 dB（Tools/cc_audio.py），这里的音量只表达重要程度；
        // 音乐文件短时响度约 -8 dB，×0.42 ≈ -15.5 dB，和主要音效（-13 ~ -19 dB）站在同一层，不再盖过音效
        [Range(0, 1)] public float musicVolume = 0.42f, sfxVolume = 1f;
        public float duck = 1;                                  // 暂停时压低音乐（0–1，乘在音乐音量上）
        float duckNow = 1;
        AudioSource a, b; float night;
        readonly Dictionary<string, AudioClip> map = new Dictionary<string, AudioClip>();
        readonly Queue<AudioSource> pool = new Queue<AudioSource>();

        // 声音日志（自查用：离线混出结局 / 一局的声音听响度和刺耳程度）。Log 不为空时，每个 Play 记一行“时间|名字|音量|音高”
        public static List<string> Log; public static float LogT;
        float fadeIn;                                           // 一启动音乐从 0 淡入（2 秒），不是突然响起
        readonly Dictionary<string, float> lastAt = new Dictionary<string, float>();
        readonly List<float> recentT = new List<float>(), recentV = new List<float>();
        bool inited;

        void Awake() => Init();
        void Init()
        {
            if (inited) return; inited = true;
            foreach (var c in clips) if (c) map[c.name] = c;
            a = Music(musicDay); b = Music(musicNight);
            for (int i = 0; i < 12; i++) { var s = new GameObject("Sfx").AddComponent<AudioSource>(); s.transform.SetParent(transform, false); s.playOnAwake = false; s.spatialBlend = 0.7f; s.minDistance = 0.4f; s.maxDistance = 6; s.rolloffMode = AudioRolloffMode.Linear; pool.Enqueue(s); }
        }

        AudioSource Music(AudioClip c)
        {
            var s = gameObject.AddComponent<AudioSource>(); s.clip = c; s.loop = true; s.playOnAwake = false; s.spatialBlend = 0; s.volume = 0;
            if (c) s.Play();
            return s;
        }

        /// 0 白天 … 1 夜晚：两版音乐交叉淡入（两版同时播放、同一速度起点，切换不跳拍）
        public void SetNight(float n) { night = n; }

        void Update()
        {
            float k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.45f, 0.8f, night));
            duckNow = Mathf.MoveTowards(duckNow, duck, Time.unscaledDeltaTime * 3);   // 0.3 秒左右滑过去，不突变
            fadeIn = Mathf.MoveTowards(fadeIn, 1, Time.unscaledDeltaTime / 2f);
            float f = fadeIn * fadeIn * (3 - 2 * fadeIn);
            if (a) a.volume = musicVolume * duckNow * (1 - k) * f;
            if (b) b.volume = musicVolume * duckNow * k * f;
        }

        /// 同一个声音的最短间隔（秒）：一帧里 / 很短时间内连响好几次只会叠成一团噪音（结局烟花、连续放行）
        static float MinGap(string name) => name == "sfx_firework" ? 0.22f : name == "sfx_launch" ? 0.3f : name == "sfx_pass" ? 0.09f : name == "sfx_drop" ? 0.05f : 0.04f;

        public void Play(string name, Vector3 at, float vol = 1, float pitch = 1)
        {
            Init();
            if (!map.TryGetValue(name, out var c) || pool.Count == 0) return;
            float now = Log != null ? LogT : Time.unscaledTime;
            if (lastAt.TryGetValue(name, out var t0) && now - t0 < MinGap(name)) return;
            lastAt[name] = now;
            // 叠声压低（11-28）：0.2 秒内已经响过的声音越多，新响的这个越轻（输的那一刻撞车 + 盖章 + 失败音同时响，原来会削波）
            float recent = 0; for (int i = recentT.Count - 1; i >= 0; i--) { if (now - recentT[i] > 0.2f) { recentT.RemoveAt(i); recentV.RemoveAt(i); } else recent += recentV[i]; }
            vol /= 1 + 0.6f * recent;
            recentT.Add(now); recentV.Add(vol);
            Log?.Add($"{now:0.000}|{name}|{vol * sfxVolume:0.000}|{pitch:0.000}");
            var s = pool.Dequeue(); pool.Enqueue(s);
            s.transform.position = at; s.pitch = pitch * Random.Range(0.96f, 1.04f); s.volume = vol * sfxVolume;
            s.PlayOneShot(c);
        }

        public void OnEvents(List<SimEvent> evs, CCGame g)
        {
            // 11-26 音量按“文件响度 + 这里的音量”配平：“不能换”方波蜂鸣原来全场最响（玩家连捏时反复响很刺耳）、喇叭偏响、挡车反馈偏轻
            if (g.sim != null && g.sim.show) return;            // 11-28：结局表演（全城绿灯车流）里规则事件一律不出声 —— 原来一路放行叮、绿波琶音、换灯声叠在烟花上很吵
            foreach (var e in evs)
            {
                Vector3 P(float x, float z) => g.ToWorld(x, z, 0.02f);
                Vector3 Car(Car c) { if (c == null) return g.city.transform.position; var q = g.sim.CarPos(c); return P(q.x, q.z); }
                Vector3 Node(string id) => id != null && g.sim.net.nodes.TryGetValue(id, out var n) ? P(n.x, n.z) : g.city.transform.position;
                switch (e.t)
                {
                    // 11-28：文件响度统一后的重要程度（1 = -13 dB）。撞车最响；手的反馈（挡车 / 换灯 / 拎放）其次；放行、松手、提示嘀最轻
                    case "crash": Play("sfx_crash", P(e.x, e.z), 1f); break;
                    case "honk": Play("sfx_honk", Car(e.car), 0.5f); break;
                    case "pass": Play("sfx_pass", Car(e.car), 0.38f, 1 + Mathf.Min(0.25f, g.sim.combo * 0.02f)); break;
                    case "toggle": Play("sfx_toggle", Node(e.node), 0.7f); break;
                    case "denied": Play("sfx_denied", Node(e.node), 0.4f); break;
                    case "block": Play("sfx_block", Node(e.arm?.Split(':')[0]), 0.8f); break;
                    case "unblock": Play("sfx_unblock", Node(e.arm?.Split(':')[0]), 0.4f); break;
                    case "lift": Play("sfx_lift", Car(e.car), 0.7f); break;
                    case "drop": Play("sfx_drop", Car(e.car), 0.6f); break;
                    case "wave": Play("sfx_wave", Car(e.car), 0.55f); break;
                    case "hint": case "jamWarn": Play("sfx_warn", g.city.transform.position, 0.6f); break;
                    case "ambWarn": Play("sfx_siren", g.city.transform.position, 0.6f); break;
                    case "liftGain": Play("sfx_tick", g.city.transform.position, 0.45f); break;
                }
            }
        }
    }
}
