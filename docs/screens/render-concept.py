#!/usr/bin/env python3
"""Draw the concept design for the repository page.

Two things side by side: the widget's Setup tab, with the rows and the wording the code actually
uses, and the keys XAX Mode writes, taken from src/IlionHud.Host/BestZ1E.cs. It is a design
picture, not a screenshot: there is no Ally in this environment and nothing has run on one.
"""
from PIL import Image, ImageDraw, ImageFont

PANEL_W, PANEL_H = 440, 640
GAP, MARGIN, FOOT = 24, 18, 44
RIGHT_W = 360
W = MARGIN * 2 + PANEL_W + GAP + RIGHT_W
H = MARGIN * 2 + PANEL_H + FOOT

BG = (8, 11, 12)
PANEL = (11, 15, 16)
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
FONT_MB = "/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf"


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
f_key = font(FONT_M, 9)
f_val = font(FONT_MB, 9)
f_sec = font(FONT_B, 11)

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


# ---------------------------------------------------------------- the widget panel
px, py = MARGIN, MARGIN
rounded([px, py, px + PANEL_W, py + PANEL_H], 10, fill=PANEL, outline=BORDER)

# header
d.line([px, py + 74, px + PANEL_W, py + 74], fill=BORDER)
rounded([px + 12, py + 12, px + 40, py + 40], 5, fill=ACCENT)
d.text((px + 17, py + 20), "XAX", font=font(FONT_B, 9), fill=BG)
d.text((px + 48, py + 12), "Xbox Ally X", font=f_head, fill=TEXT)
d.text((px + 48, py + 31), "Steam · running", font=f_meta, fill=SUB)
d.text((px + 12, py + 50), "ILION 1.5.6 · dxgi.dll · Radeon 780M · Deck: Verified", font=f_meta, fill=ACCENT)

# tabs
tabs = ["Upscale", "Frame gen", "Overlay", "Verify", "Setup", "Update"]
x = px + 8
for t in tabs:
    tw = d.textlength(t, font=f_tab) + 14
    if t == "Setup":
        rounded([x, py + 80, x + tw, py + 98], 4, fill=CHIP, outline=ACCENT)
        d.text((x + 7, py + 85), t, font=f_tab, fill=ACCENT)
    else:
        d.text((x + 7, py + 85), t, font=f_tab, fill=SUB)
    x += tw + 2
d.line([px, py + 100, px + PANEL_W, py + 100], fill=BORDER)

# rows, worded as the code words them
rows = [
    ("XAX Mode", "Xbox Ally X: the low-wattage Z1E set, with the Unlocker and Lite Lossy. Same resolution, same quality target", "A", "action"),
    ("Default (best for Z1E)", "Active now", "ON", "active"),
    ("Save current settings as a profile", "A new profile starts from the one that is active", "A", "action"),
    ("Save log bundle", "Zips the log folder to your Desktop", "A", "action"),
    ("Add FSR 4 Lite Lossy", "Downloads the author's build (105 MB), checks its SHA-256, offline games only", "A", "action"),
    ("Restart the game", "Closes it and starts it again so the new setup loads. Save your progress first", "A", "action"),
    ("What is loaded", "FSR 4: 4.1.2l-lossy, model auto (auto is INT8 on RDNA 3, set by ILION itself)", "", "info"),
    ("FSR 4 builds in this game", "4.1.2l-lossy", "", "info"),
    ("OptiScaler already in this game", "dxgi.dll 1.7.0 (its own versioning), not ILION. XAX installs ILION 1.5.6, a different build", "", "info"),
]

y = py + 108
for title, sub, chip, kind in rows:
    sub_lines = wrap(sub, f_sub, 300 if chip else 400)
    height = 26 + len(sub_lines) * 12
    fill = CHIP if kind == "active" else (PANEL if kind == "info" else CARD)
    outline = ACCENT if kind == "active" else BORDER
    rounded([px + 8, y, px + PANEL_W - 8, y + height], 6, fill=fill, outline=outline)
    d.text((px + 18, y + 7), title, font=f_title, fill=TEXT if kind != "info" else SUB)
    ty = y + 22
    for line in sub_lines:
        d.text((px + 18, ty), line, font=f_sub, fill=SUB)
        ty += 12
    if chip:
        cw = d.textlength(chip, font=f_chip) + 12
        rounded([px + PANEL_W - 20 - cw, y + 8, px + PANEL_W - 20, y + 26], 4,
                outline=ACCENT if kind == "active" else BORDER)
        d.text((px + PANEL_W - 20 - cw + 6, y + 12), chip, font=f_chip, fill=ACCENT)
    y += height + 6
    if y > py + PANEL_H - 70:
        break

# footer of the panel
d.line([px, py + PANEL_H - 62, px + PANEL_W, py + PANEL_H - 62], fill=BORDER)
d.text((px + 12, py + PANEL_H - 54), "XAX Mode on (14 keys). Restart the game to apply it.", font=f_foot, fill=TEXT)
d.text((px + 12, py + PANEL_H - 36), "A select · B close · X refresh · Y verify · LB / RB tab", font=f_sub, fill=SUB)

# ---------------------------------------------------------------- what one press writes
rx = MARGIN + PANEL_W + GAP
d.text((rx, py + 4), "What one press writes", font=f_head, fill=TEXT)
d.text((rx, py + 24), "Every key below is one OptiScaler documents,", font=f_sub, fill=SUB)
d.text((rx, py + 38), "written into the game's own OptiScaler.ini.", font=f_sub, fill=SUB)

keys = [
    ("Upscalers/Dx12Upscaler", "ffx"),
    ("FSR/Fsr4ForceModel", "auto"),
    ("FSR/Fsr4SrVariant", "4.1.2l-lossy"),
    ("FrameGen/Enabled", "true"),
    ("FrameGen/FGOutput", "xefg"),
    ("FrameGen/FGInput", "dlssg | upscaler"),
    ("XeFG/InterpolationCount", "2  (3X ceiling)"),
    ("XeFG/DynamicMFG", "true"),
    ("XeFG/FramerateTargetDMFG", "60"),
    ("XeFG/DynamicAllow1X", "true"),
    ("XeFG/ForceBorderless", "true"),
    ("Framerate/FramerateLimit", "60"),
    ("fakenvapi/UseFakenvapi", "true"),
    ("fakenvapi/LowLatencyInput", "auto"),
    ("fakenvapi/LowLatencyOutput", "auto"),
]

ky = py + 66
for k, v in keys:
    d.text((rx, ky), k, font=f_key, fill=SUB)
    d.text((rx + 196, ky), v, font=f_val, fill=ACCENT)
    ky += 15

ky += 10
d.line([rx, ky, rx + RIGHT_W, ky], fill=BORDER)
ky += 10
notes = [
    ("Frame gen input", "dlssg only when the game ships it"),
    ("Latency output", "XeLL, XeFG's own. Not Anti-Lag 2"),
    ("Preset", "never written: it is the render resolution"),
    ("Power", "17 W is Armoury Crate's; never set here"),
    ("Variant", "selected only when its folder is there"),
]
for k, v in notes:
    d.text((rx, ky), k, font=f_sec, fill=TEXT)
    ky += 13
    for line in wrap(v, f_sub, RIGHT_W):
        d.text((rx, ky), line, font=f_sub, fill=SUB)
        ky += 12
    ky += 4

# what else is in the build, so the picture carries the whole feature set
ky += 6
d.line([rx, ky, rx + RIGHT_W, ky], fill=BORDER)
ky += 10
d.text((rx, ky), "Also in this build", font=f_sec, fill=TEXT)
ky += 15
for line in [
    "Per-game profiles; a new one starts from the active one",
    "Any OptiScaler already in the game is copied first, with a SHA-256 per file, and the restore checks it",
    "The last Windows crash record for this game, with the module the fault was in",
    "One JSON log line a second, zipped to the Desktop on request",
    "Checks GitHub when it opens and installs a newer build, never while a game is running",
    "Restart the game, so a new setup loads without leaving Game Bar",
]:
    for part in wrap(line, f_sub, RIGHT_W):
        d.text((rx, ky), part, font=f_sub, fill=SUB)
        ky += 12
    ky += 3

# ---------------------------------------------------------------- the label
ly = MARGIN + PANEL_H + 12
d.text((MARGIN, ly), "CONCEPT DESIGN", font=font(FONT_B, 10), fill=WARN)
d.text((MARGIN + 108, ly), "the layout, and the values this build writes. Not a screenshot: nothing has run on an Ally yet.",
       font=f_sub, fill=SUB)

img.save("/workspace/ilion-hud/docs/screens/concept-design.png")
print("written")
