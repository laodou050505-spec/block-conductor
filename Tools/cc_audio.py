# 程序合成音乐和音效（全部自己合成，没有任何采样 → 不存在版权问题，可商用）。
# 音乐：88 BPM boom bap（底鼓 / 军鼓 / 踩镲 / 贝斯 / 电钢和弦 / 黑胶底噪），白天、夜晚两版，4 小节一个可无缝循环的段落 × 4 段。
# 音效：喇叭、警笛、喷漆嘶嘶、卡通撞车（搓碟 + 咚）、换灯、放行叮、挡车胶带、拎起、放下、绿波、警告、不能换、胜利、失败、开场喷字。
# python3 Tools/cc_audio.py ArtSource/Audio
import sys, os, math, wave
import numpy as np

OUT = next((a for a in sys.argv[1:] if not a.startswith('--')), '/tmp/cc_audio')
os.makedirs(OUT, exist_ok=True)
SR = 44100
rng = np.random.default_rng(7)

# 11-28 音量配平：音效按“短时响度”（最响 300 ms 窗口的 RMS）统一到 SFX_LOUD，不再只把峰值拉满
# （原来全部只拉峰值到 -1 dB，实际响度从 -2.8 dB 到 -20 dB 差了 17 dB，代码里只能一个个手调去补）。
# 峰值超过 0.63（-4 dB）的用 tanh 软限幅。代码里的音量只表达“这个声音重要不重要”。音乐仍按峰值（音乐的音量在 CCAudio 里调）。
SFX_LOUD = -13.0
def short_term_db(x):
    m = x if x.ndim == 1 else x.mean(1)
    w = int(0.3 * SR); e = np.convolve(m ** 2, np.ones(w) / w, 'same') if len(m) > w else np.array([np.mean(m ** 2)])
    return 10 * np.log10(e.max() + 1e-12)

def save(name, x, stereo=None):
    x = np.asarray(x, dtype=np.float64)
    if stereo is not None: x = np.stack([x, stereo], 1)
    if name.startswith('sfx_'):
        x = x * 10 ** ((SFX_LOUD - short_term_db(x)) / 20)
        pk = np.max(np.abs(x))
        if pk > 0.63: x = np.tanh(x / 0.63) * 0.63                     # 峰值上限 -4 dB（软限幅，只削最尖的瞬态，给叠声和音乐留余量）
    else:
        peak = np.max(np.abs(x)) + 1e-9
        x = x / peak * 0.89
    data = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    with wave.open(os.path.join(OUT, name + '.wav'), 'wb') as w:
        w.setnchannels(2 if data.ndim == 2 else 1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(data.tobytes())
    print(name, f'{len(x) / SR:.2f}s')

def t_(dur): return np.arange(int(dur * SR)) / SR
def env(n, a=0.002, d=0.1, s=0.0, r=0.05, hold=0.0):
    t = np.arange(n) / SR
    e = np.where(t < a, t / max(a, 1e-6), 1.0)
    dec = np.exp(-(t - a - hold).clip(0) / max(d, 1e-6)) * (1 - s) + s
    e = np.where(t < a + hold, e, dec)
    rel_start = n / SR - r
    e *= np.where(t > rel_start, np.clip((n / SR - t) / max(r, 1e-6), 0, 1), 1)
    return e
def lp(x, cut):
    """一阶低通（多级串联更陡）"""
    a = math.exp(-2 * math.pi * cut / SR); y = np.zeros_like(x); prev = 0.0
    for i in range(len(x)): prev = (1 - a) * x[i] + a * prev; y[i] = prev
    return y
def lp_fast(x, cut, order=2):
    from scipy.signal import butter, lfilter
    b, a = butter(order, cut / (SR / 2)); return lfilter(b, a, x)
def hp_fast(x, cut, order=2):
    from scipy.signal import butter, lfilter
    b, a = butter(order, cut / (SR / 2), 'high'); return lfilter(b, a, x)
def bp_fast(x, lo, hi, order=2):
    from scipy.signal import butter, lfilter
    b, a = butter(order, [lo / (SR / 2), hi / (SR / 2)], 'band'); return lfilter(b, a, x)
def noise(n): return rng.standard_normal(n)
def nfreq(m): return 440 * 2 ** ((m - 69) / 12)

# ---------------- 鼓 ----------------
def kick(dur=0.45, f0=120, f1=45, punch=1.0):
    t = t_(dur); f = f1 + (f0 - f1) * np.exp(-t * 30)
    ph = 2 * np.pi * np.cumsum(f) / SR
    x = np.sin(ph) * env(len(t), 0.001, 0.17) + 0.3 * np.tanh(4 * np.sin(ph)) * env(len(t), 0.001, 0.05) * punch
    x += bp_fast(noise(len(t)), 2000, 5000) * env(len(t), 0.0005, 0.008) * 0.8     # 11-26：鼓槌敲击声（小扬声器放不出超低频，靠它听出底鼓）
    return np.tanh(x * 1.4)
def snare(dur=0.35):
    t = t_(dur)
    body = np.sin(2 * np.pi * 185 * t) * env(len(t), 0.001, 0.07) * 0.6
    nz = bp_fast(noise(len(t)), 1500, 7500) * env(len(t), 0.001, 0.12) * 0.9
    return np.tanh((body + nz) * 1.2)
def hat(dur=0.08, open_=False):
    n = hp_fast(noise(int((0.35 if open_ else dur) * SR)), 7000)
    return n * env(len(n), 0.0005, 0.12 if open_ else 0.025) * 0.5
def rim(): t = t_(0.06); return (np.sin(2 * np.pi * 1700 * t) + bp_fast(noise(len(t)), 2000, 6000) * 0.5) * env(len(t), 0.0003, 0.012)

# ---------------- 乐器 ----------------
def bass(m, dur):
    t = t_(dur); f = nfreq(m)
    # 11-26：二、三次谐波加重 —— 头显的小扬声器放不出贝斯基频（40–80 Hz），人耳靠谐波“补”出低音
    x = np.sin(2 * np.pi * f * t) + 0.5 * np.sin(4 * np.pi * f * t) + 0.3 * np.sin(6 * np.pi * f * t) + 0.2 * np.tanh(4 * np.sin(2 * np.pi * f * t))
    return x * env(len(t), 0.004, dur * 0.8, 0.5, 0.04)
def epiano(ms, dur, bright=1.0):
    t = t_(dur); x = np.zeros(len(t))
    for m in ms:
        f = nfreq(m)
        # 简化的 FM 电钢：载波 + 1:1 调制，调制随时间衰减（音头亮、尾巴圆）
        mod = np.sin(2 * np.pi * f * t) * (1.6 * bright) * np.exp(-t * 6)
        x += np.sin(2 * np.pi * f * t + mod) * np.exp(-t * 1.8) + 0.2 * np.sin(2 * np.pi * 2 * f * t) * np.exp(-t * 5)
    x *= env(len(t), 0.003, 9, 1.0, 0.08)
    # 轻微颤音（Rhodes 的 tremolo）
    return x * (1 + 0.08 * np.sin(2 * np.pi * 4.5 * t)) / max(1, math.sqrt(len(ms)))   # 11-26：原来除以音数，和弦太弱
def vinyl(n):
    crackle = (rng.random(n) < 0.0009) * rng.uniform(-1, 1, n)
    crackle = lp_fast(crackle, 6000) * 3
    hiss = lp_fast(noise(n), 5000) * 0.015
    return crackle + hiss

def place(buf, x, start):
    i = int(start * SR); j = min(len(buf), i + len(x))
    if i < len(buf): buf[i:j] += x[:j - i]

def song(name, bpm=88, night=False, bars=16, swing=0.58):
    beat = 60 / bpm; bar = beat * 4; n = int(bar * bars * SR)
    tail = int(1.5 * SR)                                   # 循环末尾溢出的部分（鼓尾、电钢尾音、混响）卷回开头 → 首尾无缝
    L = np.zeros(n + tail); R = np.zeros(n + tail)
    # 和弦进行（小调 boom bap）：Dm9 – G13 – Cmaj9 – A7(b9)，夜版降半音、更暗
    root = 50 if not night else 49
    prog = [[0, 3, 7, 10, 14], [5, 9, 12, 16, 19], [-2, 2, 5, 9, 12], [7, 10, 14, 17, 20]]
    bassl = [[0, None, 0, 12, None, 10, 7, None], [5, None, 5, None, 17, 15, None, 12], [-2, None, -2, 10, None, 9, 5, None], [7, None, 7, 19, None, 17, 13, None]]
    K = kick(); Kn = kick(punch=0.6); Sn = snare(); H = hat(); Ho = hat(open_=True); Rm = rim()
    def sw(i8):          # 八分音符摇摆
        return (i8 // 2) * beat + (i8 % 2) * beat * swing
    for b in range(bars):
        t0 = b * bar; ci = b % 4
        section = b // 4                                 # 0 前奏（鼓轻）1 主歌 2 主歌 + 和弦加花 3 收尾回到前奏
        kp = [0, 5, 10] if b % 2 == 0 else [0, 3, 10, 14]     # 十六分音符位置
        for k in kp: place(L, (K if section else Kn) * 0.95, t0 + k * beat / 4); place(R, (K if section else Kn) * 0.95, t0 + k * beat / 4)
        if section:
            for s in (1, 3): place(L, Sn * 1.0, t0 + s * beat); place(R, Sn * 1.05, t0 + s * beat)
        else:
            for s in (1, 3): place(L, Rm * 0.6, t0 + s * beat); place(R, Rm * 0.6, t0 + s * beat)
        for i8 in range(8):
            hh = Ho if (i8 == 7 and b % 2 == 1) else H
            g = 0.8 if i8 % 2 == 0 else 0.5
            place(L, hh * g * 0.9, t0 + sw(i8)); place(R, hh * g, t0 + sw(i8) + 0.004)
        # 贝斯（前奏第一小节不进）
        if not (section == 0 and b == 0):
            for i8, iv in enumerate(bassl[ci]):
                if iv is None: continue
                bx = bass(root - 12 + iv, beat * 0.45) * 0.55
                place(L, bx, t0 + sw(i8)); place(R, bx, t0 + sw(i8))
        # 电钢：每小节第一拍铺和弦，第二段加切分重复
        ch = [root + 12 + iv for iv in prog[ci]]
        ep = epiano(ch, bar * 0.95, 0.7 if night else 1.0) * (0.42 if night else 0.38)
        place(L, ep * 1.0, t0); place(R, ep * 0.85, t0 + 0.012)
        if section == 2:
            st = epiano(ch[1:4], beat * 0.6) * 0.25
            place(L, st * 0.7, t0 + sw(5)); place(R, st, t0 + sw(5))
    # 夜版：整体更暗（低通）、更慢的混响感（简单多路延迟）
    def space(x, wet=0.18, times=(0.087, 0.131, 0.197, 0.263)):
        y = x.copy()
        for k, d in enumerate(times):
            i = int(d * SR); y[i:] += x[:-i] * wet * (0.7 ** k)
        return y
    L = space(L, 0.22 if night else 0.14); R = space(R, 0.22 if night else 0.14, (0.093, 0.141, 0.211, 0.277))
    if night: L = lp_fast(L, 4500); R = lp_fast(R, 4500)
    L[:tail] += L[n:n + tail]; R[:tail] += R[n:n + tail]; L = L[:n]; R = R[:n]
    v = vinyl(n); L += v; R += np.roll(v, 77)
    # 11-26 总线均衡（头显扬声器）：切 32 Hz 以下；110 Hz 以下压一点；1.5–5 kHz 加一点存在感（军鼓、踩镲、电钢音头）
    def speaker(x):
        x = hp_fast(x, 32)
        x = x - 0.45 * lp_fast(x, 110)
        return x + 0.3 * bp_fast(x, 1500, 5000)
    # 循环接缝：滤波器从静音起步，开头几毫秒和结尾接不上 → 把信号接成两遍再滤，取后一遍
    L = speaker(np.concatenate([L, L]))[n:]; R = speaker(np.concatenate([R, R]))[n:]
    save(name, np.tanh(L * 0.9), np.tanh(R * 0.9))

# ---------------- 音效 ----------------
def honk():
    t = t_(0.38); x = np.zeros(len(t))
    for f in (392, 494):                                   # 两音喇叭（G–B）
        x += np.sign(np.sin(2 * np.pi * f * t + 0.3 * np.sin(2 * np.pi * 5 * t))) * 0.5
    x = lp_fast(x, 2400) * env(len(t), 0.01, 9, 1, 0.05)
    save('sfx_honk', np.tanh(x * 1.5))
def siren():
    t = t_(1.6); f = 700 + 350 * (0.5 + 0.5 * np.sign(np.sin(2 * np.pi * 1.6 * t)))
    f = lp_fast(f, 30)
    x = np.sin(2 * np.pi * np.cumsum(f) / SR) + 0.3 * np.sin(4 * np.pi * np.cumsum(f) / SR)
    save('sfx_siren', x * env(len(t), 0.05, 9, 1, 0.15))
def spray(dur=0.9):
    n = int(dur * SR); x = lp_fast(bp_fast(noise(n), 1500, 7000), 4500) * env(n, 0.02, 9, 1, 0.12)   # 11-28：3–11 kHz → 1.5–4.5 kHz（头显小喇叭上高频嘶声很刺）
    x *= 1 + 0.25 * np.sin(2 * np.pi * 9 * np.arange(n) / SR)            # 手抖
    rattle = np.zeros(n)                                                  # 开头摇罐子的珠子声
    for k in range(4):
        i = int(k * 0.06 * SR); c = bp_fast(noise(int(0.03 * SR)), 1500, 4000) * env(int(0.03 * SR), 0.001, 0.008)
        rattle[i:i + len(c)] += c
    save('sfx_spray', np.concatenate([rattle[:int(0.25 * SR)] * 0.8, x]))
def crash():
    # 卡通撞车：一声软“咚” + 搓碟（音高快速上下扫的人声似噪声）+ 弹簧“啵嘤”
    t = t_(0.9)
    thump = kick(0.3, 200, 60) * 0.9
    sc_t = t_(0.35); f = 600 + 500 * np.sin(2 * np.pi * 7 * sc_t) * np.exp(-sc_t * 2)
    scratch = bp_fast(noise(len(sc_t)), 400, 4000) * (0.6 + 0.4 * np.sin(2 * np.pi * np.cumsum(f) / SR)) * env(len(sc_t), 0.005, 0.2)
    bt = t_(0.5); bf = 220 + 180 * np.sin(2 * np.pi * 9 * bt) * np.exp(-bt * 5)
    boing = np.sin(2 * np.pi * np.cumsum(bf) / SR) * env(len(bt), 0.003, 0.25)
    x = np.zeros(len(t)); x[:len(thump)] += thump; x[int(0.03 * SR):int(0.03 * SR) + len(scratch)] += scratch * 0.8; x[int(0.12 * SR):int(0.12 * SR) + len(boing)] += boing * 0.6
    save('sfx_crash', np.tanh(x * 1.3))
def tone_seq(name, notes, d=0.09, wave_='tri', amp=0.6, tail=0.15):
    out = np.zeros(int((len(notes) * d + tail + 0.3) * SR))
    for i, m in enumerate(notes):
        t = t_(d + tail); f = nfreq(m)
        if wave_ == 'tri': w = 2 / np.pi * np.arcsin(np.sin(2 * np.pi * f * t))
        elif wave_ == 'sq': w = lp_fast(np.sign(np.sin(2 * np.pi * f * t)), 3000) * 0.6
        else: w = np.sin(2 * np.pi * f * t) + 0.3 * np.sin(4 * np.pi * f * t)
        place(out, w * env(len(t), 0.003, (d + tail) * 0.5) * amp, i * d)
    save(name, out)
def toggle():
    t = t_(0.25)
    click = bp_fast(noise(int(0.01 * SR)), 1500, 6000) * env(int(0.01 * SR), 0.0005, 0.003)
    x = np.zeros(len(t)); x[:len(click)] += click
    place(x, (np.sin(2 * np.pi * 1318 * t_(0.2)) * env(int(0.2 * SR), 0.002, 0.08)) * 0.4, 0.02)
    save('sfx_toggle', x)
def denied():
    t = t_(0.22); x = lp_fast(np.sign(np.sin(2 * np.pi * 140 * t)), 1200) * env(len(t), 0.003, 9, 1, 0.03)
    save('sfx_denied', np.concatenate([x, np.zeros(int(0.04 * SR)), x]))
def block():                                                                     # 胶带“啪”地拉开
    n = int(0.35 * SR); zip_ = bp_fast(noise(n), 600, 2600) * env(n, 0.003, 9, 1, 0.05) * (0.5 + 0.5 * np.sign(np.sin(2 * np.pi * np.linspace(30, 90, n) * np.arange(n) / SR)))
    snap = bp_fast(noise(int(0.05 * SR)), 500, 2400) * env(int(0.05 * SR), 0.0005, 0.012) * 1.5
    x = np.concatenate([zip_ * 0.6, snap]); save('sfx_block', x)
def unblock():
    n = int(0.22 * SR); x = bp_fast(noise(n), 400, 1800) * env(n, 0.005, 0.06); save('sfx_unblock', x)
def lift():
    t = t_(0.45); f = 300 + 900 * t / 0.45
    x = np.sin(2 * np.pi * np.cumsum(f) / SR) * env(len(t), 0.01, 0.3) * 0.5 + bp_fast(noise(len(t)), 800, 4000) * env(len(t), 0.05, 0.2) * 0.3
    save('sfx_lift', x)
def drop():
    t = t_(0.3); x = kick(0.3, 160, 70) * 0.8 + bp_fast(noise(len(t)), 300, 2000) * env(len(t), 0.001, 0.03) * 0.4
    save('sfx_drop', x)
def wave_():
    tone_seq('sfx_wave', [72, 76, 79, 84, 88], 0.06, 'sine', 0.5, 0.35)
def warn(): tone_seq('sfx_warn', [76, 72, 76, 72], 0.11, 'sq', 0.45, 0.05)
def win(): tone_seq('sfx_win', [67, 72, 76, 79, 84, 79, 84], 0.1, 'tri', 0.6, 0.5)
def lose(): tone_seq('sfx_lose', [67, 66, 65, 64], 0.18, 'tri', 0.55, 0.4)
def pass_(): tone_seq('sfx_pass', [79, 84], 0.05, 'sine', 0.45, 0.2)          # 11-28：C6–G6 → G5–C6（原来连击升调后到 2 kHz 以上，很尖）
def tick(): tone_seq('sfx_tick', [84], 0.03, 'sine', 0.4, 0.06)               # 11-28：2 kHz → 1 kHz

# 结局烟花（11-28 用户：结局声音很难听 —— 原来升空借用喷漆嘶声、炸开借用高音“叮”且音高随机到 2 kHz 以上，一秒好几次）
def launch():                                                                    # 升空：低沉的“咻”（低通噪声，截止频率往上扫）
    n = int(0.55 * SR); t = np.arange(n) / SR
    x = noise(n); y = np.zeros(n); seg = int(0.05 * SR)
    for i in range(0, n, seg):                                                    # 分段改截止频率：350 → 1400 Hz
        c = 350 + 1050 * (i / n); y[i:i + seg] = lp_fast(x[i:i + seg], c)
    y = lp_fast(y, 1600) * env(n, 0.06, 9, 1, 0.12)
    y += np.sin(2 * np.pi * np.cumsum(220 + 260 * t / 0.55) / SR) * env(n, 0.05, 0.3) * 0.15
    save('sfx_launch', y)
def firework():                                                                  # 炸开：闷的“噗” + 一点噼啪（都压在 3 kHz 以下）
    n = int(1.1 * SR); x = np.zeros(n)
    k = kick(0.35, 110, 48) * 0.9; x[:len(k)] += k
    m = int(0.5 * SR); x[:m] += lp_fast(noise(m), 900) * env(m, 0.002, 0.12) * 1.2
    for j in range(14):                                                           # 噼啪：稀疏的小颗粒，越往后越轻
        i = int((0.12 + j * 0.05 + rng.random() * 0.03) * SR); c = int(0.012 * SR)
        if i + c < n: x[i:i + c] += bp_fast(noise(c), 700, 2600) * env(c, 0.0005, 0.004) * 0.5 * (1 - j / 16)
    save('sfx_firework', lp_fast(x, 3000))

if __name__ == '__main__':
    honk(); siren(); spray(); crash(); toggle(); denied(); block(); unblock(); lift(); drop(); wave_(); warn(); win(); lose(); pass_(); tick()
    launch(); firework()
    if '--sfx-only' not in sys.argv:                                              # 只重做音效时不动音乐（音乐的随机数在音效后面，改音效会连带改音乐）
        song('music_day', 88, False); song('music_night', 84, True)
    open(os.path.join(OUT, 'CREDITS.txt'), 'w').write('全部音乐和音效由 Tools/cc_audio.py 程序合成（正弦 / 噪声 / FM 合成），没有使用任何采样或第三方素材，可商用。\n')
