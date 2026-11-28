# 图标后期：生成模型常自己画一个圆角方块、四角留白（系统还会再切一次圆角，留着白角会露白边）。
# 做法：沿对角线从四个角往里找，直到碰到不是纸白的像素 → 得到圆角“吃掉”的深度；
# 再在四条边的中点往里找白边（有的版本四周有白框）；取最大值，再多裁 1%，等比裁成正方形后缩到 1024。
# 用法：python3 cc_icon_fix.py 输入.png 输出.png
import sys
from PIL import Image

def is_white(p): return p[0] > 235 and p[1] > 235 and p[2] > 235

def fix(src, dst, size=1024):
    im = Image.open(src).convert('RGB'); w, h = im.size; px = im.load()
    def diag(cx, cy, dx, dy):
        for i in range(min(w, h) // 3):
            if not is_white(px[cx + dx * i, cy + dy * i]): return i
        return 0
    def edge(cx, cy, dx, dy):
        for i in range(min(w, h) // 6):
            if not is_white(px[cx + dx * i, cy + dy * i]): return i
        return 0
    # 圆角在对角线上吃进去 d 像素 → 圆角半径 r ≈ d / (1 - 1/√2) ≈ 3.41 d；要把圆角整个裁掉，每边要裁 r 的约 0.3 倍以上再留余量
    # 只有真的画了圆角（至少三个角是纸白）才裁；只有四条边中点都是白的才算有白框（画面里本来就有白纸、白路面，不能误判）
    corners0 = [px[0, 0], px[w - 1, 0], px[0, h - 1], px[w - 1, h - 1]]
    rounded = sum(is_white(c) for c in corners0) >= 3
    d = max(diag(0, 0, 1, 1), diag(w - 1, 0, -1, 1), diag(0, h - 1, 1, -1), diag(w - 1, h - 1, -1, -1)) if rounded else 0
    mids = [edge(w // 2, 0, 0, 1), edge(w // 2, h - 1, 0, -1), edge(0, h // 2, 1, 0), edge(w - 1, h // 2, -1, 0)]
    e = max(mids) if min(mids) > 0 else 0
    cut = max(int(d * 1.15), e) + int(min(w, h) * 0.01) if (d or e) else 0
    out = im.crop((cut, cut, w - cut, h - cut)).resize((size, size), Image.LANCZOS)
    out.save(dst)
    # 复查：新图四角不能是白的
    q = out.load(); corners = [q[1, 1], q[size - 2, 1], q[1, size - 2], q[size - 2, size - 2]]
    print(f"{src} → {dst}：对角留白 {d}px、边框 {e}px，每边裁 {cut}px（{cut / w * 100:.1f}%）；新四角 {corners}{'  ⚠仍有白角' if any(is_white(c) for c in corners) else ''}")

if __name__ == '__main__':
    fix(sys.argv[1], sys.argv[2])
