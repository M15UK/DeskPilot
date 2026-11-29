"""Makes every DeskPilot icon from art/icon-original.jpg: the PC app, the Android and iPhone apps and the extension.

Run it from anywhere after changing the picture:  python3 art/make-icons.py  (needs Pillow).
"""
import json
from pathlib import Path

from PIL import Image, ImageDraw

ART = Path(__file__).parent
ROOT = ART.parent
# Measured from the original picture: the dark rounded square's box and corner radius, and inside it the box around
# the nine keys (without their glow).
BOX = (205, 60, 1778, 1630)
RADIUS = 290
KEYS = (254, 234, 1316, 1305)
GLOW = 70
# The square's grey, top to bottom, sampled from it at two heights.
TOP, BOTTOM = (77, 81, 93), (50, 50, 62)
TOP_Y, BOTTOM_Y = 120, 1450


def square():
    return Image.open(ART / "icon-original.jpg").convert("RGB").crop(BOX)


def cut_out() -> Image.Image:
    """The rounded square alone, its corners see-through, with smooth edges drawn at 4 times the size."""
    image = square()
    w, h = image.size
    big = Image.new("L", (w * 4, h * 4), 0)
    # Slightly in from the edge, so no white from the old background shows.
    ImageDraw.Draw(big).rounded_rectangle((4, 4, w * 4 - 5, h * 4 - 5), radius=RADIUS * 4, fill=255)
    image.putalpha(big.resize((w, h), Image.LANCZOS))
    return image.resize((1024, 1024), Image.LANCZOS)


def grey(y: float) -> tuple:
    """The square's grey at height y of the original square."""
    t = (y - TOP_Y) / (BOTTOM_Y - TOP_Y)
    return tuple(a + (b - a) * t for a, b in zip(TOP, BOTTOM))


def keys_alone() -> Image.Image:
    """The nine keys with their glow, lifted off the grey: each pixel keeps as much of itself as differs from it."""
    x0, y0, x1, y1 = KEYS[0] - GLOW, KEYS[1] - GLOW, KEYS[2] + GLOW, KEYS[3] + GLOW
    region = square().crop((x0, y0, x1, y1))
    w, h = region.size
    out = Image.new("RGBA", (w, h))
    src, dst = region.load(), out.load()
    for y in range(h):
        behind = grey(y + y0)
        for x in range(w):
            pixel = src[x, y]
            # JPEG noise in the grey stays out; the glow fades out towards the region's edge.
            alpha = min(1.0, max(0.0, (max(abs(pixel[i] - behind[i]) for i in range(3)) - 8) / 45))
            alpha *= min(1.0, min(x, y, w - 1 - x, h - 1 - y) / 30)
            if alpha > 0:
                colour = tuple(max(0, min(255, round((pixel[i] - (1 - alpha) * behind[i]) / alpha))) for i in range(3))
                dst[x, y] = (*colour, round(alpha * 255))
    return out


def keys_on(size: int, share: float, background: Image.Image | None = None) -> Image.Image:
    """The keys centred on a `size` square, their box `share` of its width, on `background` or see-through."""
    canvas = background.copy() if background else Image.new("RGBA", (size, size), (0, 0, 0, 0))
    keys = keys_alone()
    scale = size * share / (KEYS[2] - KEYS[0])
    keys = keys.resize((round(keys.width * scale), round(keys.height * scale)), Image.LANCZOS)
    canvas.alpha_composite(keys, ((size - keys.width) // 2, (size - keys.height) // 2))
    return canvas


def gradient(size: int) -> Image.Image:
    image = Image.new("RGBA", (size, size))
    draw = ImageDraw.Draw(image)
    for y in range(size):
        draw.line([(0, y), (size, y)], fill=tuple(round(c) for c in grey(TOP_Y + (BOTTOM_Y - TOP_Y) * y / (size - 1))))
    return image


def placed(icon: Image.Image, size: int, fill: float) -> Image.Image:
    """The icon at `fill` of a `size` square, centred, see-through around it."""
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    side = round(size * fill)
    canvas.alpha_composite(icon.resize((side, side), Image.LANCZOS), ((size - side) // 2,) * 2)
    return canvas


def main():
    icon = cut_out()
    icon.save(ART / "icon-1024.png")

    # PC: one .ico with every size Windows asks for, a little padding like Windows' own icons.
    padded = placed(icon, 1024, 0.94)
    padded.save(ROOT / "agent/DeskPilot.Agent/DeskPilot.ico",
                sizes=[(s, s) for s in (16, 20, 24, 32, 40, 48, 64, 128, 256)])

    # Browser extension.
    (ROOT / "extension/icons").mkdir(exist_ok=True)
    for s in (16, 32, 48, 128):
        padded.resize((s, s), Image.LANCZOS).save(ROOT / f"extension/icons/icon{s}.png")

    # Android. Older phones show the rounded square as it is. Android 8 and later cut the icon to the phone's own
    # shape, showing the middle two thirds: the grey is the background (drawable/ic_launcher_background.xml) and the
    # keys go on top, as big in that shape as they are in the square.
    res = ROOT / "app/android/app/src/main/res"
    for folder, scale in {"mdpi": 1, "hdpi": 1.5, "xhdpi": 2, "xxhdpi": 3, "xxxhdpi": 4}.items():
        placed(icon, round(48 * scale), 0.92).save(res / f"mipmap-{folder}/ic_launcher.png")
        keys_on(round(108 * scale), 0.46).save(res / f"mipmap-{folder}/ic_launcher_foreground.png")

    # iPhone: no see-through allowed, and iOS rounds the corners itself, so the keys go on the grey edge to edge.
    icons = ROOT / "app/ios/Runner/Assets.xcassets/AppIcon.appiconset"
    for image in json.loads((icons / "Contents.json").read_text())["images"]:
        side = round(float(image["size"].split("x")[0]) * float(image["scale"].rstrip("x")))
        keys_on(side, 0.66, gradient(side)).convert("RGB").save(icons / image["filename"])


if __name__ == "__main__":
    main()
