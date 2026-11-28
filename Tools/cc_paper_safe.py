# 纸片可写区域（11-27 用户：便条上的字伸出纸面、边距不够）：
# 撕纸 / 胶带贴图四周是透明的毛边，按图片外框排字会压到纸边。这里对每张纸片贴图求“不透明区域里最大的内接矩形”，
# 写成 Runtime/UI/PaperSafe.cs（UV 0–1，y 向上），排字时字块放进这个矩形、再四周留边距。
# python3 Tools/cc_paper_safe.py
import glob, os
import numpy as np
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
MENU = os.path.join(ROOT, 'Assets/_CrossingChief/Art/Menu')
OUT = os.path.join(ROOT, 'Assets/_CrossingChief/Scripts/Runtime/UI/PaperSafe.cs')

def max_rect(mask):
    """二值图里面积最大的全 1 轴对齐矩形（直方图 + 单调栈），返回 (r0, c0, r1, c1)，含端点"""
    H, W = mask.shape; h = np.zeros(W, int); best = (0, None)
    for r in range(H):
        h = np.where(mask[r], h + 1, 0)
        st = []
        for c in range(W + 1):
            cur = h[c] if c < W else 0
            start = c
            while st and st[-1][1] >= cur:
                s, hh = st.pop()
                area = hh * (c - s)
                if area > best[0]: best = (area, (r - hh + 1, s, r, c - 1))
                start = s
            st.append((start, cur))
    return best[1]

rows = []
for p in sorted(glob.glob(os.path.join(MENU, 'hud_p_*.png'))):
    name = os.path.basename(p)[:-4]
    if name.endswith('_sh'): continue
    im = Image.open(p).convert('RGBA'); W, H = im.size
    k = 160 / max(W, H)                                     # 缩小算（够准，快）
    small = im.resize((max(1, int(W * k)), max(1, int(H * k))), Image.BILINEAR)
    a = np.asarray(small)[..., 3] > 200
    r0, c0, r1, c1 = max_rect(a)
    h, w = a.shape
    u0, u1 = c0 / w, (c1 + 1) / w
    v0, v1 = 1 - (r1 + 1) / h, 1 - r0 / h                   # 图片行从上往下，UV 的 v 从下往上
    rows.append((name, u0, v0, u1, v1))
    print(f'{name:16s} 可写区 u {u0:.2f}–{u1:.2f}  v {v0:.2f}–{v1:.2f}（占宽 {u1-u0:.0%}、高 {v1-v0:.0%}）')

lines = ['// 由 Tools/cc_paper_safe.py 生成，不要手改：每张纸片贴图不透明区域里最大的内接矩形（UV 0–1，v 向上）。',
         '// 排字（UIK.Fit）把字块放进这个矩形再留边距，不压纸边（11-27 用户：便条上的字伸出纸面）。',
         'using System.Collections.Generic;', 'using UnityEngine;', '', 'namespace CrossingChief', '{',
         '    public static class PaperSafe', '    {',
         '        static readonly Dictionary<string, Rect> map = new Dictionary<string, Rect>',
         '        {']
for n, u0, v0, u1, v1 in rows:
    lines.append(f'            ["{n}"] = Rect.MinMaxRect({u0:.4f}f, {v0:.4f}f, {u1:.4f}f, {v1:.4f}f),')
lines += ['        };',
          '        /// 没登记的贴图：按四周各留 12% 估',
          '        public static Rect Of(string tex) => tex != null && map.TryGetValue(tex, out var r) ? r : Rect.MinMaxRect(0.12f, 0.12f, 0.88f, 0.88f);',
          '    }', '}', '']
open(OUT, 'w').write('\n'.join(lines))
print('写入', OUT)
