# Generuje src/AppBar.App/appbar.ico: ciemny zaokrąglony pasek z trzema kolorowymi kafelkami.
from PIL import Image, ImageDraw
import sys
out = sys.argv[1]
S = 256
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle((8, 70, 248, 186), radius=44, fill=(30, 32, 42, 245), outline=(255, 255, 255, 70), width=5)
tiles = [((74, 158, 255), (40, 110, 220)), ((255, 205, 86), (225, 160, 40)), ((86, 214, 140), (40, 170, 100))]
x = 34
for top, bottom in tiles:
    t = Image.new("RGBA", (56, 56))
    td = ImageDraw.Draw(t)
    for yy in range(56):
        k = yy / 55
        c = tuple(int(top[i] * (1 - k) + bottom[i] * k) for i in range(3)) + (255,)
        td.line((0, yy, 55, yy), fill=c)
    mask = Image.new("L", (56, 56), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, 55, 55), radius=14, fill=255)
    img.paste(t, (x, 100), mask)
    x += 66
img.save(out, sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (256, 256)])
print("ok", out)
