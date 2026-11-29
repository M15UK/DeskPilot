"""Makes every DeskPilot icon from art/icon-original.jpg: the PC app, the Android and iPhone apps and the extension.

Run it from anywhere after changing the picture:  python3 art/make-icons.py  (needs Pillow).
"""
import json
from pathlib import Path

from PIL import Image, ImageDraw

ART = Path(__file__).parent
ROOT = ART.parent
# The dark rounded square in the original picture, measured from it: its box and corner radius.
BOX = (205, 60, 1778, 1630)
RADIUS = 290
# The square's own colour, for behind the Android and iPhone icons.
BACKGROUND = (62, 64, 77)


def cut_out():
    """The rounded square alone, its corners see-through, with smooth edges drawn at 4 times the size."""
    square = Image.open(ART / "icon-original.jpg").convert("RGB").crop(BOX)
    w, h = square.size
    big = Image.new("L", (w * 4, h * 4), 0)
    # Slightly in from the edge, so no white from the old background shows.
    ImageDraw.Draw(big).rounded_rectangle((4, 4, w * 4 - 5, h * 4 - 5), radius=RADIUS * 4, fill=255)
    square.putalpha(big.resize((w, h), Image.LANCZOS))
    return square.resize((1024, 1024), Image.LANCZOS)


def placed(icon, size, fill, background=None):
    """The icon at `fill` of a `size` square, centred, on `background` or see-through. Over 1, its edges are cut."""
    canvas = Image.new("RGBA", (size, size), (*background, 255) if background else (0, 0, 0, 0))
    side = round(size * fill)
    offset = (size - side) // 2
    canvas.alpha_composite(icon.resize((side, side), Image.LANCZOS),
                           dest=(max(offset, 0),) * 2, source=(max(-offset, 0),) * 2)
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

    # Android: the classic icon, and the adaptive one that phones cut to their own shape. Phones show only the middle
    # two thirds of the adaptive picture, so the square is scaled to keep the keys inside that.
    res = ROOT / "app/android/app/src/main/res"
    for folder, scale in {"mdpi": 1, "hdpi": 1.5, "xhdpi": 2, "xxhdpi": 3, "xxxhdpi": 4}.items():
        placed(icon, round(48 * scale), 0.92).save(res / f"mipmap-{folder}/ic_launcher.png")
        placed(icon, round(108 * scale), 0.80).save(res / f"mipmap-{folder}/ic_launcher_foreground.png")

    # iPhone: no see-through allowed, and iOS rounds the corners itself, so the square fills the whole picture.
    icons = ROOT / "app/ios/Runner/Assets.xcassets/AppIcon.appiconset"
    for image in json.loads((icons / "Contents.json").read_text())["images"]:
        side = round(float(image["size"].split("x")[0]) * float(image["scale"].rstrip("x")))
        placed(icon, side, 1.12, BACKGROUND).convert("RGB").save(icons / image["filename"])


if __name__ == "__main__":
    main()
