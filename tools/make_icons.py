"""Procedural icon set for the Unity client (nav, currencies, powerups). Run: python3 tools/make_icons.py
Style: thick ink outline, flat colour + highlight, drawn at 4x and downsampled. No external art needed."""
import math, os, sys
from PIL import Image, ImageDraw, ImageFilter, ImageChops

OUT = os.path.join(os.path.dirname(__file__), "..", "unity", "NaijaAnimecs", "Assets", "Resources", "Icons")
N = 256; K = 4; SZ = N * K
INK = (10, 15, 46, 255)
def hx(h, a=255): h = h.lstrip("#"); return tuple(int(h[i:i+2], 16) for i in (0, 2, 4)) + (a,)
def sh(c, f): return (int(c[0]*f), int(c[1]*f), int(c[2]*f), 255)
def lt(c, f): return (int(c[0]+(255-c[0])*f), int(c[1]+(255-c[1])*f), int(c[2]+(255-c[2])*f), 255)
def P(*pts): return [(x*K, y*K) for x, y in pts]

class Canvas:
    def __init__(self): self.img = Image.new("RGBA", (SZ, SZ), (0, 0, 0, 0))
    def layer(self): return Image.new("RGBA", (SZ, SZ), (0, 0, 0, 0))
    def put(self, draw_fn, outline=10, shade=True):
        """draw_fn(ImageDraw) paints a shape layer; it gets an ink outline + soft bottom shade."""
        l = self.layer(); draw_fn(ImageDraw.Draw(l))
        a = l.split()[3]
        ol = a.filter(ImageFilter.MaxFilter(outline * K // 2 * 2 + 1))
        ink = Image.new("RGBA", (SZ, SZ), INK); ink.putalpha(ol)
        self.img.alpha_composite(ink); self.img.alpha_composite(l)
    def hi(self, draw_fn):
        l = self.layer(); draw_fn(ImageDraw.Draw(l)); self.img.alpha_composite(l)
    def save(self, name):
        im = self.img.resize((N, N), Image.LANCZOS)
        im.save(os.path.join(OUT, name + ".png"), optimize=True)
        return im

def ell(d, cx, cy, rx, ry, fill): d.ellipse([(cx-rx)*K, (cy-ry)*K, (cx+rx)*K, (cy+ry)*K], fill=fill)
def rrect(d, x0, y0, x1, y1, r, fill): d.rounded_rectangle([x0*K, y0*K, x1*K, y1*K], r*K, fill=fill)
WHITE_HI = (255, 255, 255, 110)

# ---------------------------------------------------------------- nav
def shop():
    c = Canvas(); red = hx("#E5483F"); gold = hx("#FFC83D")
    c.put(lambda d: (d.polygon(P((40, 96), (216, 96), (206, 214), (50, 214)), fill=hx("#C98F0A")),
                     rrect(d, 40, 72, 216, 104, 8, red)))
    c.put(lambda d: d.polygon(P((60, 104), (196, 104), (190, 200), (66, 200)), fill=hx("#FFD76A")), outline=6)
    c.hi(lambda d: [d.rectangle([x*K, 72*K, (x+22)*K, 104*K], fill=(255, 255, 255, 235)) for x in (62, 106, 150)])
    c.hi(lambda d: rrect(d, 46, 76, 90, 84, 3, WHITE_HI))
    c.put(lambda d: ell(d, 128, 152, 30, 30, gold), outline=6)
    c.hi(lambda d: ell(d, 120, 142, 12, 9, WHITE_HI))
    return c.save("nav_shop")

def cards():
    c = Canvas()
    for i, (dx, rot, col) in enumerate([(-34, -16, hx("#3DA5FF")), (0, 0, hx("#B15CFF")), (34, 16, hx("#FFC83D"))]):
        l = c.layer(); d = ImageDraw.Draw(l)
        rrect(d, 88, 52, 168, 196, 10, col)
        rrect(d, 100, 66, 156, 130, 6, lt(col, 0.45))
        rrect(d, 100, 140, 156, 160, 5, sh(col, 0.7))
        l = l.rotate(-rot, center=((128+dx*0.2)*K, 200*K), resample=Image.BICUBIC)
        l = ImageChops.offset(l, dx*K, 0)
        a = l.split()[3]; ol = a.filter(ImageFilter.MaxFilter(11 * K // 2 * 2 + 1))
        ink = Image.new("RGBA", (SZ, SZ), INK); ink.putalpha(ol)
        c.img.alpha_composite(ink); c.img.alpha_composite(l)
    return c.save("nav_cards")

def battle():
    c = Canvas()
    def sword(angle, col):
        l = c.layer(); d = ImageDraw.Draw(l)
        d.polygon(P((122, 24), (134, 24), (138, 150), (118, 150)), fill=(225, 232, 245, 255))
        d.polygon(P((128, 24), (134, 24), (138, 150), (128, 150)), fill=(170, 182, 205, 255))
        rrect(d, 92, 148, 164, 166, 7, col)
        rrect(d, 120, 164, 136, 214, 6, sh(col, 0.6))
        ell(d, 128, 222, 12, 12, col)
        l = l.rotate(angle, center=(128*K, 128*K), resample=Image.BICUBIC)
        a = l.split()[3]; ol = a.filter(ImageFilter.MaxFilter(11 * K // 2 * 2 + 1))
        ink = Image.new("RGBA", (SZ, SZ), INK); ink.putalpha(ol)
        c.img.alpha_composite(ink); c.img.alpha_composite(l)
    sword(40, hx("#FFC83D")); sword(-40, hx("#FF7A3D"))
    return c.save("nav_battle")

def lab():
    c = Canvas(); green = hx("#4ADE80")
    c.put(lambda d: d.polygon(P((98, 36), (158, 36), (158, 96), (206, 184), (190, 214), (66, 214), (50, 184), (98, 96)), fill=(220, 240, 255, 255)))
    c.put(lambda d: d.polygon(P((70, 150), (186, 150), (206, 186), (190, 210), (66, 210), (50, 186)), fill=green), outline=0)
    c.hi(lambda d: [ell(d, x, y, r, r, (255, 255, 255, 190)) for x, y, r in ((100, 176, 9), (136, 186, 6), (150, 164, 5))])
    c.put(lambda d: rrect(d, 88, 26, 168, 46, 8, hx("#9A6B3F")), outline=6)
    c.hi(lambda d: rrect(d, 106, 52, 116, 120, 4, WHITE_HI))
    return c.save("nav_lab")

def story():
    c = Canvas(); red = hx("#E5483F")
    c.put(lambda d: (rrect(d, 38, 50, 218, 206, 10, hx("#7A3FB5")),))
    c.put(lambda d: (d.polygon(P((50, 62), (122, 74), (122, 206), (50, 194)), fill=(255, 244, 214, 255)),
                     d.polygon(P((206, 62), (134, 74), (134, 206), (206, 194)), fill=(255, 238, 196, 255))), outline=4)
    c.hi(lambda d: [d.line([P((62+i*0, 96+i*18), (108, 100+i*18))[0], P((62, 96+i*18), (108, 102+i*18))[1]], fill=(150, 120, 80, 255), width=5*K) for i in range(4)])
    c.hi(lambda d: [d.line([P((148, 100+i*18), (194, 96+i*18))[0], P((148, 100+i*18), (194, 96+i*18))[1]], fill=(150, 120, 80, 255), width=5*K) for i in range(4)])
    c.put(lambda d: d.polygon(P((172, 40), (190, 40), (190, 104), (181, 94), (172, 104)), fill=red), outline=5)
    return c.save("nav_story")

# ---------------------------------------------------------------- currencies
def jara():
    """The game's own coin: a gold rim around an emerald face with a four-point sparkle."""
    c = Canvas(); g = hx("#FFC83D"); e = hx("#1FBF8F")
    c.put(lambda d: ell(d, 128, 128, 104, 104, sh(g, 0.8)), outline=8)
    c.hi(lambda d: ell(d, 128, 128, 90, 90, g))
    c.hi(lambda d: (ell(d, 128, 128, 90, 90, g), d.pieslice([38*K, 38*K, 218*K, 218*K], 200, 340, fill=lt(g, 0.35))))
    c.hi(lambda d: ell(d, 128, 128, 68, 68, sh(e, 0.7)))
    c.hi(lambda d: ell(d, 128, 126, 64, 64, e))
    c.hi(lambda d: d.pieslice([64*K, 62*K, 192*K, 190*K], 200, 340, fill=lt(e, 0.3)))
    def star(d):
        w = hx("#FFF6D0")
        d.polygon(P((128, 62), (140, 114), (194, 128), (140, 142), (128, 196), (116, 142), (62, 128), (116, 114)), fill=w)
    c.hi(star)
    return c.save("cur_jara")

def gem():
    c = Canvas(); p = hx("#B15CFF")
    c.put(lambda d: d.polygon(P((128, 28), (206, 82), (176, 214), (80, 214), (50, 82)), fill=p), outline=8)
    c.hi(lambda d: d.polygon(P((128, 28), (206, 82), (128, 104)), fill=lt(p, 0.45)))
    c.hi(lambda d: d.polygon(P((128, 28), (50, 82), (128, 104)), fill=lt(p, 0.25)))
    c.hi(lambda d: d.polygon(P((50, 82), (128, 104), (80, 214)), fill=sh(p, 0.8)))
    c.hi(lambda d: d.polygon(P((206, 82), (128, 104), (176, 214)), fill=sh(p, 0.65)))
    c.hi(lambda d: d.polygon(P((128, 104), (80, 214), (176, 214)), fill=sh(p, 0.9)))
    c.hi(lambda d: d.polygon(P((92, 74), (112, 62), (118, 76), (100, 88)), fill=(255, 255, 255, 190)))
    return c.save("cur_gem")

def bolt():
    c = Canvas(); cy = hx("#4FE3F5")
    c.put(lambda d: d.polygon(P((150, 18), (62, 138), (118, 138), (96, 238), (198, 106), (138, 106)), fill=cy), outline=9)
    c.hi(lambda d: d.polygon(P((150, 34), (92, 116), (126, 116), (122, 150), (160, 100), (128, 100)), fill=lt(cy, 0.5)))
    return c.save("cur_bolt")

def hype():
    c = Canvas(); o = hx("#FF8A1F")
    c.put(lambda d: d.polygon(P((128, 18), (170, 84), (216, 100), (186, 150), (190, 214), (128, 192), (66, 214), (70, 150), (40, 100), (86, 84)), fill=o), outline=9)
    c.hi(lambda d: d.polygon(P((128, 56), (150, 98), (184, 108), (162, 142), (164, 176), (128, 164), (92, 176), (94, 142), (72, 108), (106, 98)), fill=hx("#FFD56A")))
    return c.save("cur_hype")

# ---------------------------------------------------------------- powerups (badge + glyph)
def badge(c, col):
    c.put(lambda d: rrect(d, 14, 14, 242, 242, 52, sh(col, 0.82)), outline=7)
    c.hi(lambda d: rrect(d, 22, 22, 234, 226, 44, col))
    c.hi(lambda d: rrect(d, 30, 28, 226, 110, 36, (255, 255, 255, 60)))

def pu_jollof():
    c = Canvas(); badge(c, hx("#E5483F"))
    c.put(lambda d: d.chord([62*K, 84*K, 194*K, 216*K], 0, 180, fill=hx("#F2F2F2")), outline=6)
    c.hi(lambda d: d.pieslice([72*K, 96*K, 184*K, 208*K], 180, 360, fill=hx("#FF5A1F")))
    c.hi(lambda d: [ell(d, x, y, 5, 5, hx("#FFE9A0")) for x, y in ((100, 142), (124, 136), (148, 144), (112, 156), (138, 158))])
    c.put(lambda d: d.polygon(P((140, 34), (104, 98), (128, 98), (112, 150), (166, 80), (140, 80), (156, 34)), fill=hx("#FFE24A")), outline=5)
    return c.save("pu_jollof_boost")

def pu_owambe():
    c = Canvas(); badge(c, hx("#E0368F"))
    c.put(lambda d: (d.polygon(P((52, 160), (84, 70), (128, 46), (172, 70), (204, 160), (176, 196), (80, 196)), fill=hx("#FFC83D")),), outline=6)
    c.hi(lambda d: d.polygon(P((84, 70), (128, 46), (118, 120), (92, 140)), fill=hx("#FFE690")))
    c.hi(lambda d: [d.arc([(60+i*8)*K, (112+i*20)*K, (196-i*8)*K, (150+i*20)*K], 0, 180, fill=hx("#B8760A"), width=6*K) for i in range(3)])
    c.hi(lambda d: [d.rectangle([x*K, y*K, (x+9)*K, (y+16)*K], fill=col) for x, y, col in ((44, 40, hx("#4FE3F5")), (196, 38, hx("#FFFFFF")), (60, 214, hx("#7CFF8A")), (186, 210, hx("#4FE3F5")))])
    return c.save("pu_owambe_rush")

def pu_agbada():
    c = Canvas(); badge(c, hx("#2F6FE0"))
    c.put(lambda d: d.polygon(P((128, 38), (200, 62), (200, 132), (128, 214), (56, 132), (56, 62)), fill=hx("#FFC83D")), outline=7)
    c.hi(lambda d: d.polygon(P((128, 54), (186, 72), (186, 130), (128, 196), (70, 130), (70, 72)), fill=hx("#3C7CF0")))
    c.hi(lambda d: (d.polygon(P((128, 76), (160, 118), (128, 160), (96, 118)), fill=hx("#FFE690")), d.polygon(P((128, 94), (146, 118), (128, 142), (110, 118)), fill=hx("#3C7CF0"))))
    c.hi(lambda d: d.polygon(P((74, 76), (108, 64), (108, 130), (84, 120)), fill=(255, 255, 255, 70)))
    return c.save("pu_agbada_shield")

def pu_danfo():
    c = Canvas(); badge(c, hx("#F0A818"))
    c.put(lambda d: rrect(d, 40, 82, 216, 176, 18, hx("#FFD83A")), outline=7)
    c.hi(lambda d: d.rectangle([40*K, 128*K, 216*K, 144*K], fill=INK))
    c.hi(lambda d: [rrect(d, x, 92, x+30, 122, 5, hx("#BDEBFF")) for x in (52, 92, 132)])
    c.hi(lambda d: rrect(d, 172, 92, 206, 122, 5, hx("#BDEBFF")))
    c.put(lambda d: [ell(d, x, 180, 17, 17, hx("#3A3A4A")) for x in (80, 178)], outline=5)
    c.hi(lambda d: [ell(d, x, 180, 7, 7, hx("#C8C8D8")) for x in (80, 178)])
    c.hi(lambda d: [d.line([P((14, y))[0], P((38+o, y))[0]], fill=(255, 255, 255, 220), width=6*K) for y, o in ((100, 0), (124, 12), (150, 0))])
    return c.save("pu_danfo_dash")

def pu_pepper():
    c = Canvas(); badge(c, hx("#E8742A"))
    c.put(lambda d: d.chord([52*K, 80*K, 204*K, 232*K], 0, 180, fill=hx("#8A4B2A")), outline=7)
    c.hi(lambda d: ell(d, 128, 156, 72, 13, hx("#D9481F")))
    c.hi(lambda d: ell(d, 128, 154, 60, 8, hx("#FF7A3D")))
    c.hi(lambda d: [d.arc([(88+i*30)*K, (40+(i%2)*6)*K, (112+i*30)*K, (96)*K], 80, 280, fill=(255, 255, 255, 200), width=7*K) for i in range(3)])
    c.put(lambda d: d.polygon(P((176, 84), (214, 112), (200, 140), (176, 118), (164, 96)), fill=hx("#E5282A")), outline=5)
    c.hi(lambda d: d.polygon(P((164, 96), (176, 84), (186, 78), (176, 94)), fill=hx("#4ADE80")))
    return c.save("pu_pepper_soup")

def pu_pride():
    c = Canvas(); badge(c, hx("#0E9A55"))
    c.put(lambda d: d.polygon(P((128, 28), (150, 92), (214, 92), (162, 130), (182, 196), (128, 156), (74, 196), (94, 130), (42, 92), (106, 92)), fill=hx("#FFC83D")), outline=7)
    c.hi(lambda d: d.polygon(P((128, 56), (142, 100), (188, 100), (152, 126), (164, 168), (128, 142), (92, 168), (104, 126), (68, 100), (114, 100)), fill=hx("#FFFFFF")))
    c.hi(lambda d: d.polygon(P((128, 76), (138, 106), (170, 106), (144, 124), (152, 150), (128, 134), (104, 150), (112, 124), (86, 106), (118, 106)), fill=hx("#0E9A55")))
    return c.save("pu_naija_pride")

def pu_wahala():
    c = Canvas(); badge(c, hx("#7A3FB5"))
    c.put(lambda d: d.polygon(P((128, 20), (146, 64), (190, 44), (176, 90), (226, 96), (188, 128), (226, 156), (176, 160), (190, 206), (146, 188), (128, 232), (110, 188), (66, 206), (80, 160), (30, 156), (68, 128), (30, 96), (80, 90), (66, 44), (110, 64)), fill=hx("#FF8A1F")), outline=0)
    c.put(lambda d: ell(d, 118, 148, 54, 54, hx("#2B2B3A")), outline=7)
    c.hi(lambda d: ell(d, 100, 130, 16, 11, (255, 255, 255, 110)))
    c.put(lambda d: d.line([P((146, 108))[0], P((166, 74))[0], P((186, 66))[0]], fill=hx("#C98F0A"), width=9*K), outline=5)
    c.hi(lambda d: (ell(d, 188, 64, 11, 11, hx("#FFE24A")), ell(d, 188, 64, 5, 5, hx("#FFFFFF"))))
    c.hi(lambda d: (rrect(d, 112, 124, 124, 156, 5, hx("#FF4F4F")), ell(d, 118, 168, 6.5, 6.5, hx("#FF4F4F"))))
    return c.save("pu_wahala_bomb")

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    fns = [shop, cards, battle, lab, story, jara, gem, bolt, hype, pu_jollof, pu_owambe, pu_agbada, pu_danfo, pu_pepper, pu_pride, pu_wahala]
    ims = [f() for f in fns]
    sheet = Image.new("RGBA", (N * 4, N * 4), hx("#22388F"))
    for i, im in enumerate(ims): sheet.alpha_composite(im, ((i % 4) * N, (i // 4) * N))
    if len(sys.argv) > 1: sheet.convert("RGB").save(sys.argv[1])
    print(len(ims), "icons ->", os.path.normpath(OUT))
