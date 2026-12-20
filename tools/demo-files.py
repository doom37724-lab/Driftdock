"""Makes a home folder full of made-up files, for pictures and tests of the file window.
Big ones are "sparse": they say 40 GB but take no room. Usage: py demo-files.py <empty folder>"""
import ctypes, math, os, struct, subprocess, sys, wave
from PIL import Image, ImageDraw
home = os.path.abspath(sys.argv[1]); os.makedirs(home)
def at(p): p = os.path.join(home, p); os.makedirs(os.path.dirname(p), exist_ok=True); return p
def big(p, size):
    p = at(p); open(p, "wb").close(); subprocess.run(["fsutil", "sparse", "setflag", p], check=True, capture_output=True)
    # Python's own truncate would really write all those zeros; SetEndOfFile on a sparse file doesn't
    k = ctypes.WinDLL("kernel32", use_last_error=True); k.CreateFileW.restype = ctypes.c_void_p; h = ctypes.c_void_p(k.CreateFileW(p, 0x40000000, 0, None, 3, 0, None))
    ok = k.SetFilePointerEx(h, ctypes.c_longlong(int(size)), None, 0) and k.SetEndOfFile(h); k.CloseHandle(h)
    high = ctypes.c_ulong(); low = k.GetCompressedFileSizeW(p, ctypes.byref(high)) & 0xFFFFFFFF
    if not ok or high.value or low > 2**20: sys.exit("A pretend file takes real room: stopped.")
def picture(p, w, h, top, low, sun):
    im = Image.new("RGB", (w, h)); d = ImageDraw.Draw(im)
    for y in range(h): t = y / h; d.line([(0, y), (w, y)], fill=tuple(round(a + (b - a) * t) for a, b in zip(top, low)))
    r = h // 5; d.ellipse((w * .62 - r, h * .4 - r, w * .62 + r, h * .4 + r), fill=sun)
    for i in range(3):
        y = h * (.62 + i * .12); c = tuple(round(v * (.55 - i * .15)) for v in low)
        d.polygon([(x, y + h * .03 * math.sin(x / w * 9 + i * 2)) for x in range(0, w + 8, 8)] + [(w, h), (0, h)], fill=c)
    im.save(at(p)); return im
G, M, K = 2**30, 2**20, 2**10
for i, s in enumerate((62, 48, 41, 37, 26)): big(f"Videos/Recordings/Evening session {i + 1}.mkv", s * G)
for i, s in enumerate((21, 17, 12, 11)): big(f"Videos/Clips/Best of week {i + 1}.mkv", s * G)
big("Videos/Edits/Summer trailer.mov", 11 * G); big("Videos/Edits/Old cut.mov", 7 * G); big("Videos/Final round.mkv", 1.2 * G); big("Videos/Intro.mkv", 84 * M)
big("Downloads/Sound pack.zip", 640 * M); big("Downloads/Level editor setup.msi", 212 * M)
sea = ((24, 70, 110), (120, 220, 205), (240, 255, 236)); dusk = ((58, 24, 84), (255, 150, 100), (255, 226, 160)); fire = ((60, 10, 20), (230, 70, 50), (255, 210, 150))
picture("Downloads/Thumbnail.png", 1280, 720, *dusk)
for n, c in (("Lagoon", sea), ("Dusk", dusk), ("Ember", fire)): picture(f"Downloads/Wallpapers/{n}.png", 2560, 1440, *c)
big("Downloads/Wallpapers/Live waves.mkv", 3.4 * G)
for n, c in (("Beach day", sea), ("Campfire", fire), ("Last light", dusk)): picture(f"Pictures/{n}.jpg", 1600, 1067, *c)
picture("Documents/Poster.png", 800, 1100, *dusk).convert("RGB").save(at("Documents/Poster.pdf"), save_all=True, append_images=[Image.new("RGB", (800, 1100), (250, 246, 238))])
open(at("Documents/Shopping list.txt"), "w").write("Bread\nMilk\nA birthday card\nBatteries\n"); open(at("Documents/Video ideas.md"), "w").write("# Video ideas\n\n- Why cats land on their feet\n- The loudest sound ever\n- A day on Venus is longer than its year\n")
os.makedirs(at("Desktop/x")[:-2], exist_ok=True); open(at("Desktop/To do.txt"), "w").write("Water the plants\n")
with wave.open(at("Music/Evening tide.wav"), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(8000); w.writeframes(b"".join(struct.pack("<h", round(4000 * math.sin(i / 6))) for i in range(8000 * 12)))
