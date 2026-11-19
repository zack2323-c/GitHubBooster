# -*- coding: utf-8 -*-
"""
把用户提供的 4 张图标（白底 PNG）处理成：
  app.ico      多尺寸图标，嵌入 exe
  logo.png     64x64，侧栏 Logo
  tray_on.png  64x64，托盘：加速运行中
  tray_off.png 64x64，托盘：未运行
  nav_settings.png 64x64，导航图标
处理内容：裁掉多余留白 -> 方形 -> 圆角遮罩（四角透明）
"""
import os
import sys
from PIL import Image, ImageDraw

SRC = r"F:\hrxlc\下载\GitHub加速桌面软件图标"
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "资源")

FILES = {
    "app":      "GitHub加速桌面软件图标设-主程序图标，加速启用  运行中状态图标.png",
    "tray_on":  "GitHub加速桌面软件图标设-主程序图标，加速启用  运行中状态图标.png",
    "tray_off": "GitHub加速桌面软件图标设计 -托盘常态图标.png",
    "settings": "GitHub加速桌面软件图标设计 -设置图标.png",
    "stop":     "GitHub加速桌面软件图标设计-托盘停止状态  停止按钮.png",
}


def content_bbox(img):
    """找出非白色内容的边界"""
    gray = img.convert("L")
    # 白底 -> 255，取反后阈值化
    inv = gray.point(lambda v: 255 if v < 245 else 0)
    return inv.getbbox()


def square_crop(img, pad_ratio=0.06):
    bbox = content_bbox(img)
    if bbox is None:
        return img
    x0, y0, x1, y1 = bbox
    w, h = x1 - x0, y1 - y0
    side = int(max(w, h) * (1 + pad_ratio * 2))
    cx, cy = (x0 + x1) // 2, (y0 + y1) // 2
    left = cx - side // 2
    top = cy - side // 2
    canvas = Image.new("RGB", (side, side), (255, 255, 255))
    canvas.paste(img.crop((max(0, left), max(0, top), max(0, left) + side, max(0, top) + side)),
                 (max(0, -left), max(0, -top)))
    return canvas


def round_mask(size, radius_ratio=0.22, supersample=4):
    s = size * supersample
    mask = Image.new("L", (s, s), 0)
    d = ImageDraw.Draw(mask)
    r = int(s * radius_ratio)
    d.rounded_rectangle([0, 0, s - 1, s - 1], radius=r, fill=255)
    return mask.resize((size, size), Image.LANCZOS)


def build(name, size=1024):
    path = os.path.join(SRC, FILES[name])
    img = Image.open(path).convert("RGB")
    img = square_crop(img).resize((size, size), Image.LANCZOS)
    rgba = img.convert("RGBA")
    rgba.putalpha(round_mask(size))
    return rgba


def main():
    os.makedirs(OUT, exist_ok=True)

    app = build("app")
    # 多尺寸 ICO
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    frames = [app.resize((s, s), Image.LANCZOS) for s in sizes]
    ico_path = os.path.join(OUT, "app.ico")
    frames[-1].save(ico_path, format="ICO", sizes=[(s, s) for s in sizes])
    print("ico ->", ico_path, os.path.getsize(ico_path))

    for key in ("app", "tray_on", "tray_off", "settings", "stop"):
        im = build(key)
        p = os.path.join(OUT, key + ".png")
        im.resize((128, 128), Image.LANCZOS).save(p)
        print("png ->", p, os.path.getsize(p))

    # 预览图
    sheet = Image.new("RGBA", (5 * 140, 140), (13, 17, 23, 255))
    for i, key in enumerate(("app", "tray_on", "tray_off", "settings", "stop")):
        im = build(key).resize((128, 128), Image.LANCZOS)
        sheet.alpha_composite(im, (i * 140 + 6, 6))
    sheet.save(os.path.join(OUT, "_preview.png"))
    print("preview ->", os.path.join(OUT, "_preview.png"))


if __name__ == "__main__":
    main()
