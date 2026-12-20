"""Draws Driftdock's icon: a little dock drifting on the waves under a low sun. Makes the options sheet, .ico and installer pictures."""
from PIL import Image, ImageDraw, ImageFilter, ImageFont
import math, os, sys
here = os.path.dirname(os.path.abspath(__file__))
def mix(a, b, t): return tuple(round(x + (y - x) * t) for x, y in zip(a, b))
def icon(px, pal):
    s = 1024; small = px <= 32; sea, low, high, sun = pal
    sky = Image.new("RGB", (s, s)); d = ImageDraw.Draw(sky)
    for y in range(s): d.line([(0, y), (s, y)], fill=mix(high, low, min(1, y / 640)))
    r = 190 if not small else 215; d.ellipse((512 - r, 350 - r, 512 + r, 350 + r), fill=sun)
    def wave(base, amp, ph, fill):
        pts = [(x, base + amp * math.sin(x / s * math.tau * 1.05 + ph)) for x in range(0, s + 8, 8)]
        d.polygon(pts + [(s, s), (0, s)], fill=fill)
    wave(540, 44, .5, mix(low, sea, .45))
    # the dock: a glass raft, tipped a little by the swell
    n = 3; w = 170; gap = 44; W = n * w + (n + 1) * gap; H = w + 2 * gap
    raft = Image.new("RGBA", (W + 120, H + 120)); t = ImageDraw.Draw(raft)
    t.rounded_rectangle((60, 60, 60 + W, 60 + H), 78, fill=(255, 255, 255, 245))
    for i, c in enumerate((low, sea, mix(sun, low, .25))): x = 60 + gap + i * (w + gap); t.rounded_rectangle((x, 60 + gap, x + w, 60 + gap + w), 46, fill=c + (255,))
    raft = raft.rotate(5, Image.BICUBIC, expand=False); at = ((s - raft.width) // 2, 430)
    shade = Image.new("RGBA", (s, s)); sh = Image.new("RGBA", raft.size, (0, 0, 0, 120)); shade.paste(sh, (at[0], at[1] + 26), raft.split()[3]); shade = shade.filter(ImageFilter.GaussianBlur(24))
    pic = Image.alpha_composite(Image.alpha_composite(sky.convert("RGBA"), shade), Image.new("RGBA", (s, s))); pic.alpha_composite(raft, at)
    d = ImageDraw.Draw(pic); wave(742, 40, 2.5, sea + (255,)); wave(842, 32, 4.4, mix(sea, (0, 0, 0), .35) + (255,))
    mask = Image.new("L", (s, s), 0); ImageDraw.Draw(mask).rounded_rectangle((40, 40, s - 40, s - 40), 225, fill=255)
    out = Image.new("RGBA", (s, s)); out.paste(pic, (0, 0), mask)
    return out.resize((px, px), Image.LANCZOS)
def folder(px, pal):
    """The file window's icon: a glass folder on the same water."""
    s = 1024; sea, low, high, sun = pal; sky = Image.new("RGB", (s, s)); d = ImageDraw.Draw(sky)
    for y in range(s): d.line([(0, y), (s, y)], fill=mix(high, low, min(1, y / 640)))
    d.ellipse((610, 120, 870, 380), fill=sun); pic = sky.convert("RGBA")
    def wave(base, amp, ph, fill): ImageDraw.Draw(pic).polygon([(x, base + amp * math.sin(x / s * math.tau * 1.05 + ph)) for x in range(0, s + 8, 8)] + [(s, s), (0, s)], fill=fill + (255,))
    wave(600, 44, .5, mix(low, sea, .45)); box = (190, 400, 834, 800)
    shade = Image.new("RGBA", (s, s)); ImageDraw.Draw(shade).rounded_rectangle((box[0], box[1], box[2], box[3] + 26), 70, fill=(0, 0, 0, 120)); pic = Image.alpha_composite(pic, shade.filter(ImageFilter.GaussianBlur(26)))
    d = ImageDraw.Draw(pic); back = mix(sun, low, .35) + (255,); d.rounded_rectangle((190, 270, 500, 520), 60, fill=back); d.rounded_rectangle((190, 335, 834, 700), 60, fill=back); d.rounded_rectangle(box, 64, fill=(255, 255, 255, 255))
    d.rounded_rectangle((280, 510, 640, 562), 26, fill=low + (255,)); d.rounded_rectangle((280, 612, 510, 664), 26, fill=sea + (255,)); wave(850, 30, 4.4, mix(sea, (0, 0, 0), .35))
    mask = Image.new("L", (s, s), 0); ImageDraw.Draw(mask).rounded_rectangle((40, 40, s - 40, s - 40), 225, fill=255); out = Image.new("RGBA", (s, s)); out.paste(pic, (0, 0), mask); return out.resize((px, px), Image.LANCZOS)
SETS = {"A-dusk": ((58, 24, 84), (240, 92, 98), (255, 170, 110), (255, 226, 160)),
        "B-lagoon": ((10, 52, 84), (28, 150, 172), (120, 226, 206), (238, 255, 236)),
        "C-ember": ((64, 8, 18), (206, 32, 44), (255, 112, 72), (255, 214, 150))}
if __name__ == "__main__":
    if len(sys.argv) > 1:   # make the real files from the chosen set
        p = SETS[sys.argv[1]]; sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]; pics = [icon(q, p) for q in sizes]
        pics[-1].save(os.path.join(here, "../src/Driftdock/driftdock.ico"), sizes=[(q, q) for q in sizes], append_images=pics[:-1])
        pics = [folder(q, p) for q in sizes]; pics[-1].save(os.path.join(here, "../src/DriftdockFiles/files.ico"), sizes=[(q, q) for q in sizes], append_images=pics[:-1]); folder(512, p).save(os.path.join(here, "files.png"))
        icon(512, p).save(os.path.join(here, "driftdock.png"))
        im = Image.new("RGB", (164, 314), (22, 24, 29)); b = icon(120, p); im.paste(b, (22, 90), b); im.save(os.path.join(here, "../installer/wizard.bmp"))
        im = Image.new("RGB", (110, 110), (22, 24, 29)); b = icon(96, p); im.paste(b, (7, 7), b); im.save(os.path.join(here, "../installer/wizard-small.bmp")); sys.exit()
    sheet = Image.new("RGB", (1080, 440), (24, 26, 31)); d = ImageDraw.Draw(sheet); f = ImageFont.truetype("segoeui.ttf", 24)
    for i, (n, p) in enumerate(SETS.items()):
        x = 40 + i * 345; big = icon(256, p); sheet.paste(big, (x, 30), big)
        for j, q in enumerate((48, 32, 16)): s = icon(q, p); sheet.paste(s, (x + [0, 70, 125][j], 310), s)
        d.text((x, 380), n.replace("-", ": ", 1), font=f, fill=(235, 235, 240))
    sheet.save(os.path.join(here, "options.png"))
