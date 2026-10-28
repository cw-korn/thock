"""Draws the keycap icon and writes src/Thock/Assets/thock.ico (all Windows sizes)."""
from pathlib import Path
from PIL import Image, ImageDraw

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
outline = (90, 38, 58, 255)
# skirt (the sides of the cap) and its darker lower edge
d.rounded_rectangle((40, 70, S - 40, S - 40), radius=210, fill=outline)
d.rounded_rectangle((90, 110, S - 90, S - 90), radius=170, fill=(226, 120, 150, 255))
d.rounded_rectangle((90, 300, S - 90, S - 90), radius=170, fill=(196, 92, 124, 255))
# dished top face
d.rounded_rectangle((200, 150, S - 200, S - 300), radius=130, fill=(250, 206, 218, 255))
# a little legend dot
d.ellipse((S / 2 - 70, 330, S / 2 + 70, 470), fill=outline)

out = Path(__file__).resolve().parents[1] / "src/Thock/Assets/thock.ico"
img.save(out, sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)])
img.resize((256, 256), Image.LANCZOS).save(out.with_name("thock.png"))
print(out)
