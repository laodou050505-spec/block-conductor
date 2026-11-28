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
        [Range(0, 1)] public float musicVolume = 0.55f, sfxVolume = 0.9f;
        public float duck = 1;                                  // 暂停时压低音乐（0–1，乘在音乐音量上）
        float duckNow = 1;
        AudioSource a, b; float night;
        readonly Dictionary<string, AudioClip> map = new Dictionary<string, AudioClip>();
        readonly Queue<AudioSource> pool = new Queue<AudioSource>();

        void Awake()
        {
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
            if (a) a.volume = musicVolume * duckNow * (1 - k);
            if (b) b.volume = musicVolume * duckNow * k;
        }

        public void Play(string name, Vector3 at, float vol = 1, float pitch = 1)
        {
            if (!map.TryGetValue(name, out var c) || pool.Count == 0) return;
            var s = pool.Dequeue(); pool.Enqueue(s);
            s.transform.position = at; s.pitch = pitch * Random.Range(0.96f, 1.04f); s.volume = vol * sfxVolume;
            s.PlayOneShot(c);
        }

        public void OnEvents(List<SimEvent> evs, CCGame g)
        {
            // 11-26 音量按“文件响度 + 这里的音量”配平：“不能换”方波蜂鸣原来全场最响（玩家连捏时反复响很刺耳）、喇叭偏响、挡车反馈偏轻
            foreach (var e in evs)
            {
                Vector3 P(float x, float z) => g.ToWorld(x, z, 0.02f);
                Vector3 Car(Car c) { if (c == null) return g.city.transform.position; var q = g.sim.CarPos(c); return P(q.x, q.z); }
                Vector3 Node(string id) => id != null && g.sim.net.nodes.TryGetValue(id, out var n) ? P(n.x, n.z) : g.city.transform.position;
                switch (e.t)
                {
                    case "crash": Play("sfx_crash", P(e.x, e.z), 1); break;
                    case "honk": Play("sfx_honk", Car(e.car), 0.3f); break;
                    case "pass": Play("sfx_pass", Car(e.car), 0.35f, 1 + Mathf.Min(0.5f, g.sim.combo * 0.03f)); break;
                    case "toggle": Play("sfx_toggle", Node(e.node), 0.8f); break;
                    case "denied": Play("sfx_denied", Node(e.node), 0.2f); break;
                    case "block": Play("sfx_block", Node(e.arm?.Split(':')[0]), 1f); break;
                    case "unblock": Play("sfx_unblock", Node(e.arm?.Split(':')[0]), 0.5f); break;
                    case "lift": Play("sfx_lift", Car(e.car), 0.7f); break;
                    case "drop": Play("sfx_drop", Car(e.car), 0.7f); break;
                    case "wave": Play("sfx_wave", Car(e.car), 0.7f); break;
                    case "hint": case "jamWarn": Play("sfx_warn", g.city.transform.position, 0.6f); break;
                    case "ambWarn": Play("sfx_siren", g.city.transform.position, 0.4f); break;
                    case "liftGain": Play("sfx_tick", g.city.transform.position, 0.5f); break;
                }
            }
        }
    }
}
