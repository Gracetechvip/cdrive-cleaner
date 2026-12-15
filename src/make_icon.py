# -*- coding: utf-8 -*-
"""生成 C 盘清理专家应用图标（多尺寸 ico + 预览 png）。用 Pillow 绘制，去 AI 味、扁平风。"""
import os, math
from PIL import Image, ImageDraw

S = 1024
SS = 2  # supersample
W = S * SS
BLUE = (15, 108, 189, 255)     # #0F6CBD Fluent 蓝
WHITE = (255, 255, 255, 255)
GREEN = (22, 163, 74, 255)     # #16A34A
GREEN_DK = (13, 122, 55, 255)

def rr(draw, box, radius, fill):
    draw.rounded_rectangle(box, radius=radius, fill=fill)

img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# 1) 圆角方形底板
pad = int(0.02 * W)
rr(d, [pad, pad, W - pad, W - pad], int(0.235 * W), BLUE)

# 2) 白色 “C” 环（缺口朝右，平头端点，干净几何）
cx, cy = 0.475 * W, 0.5 * W
R = 0.26 * W
th = int(0.12 * W)           # 笔画宽度
start, end = 46, 314         # 缺口约 92°，在右侧
box = [cx - R, cy - R, cx + R, cy + R]
d.arc(box, start=start, end=end, fill=WHITE, width=th)

# 3) 右下角绿色勾选徽标
bx, by = 0.735 * W, 0.745 * W
rb = 0.185 * W
d.ellipse([bx - rb - int(0.022 * W), by - rb - int(0.022 * W), bx + rb + int(0.022 * W), by + rb + int(0.022 * W)], fill=WHITE)
d.ellipse([bx - rb, by - rb, bx + rb, by + rb], fill=GREEN)
# 勾
cw = int(0.26 * rb)
p1 = (bx - 0.42 * rb, by + 0.03 * rb)
p2 = (bx - 0.10 * rb, by + 0.36 * rb)
p3 = (bx + 0.46 * rb, by - 0.30 * rb)
d.line([p1, p2], fill=WHITE, width=cw)
d.line([p2, p3], fill=WHITE, width=cw)
for p in (p1, p2, p3):
    d.ellipse([p[0] - cw / 2, p[1] - cw / 2, p[0] + cw / 2, p[1] + cw / 2], fill=WHITE)

# 降采样到 1024
base = img.resize((S, S), Image.LANCZOS)
here = os.path.dirname(os.path.abspath(__file__))
base.save(os.path.join(here, "app-icon-256.png"))
base.save(os.path.join(here, "app-icon-preview.png"))

sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
base.save(os.path.join(here, "app.ico"), format="ICO", sizes=[(s, s) for s in sizes])

# 生成小尺寸预览拼图（放大查看）
for s in (16, 24, 32, 48):
    small = base.resize((s, s), Image.LANCZOS)
    small.resize((s * 12, s * 12), Image.NEAREST).save(os.path.join(here, "preview-%d.png" % s))

print("icon generated:", os.path.join(here, "app.ico"))
