"""Build the Google Play graphics for HADAL.

Usage: python tools/store/make_store_graphics.py

Writes into docs/store/google-play/graphics/:
  icon-512.png            512x512 app icon (from Assets/_Hadal/Art/Branding/icon.png)
  feature-graphic.png     1024x500, no alpha
  <lang>/phone-NN.png     1080x1920 framed screenshots with a caption, for every raw
                          capture listed in tools/store/captions.json that exists in
                          docs/store/google-play/raw/

Play rejects screenshots whose long side is more than twice the short side, so raw
20:9 phone captures are framed on a 9:16 canvas instead of uploaded as they are.
"""
import json
import pathlib

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = pathlib.Path(__file__).resolve().parents[2]
OUT = ROOT / "docs" / "store" / "google-play" / "graphics"
RAW = ROOT / "docs" / "store" / "google-play" / "raw"
ICON = ROOT / "Assets" / "_Hadal" / "Art" / "Branding" / "icon.png"
LINEUP = ROOT / "server_deploy" / "teaser" / "assets" / "base-lineup-1600.webp"
CAPTIONS = pathlib.Path(__file__).with_name("captions.json")

FONTS = pathlib.Path("C:/Windows/Fonts")
ACCENT = (64, 224, 208)        # teaser cyan-teal
DEEP_TOP = (10, 38, 52)
DEEP_BOTTOM = (2, 8, 14)
TEXT = (236, 246, 250)
MUTED = (150, 190, 205)


def font(name: str, size: int, variation: str | None = None) -> ImageFont.FreeTypeFont:
    f = ImageFont.truetype(str(FONTS / name), size)
    if variation:
        f.set_variation_by_name(variation)
    return f


def gradient(size, top, bottom) -> Image.Image:
    w, h = size
    col = Image.new("RGB", (1, h))
    for y in range(h):
        t = y / max(h - 1, 1)
        col.putpixel((0, y), tuple(int(a + (b - a) * t) for a, b in zip(top, bottom)))
    return col.resize((w, h))


def make_icon() -> None:
    Image.open(ICON).convert("RGBA").resize((512, 512), Image.LANCZOS).save(OUT / "icon-512.png")


def make_feature_graphic() -> None:
    w, h = 1024, 500
    bg = Image.open(LINEUP).convert("RGB")
    scale = w / bg.width * 1.08
    bg = bg.resize((int(bg.width * scale), int(bg.height * scale)), Image.LANCZOS)
    x0 = bg.width - w
    y0 = (bg.height - h) // 2 + 30
    canvas = bg.crop((x0, y0, x0 + w, y0 + h))

    # Darken the left side so the title reads; keep the buildings on the right.
    shade = Image.new("L", (w, h))
    for x in range(w):
        a = int(max(0.0, min(1.0, 1.15 - x / 560)) * 235)
        ImageDraw.Draw(shade).line([(x, 0), (x, h)], fill=a)
    canvas = Image.composite(Image.new("RGB", (w, h), DEEP_BOTTOM), canvas, shade)

    d = ImageDraw.Draw(canvas)
    icon = Image.open(ICON).convert("RGBA").resize((96, 96), Image.LANCZOS)
    mask = Image.new("L", icon.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, 95, 95), radius=22, fill=255)
    canvas.paste(icon, (64, 92), mask)

    title = font("bahnschrift.ttf", 124, "Bold")
    d.text((58, 196), "HADAL", font=title, fill=ACCENT)
    sub = font("bahnschrift.ttf", 34, "SemiLight")
    d.text((64, 340), "Beneath the abyss.", font=sub, fill=TEXT)
    d.text((64, 382), "Humanity begins again.", font=sub, fill=TEXT)
    canvas.save(OUT / "feature-graphic.png")


def rounded(img: Image.Image, radius: int) -> Image.Image:
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, img.width - 1, img.height - 1), radius=radius, fill=255)
    out = img.convert("RGBA")
    out.putalpha(mask)
    return out


def frame_shot(raw: Image.Image, lines: list[str]) -> Image.Image:
    w, h = 1080, 1920
    canvas = gradient((w, h), DEEP_TOP, DEEP_BOTTOM).convert("RGBA")

    # Faint sonar rings behind the phone, the icon's motif.
    rings = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    rd = ImageDraw.Draw(rings)
    for r in (380, 560, 740):
        rd.ellipse((w // 2 - r, 1180 - r // 3, w // 2 + r, 1180 + r // 3), outline=ACCENT + (40,), width=3)
    canvas.alpha_composite(rings.filter(ImageFilter.GaussianBlur(1.5)))

    d = ImageDraw.Draw(canvas)
    cap = font("bahnschrift.ttf", 86, "Bold")
    y = 96
    for i, line in enumerate(lines):
        tw = d.textlength(line, font=cap)
        d.text(((w - tw) / 2, y), line, font=cap, fill=TEXT if i == 0 else ACCENT)
        y += 104

    top = 360
    shot_h = h - top - 70
    shot_w = int(raw.width * shot_h / raw.height)
    if shot_w > w - 140:
        shot_w = w - 140
        shot_h = int(raw.height * shot_w / raw.width)
    shot = rounded(raw.convert("RGB").resize((shot_w, shot_h), Image.LANCZOS), 44)
    x = (w - shot_w) // 2

    shadow = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle((x - 6, top + 14, x + shot_w + 6, top + shot_h + 22), radius=50, fill=(0, 0, 0, 170))
    canvas.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(22)))
    border = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(border).rounded_rectangle((x - 8, top - 8, x + shot_w + 8, top + shot_h + 8), radius=52, fill=(28, 60, 74, 255), outline=ACCENT + (120,), width=2)
    canvas.alpha_composite(border)
    canvas.alpha_composite(shot, (x, top))
    return canvas.convert("RGB")


def make_screenshots() -> list[str]:
    spec = json.loads(CAPTIONS.read_text(encoding="utf-8"))["shots"]
    made, missing = [], []
    n = 0
    for item in spec:
        src = RAW / item["file"]
        if not src.exists():
            missing.append(item["file"])
            continue
        n += 1
        raw = Image.open(src)
        for lang in ("en", "tr"):
            (OUT / lang).mkdir(parents=True, exist_ok=True)
            path = OUT / lang / f"phone-{n:02d}.png"
            frame_shot(raw, item[lang]).save(path)
            made.append(str(path.relative_to(ROOT)))
    if missing:
        print("missing raw captures:", ", ".join(missing))
    return made


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    make_icon()
    make_feature_graphic()
    for p in make_screenshots():
        print(p)
    print("done:", OUT.relative_to(ROOT))


if __name__ == "__main__":
    main()
