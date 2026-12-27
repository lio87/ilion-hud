#!/usr/bin/env python3
"""Draw a preview of the widget's Setup tab as it exists in the code today.

Not a device screenshot: there is no Ally in this environment. Every row and every string below
comes from src/IlionHud.Widget/MainPage.xaml.cs, so the picture shows the real layout and wording.
"""
from PIL import Image, ImageDraw, ImageFont

W, H = 440, 640
BG = (11, 15, 16)
CARD = (20, 24, 26)
BORDER = (30, 36, 39)
TEXT = (242, 244, 245)
SUB = (139, 148, 152)
ACCENT = (123, 224, 123)
WARN = (232, 196, 106)
CHIP = (26, 34, 28)

FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
FONT_B = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
FONT_M = "/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf"


def font(path, size):
    try:
        return ImageFont.truetype(path, size)
    except OSError:
        return ImageFont.load_default()


f_title = font(FONT_B, 14)
f_sub = font(FONT, 10)
f_chip = font(FONT_B, 10)
f_head = font(FONT_B, 15)
f_meta = font(FONT, 10)
f_tab = font(FONT_B, 10)
f_foot = font(FONT, 10)
f_mono = font(FONT_M, 9)

img = Image.new("RGB", (W, H), BG)
d = ImageDraw.Draw(img)


def wrap(text, f, width):
    words, lines, line = text.split(), [], ""
    for w in words:
        probe = (line + " " + w).strip()
        if d.textlength(probe, font=f) <= width:
            line = probe
        else:
            if line:
                lines.append(line)
            line = w
    if line:
        lines.append(line)
    return lines


def rounded(box, radius, fill=None, outline=None, width=1):
    d.rounded_rectangle(box, radius=radius, fill=fill, outline=outline, width=width)


# ---- header
d.rectangle([0, 0, W, 74], fill=BG)
d.line([0, 74, W, 74], fill=BORDER)
rounded([12, 12, 40, 40], 5, fill=ACCENT)
d.text((17, 20), "XAX", font=font(FONT_B, 9), fill=BG)
d.text((48, 12), "Xbox Ally X", font=f_head, fill=TEXT)
d.text((48, 31), "Steam · running", font=f_meta, fill=SUB)
d.text((12, 50), "ILION 1.5.6 · dxgi.dll · Radeon 780M · Deck: Verified", font=f_meta, fill=ACCENT)

# ---- tabs
tabs = ["Upscale", "Frame gen", "Overlay", "Verify", "Setup", "Update"]
x = 8
d.rectangle([0, 75, W, 100], fill=BG)
for t in tabs:
    w = d.textlength(t, font=f_tab) + 14
    if t == "Setup":
        rounded([x, 80, x + w, 98], 4, fill=CHIP, outline=ACCENT)
        d.text((x + 7, 85), t, font=f_tab, fill=ACCENT)
    else:
        d.text((x + 7, 85), t, font=f_tab, fill=SUB)
    x += w + 2
d.line([0, 100, W, 100], fill=BORDER)

# ---- rows
rows = [
    ("XAX Mode", "One press: the low-wattage Z1E set, with the Unlocker and Lite Lossy. Same resolution, same quality target", "A", "action"),
    ("Default (best for Z1E)", "Active now", "ON", "active"),
    ("Save current settings as a profile", "A new profile starts from the one that is active", "A", "action"),
    ("Save log bundle", "Zips the log folder to your Desktop", "A", "action"),
    ("Add FSR 4 Lite Lossy", "Downloads the author's build (105 MB), checks its SHA-256, offline games only", "A", "action"),
    ("Restart the game", "Closes it and starts it again so the new setup loads. Save your progress first", "A", "action"),
    ("What is loaded", "FSR 4: 4.1.2l-lossy, model auto (auto is INT8 on RDNA 3, set by ILION itself)", "", "info"),
    ("FSR 4 builds in this game", "4.1.2l-lossy", "", "info"),
    ("OptiScaler already in this game", "dxgi.dll 1.7.0 (its own versioning), not ILION. XAX installs ILION 1.5.6, a different build", "", "info"),
]

y = 108
for title, sub, chip, kind in rows:
    sub_lines = wrap(sub, f_sub, 300 if chip else 400)
    height = 26 + len(sub_lines) * 12
    outline = ACCENT if kind == "active" else (BORDER if kind != "info" else BORDER)
    fill = CHIP if kind == "active" else (BG if kind == "info" else CARD)
    if kind == "info":
        rounded([8, y, W - 8, y + height], 6, fill=fill, outline=BORDER)
    else:
        rounded([8, y, W - 8, y + height], 6, fill=fill, outline=outline)
    d.text((18, y + 7), title, font=f_title, fill=TEXT if kind != "info" else SUB)
    ty = y + 22
    for line in sub_lines:
        d.text((18, ty), line, font=f_sub, fill=SUB)
        ty += 12
    if chip:
        cw = d.textlength(chip, font=f_chip) + 12
        rounded([W - 20 - cw, y + 8, W - 20, y + 26], 4, outline=ACCENT if kind == "active" else BORDER)
        d.text((W - 20 - cw + 6, y + 12), chip, font=f_chip, fill=ACCENT)
    y += height + 6
    if y > H - 70:
        break

# ---- footer
d.line([0, H - 62, W, H - 62], fill=BORDER)
d.text((12, H - 54), "XAX Mode on (14 keys). Restart the game to apply it.", font=f_foot, fill=TEXT)
d.text((12, H - 36), "A select · B close · X refresh · Y verify · LB / RB tab", font=f_sub, fill=SUB)
d.text((12, H - 20), "PREVIEW · a render of the current UI, not a device screenshot", font=f_mono, fill=WARN)

img.save("/workspace/ilion-hud/docs/screens/widget-preview.png")
print("written")
