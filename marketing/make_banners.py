"""Generate QR promo banners for Old Windows Partition Cleaner.
Run: python marketing/make_banners.py   (needs: pip install pillow qrcode[pil])
"""
import os
import qrcode
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "banners")
os.makedirs(OUT, exist_ok=True)

SITE = "https://oldwincleaner-ads.vercel.app/"
FONT_B = r"C:\Windows\Fonts\segoeuib.ttf"
FONT_R = r"C:\Windows\Fonts\segoeui.ttf"


def font(bold, size):
    return ImageFont.truetype(FONT_B if bold else FONT_R, size)


def qr_image(src, size):
    qr = qrcode.QRCode(error_correction=qrcode.constants.ERROR_CORRECT_Q, box_size=10, border=2)
    qr.add_data(SITE + "?src=" + src)
    qr.make(fit=True)
    img = qr.make_image(fill_color="#0F172A", back_color="white").convert("RGB")
    return img.resize((size, size), Image.NEAREST)


def gradient(w, h):
    top, bot = (8, 21, 46), (33, 97, 201)
    img = Image.new("RGB", (w, h))
    px = img.load()
    for y in range(h):
        for x in range(w):
            t = min(1.0, (x / w) * 0.55 + (y / h) * 0.45)
            px[x, y] = tuple(int(top[i] + (bot[i] - top[i]) * t) for i in range(3))
    glow = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(glow)
    d.ellipse([w * 0.55, -h * 0.3, w * 1.25, h * 0.7], fill=(56, 189, 248, 70))
    glow = glow.filter(ImageFilter.GaussianBlur(max(w, h) // 14))
    img = Image.alpha_composite(img.convert("RGBA"), glow).convert("RGB")
    return img


def pill(d, xy, text, fnt, fill, fg):
    x, y, w, h = xy
    d.rounded_rectangle([x, y, x + w, y + h], radius=h // 2, fill=fill)
    d.text((x + w / 2, y + h / 2), text, font=fnt, fill=fg, anchor="mm")


def qr_card(img, qr, x, y, size, label_font):
    pad = size // 14
    card = Image.new("RGBA", (size + pad * 2, size + pad * 2 + label_font.size + 14), (0, 0, 0, 0))
    cd = ImageDraw.Draw(card)
    cd.rounded_rectangle([0, 0, card.width - 1, card.height - 1], radius=pad * 2, fill="white")
    card.paste(qr.resize((size, size), Image.NEAREST), (pad, pad))
    cd.text((card.width / 2, size + pad + 8 + label_font.size / 2), "Scan to download",
            font=label_font, fill="#1D4ED8", anchor="mm")
    img.paste(card, (x, y), card)
    return card.size


def banner(name, w, h, layout, src):
    img = gradient(w, h)
    d = ImageDraw.Draw(img)
    s = min(w, h)
    qr = qr_image(src, 600)
    if layout == "wide":
        d.text((w * 0.06, h * 0.12), "FREE  |  OPEN SOURCE  |  WINDOWS 10/11", font=font(True, int(h * 0.04)), fill="#BAE6FD")
        d.text((w * 0.06, h * 0.22), "Clean your old", font=font(True, int(h * 0.12)), fill="white")
        d.text((w * 0.06, h * 0.38), "Windows partition", font=font(True, int(h * 0.12)), fill="white")
        d.text((w * 0.06, h * 0.58), "Reclaim 100+ GB without formatting.\nKeeps Desktop, Documents, Pictures & OneDrive.",
               font=font(False, int(h * 0.05)), fill="#DBEAFE", spacing=8)
        pill(d, (int(w * 0.06), int(h * 0.80), int(w * 0.42), int(h * 0.11)), "oldwincleaner-ads.vercel.app",
             font(True, int(h * 0.045)), "white", "#0F172A")
        qs = int(h * 0.52)
        cw = qs + qs // 14 * 2
        qr_card(img, qr, w - cw - int(w * 0.06), int(h * 0.12), qs, font(True, int(h * 0.04)))
    elif layout == "square":
        d.text((w / 2, h * 0.08), "FREE  |  OPEN SOURCE", font=font(True, int(s * 0.038)), fill="#BAE6FD", anchor="mm")
        d.text((w / 2, h * 0.17), "Old Windows drive", font=font(True, int(s * 0.09)), fill="white", anchor="mm")
        d.text((w / 2, h * 0.255), "eating your space?", font=font(True, int(s * 0.09)), fill="white", anchor="mm")
        d.text((w / 2, h * 0.355), "Safely wipe Windows, Program Files & caches\nwhile keeping your personal files.",
               font=font(False, int(s * 0.036)), fill="#DBEAFE", anchor="mm", align="center", spacing=8)
        qs = int(s * 0.33)
        cw = qs + qs // 14 * 2
        qr_card(img, qr, (w - cw) // 2, int(h * 0.45), qs, font(True, int(s * 0.036)))
        pill(d, (int(w * 0.2), int(h * 0.89), int(w * 0.6), int(h * 0.07)), "oldwincleaner-ads.vercel.app",
             font(True, int(s * 0.036)), "white", "#0F172A")
    elif layout == "story":
        d.text((w / 2, h * 0.07), "FREE  |  OPEN SOURCE", font=font(True, int(w * 0.04)), fill="#BAE6FD", anchor="mm")
        d.text((w / 2, h * 0.14), "Old Windows", font=font(True, int(w * 0.11)), fill="white", anchor="mm")
        d.text((w / 2, h * 0.19), "partition?", font=font(True, int(w * 0.11)), fill="white", anchor="mm")
        d.text((w / 2, h * 0.27), "Reclaim 100+ GB in minutes.\nPersonal files stay safe.",
               font=font(False, int(w * 0.045)), fill="#DBEAFE", anchor="mm", align="center", spacing=10)
        qs = int(w * 0.62)
        cw = qs + qs // 14 * 2
        qr_card(img, qr, (w - cw) // 2, int(h * 0.36), qs, font(True, int(w * 0.045)))
        pill(d, (int(w * 0.12), int(h * 0.80), int(w * 0.76), int(h * 0.06)), "oldwincleaner-ads.vercel.app",
             font(True, int(w * 0.042)), "white", "#0F172A")
        d.text((w / 2, h * 0.9), "Windows 10 / 11  |  v1.5.1", font=font(False, int(w * 0.035)), fill="#BAE6FD", anchor="mm")
    elif layout == "leader":
        d.text((h * 0.3, h * 0.22), "Old Windows Partition Cleaner", font=font(True, int(h * 0.30)), fill="white")
        d.text((h * 0.3, h * 0.58), "Free  |  Reclaim 100+ GB  |  Keeps your personal files", font=font(False, int(h * 0.2)), fill="#DBEAFE")
        qs = h - 12
        img.paste(qr_image(src, qs).convert("RGB"), (w - qs - 8, 6))
        d.text((w - qs - 20, h / 2), "Scan to get it >>", font=font(True, int(h * 0.22)), fill="white", anchor="rm")
    path = os.path.join(OUT, name)
    img.save(path, quality=95)
    print("saved", path)


banner("banner_social_1200x628.png", 1200, 628, "wide", "qr_social")
banner("banner_square_1080x1080.png", 1080, 1080, "square", "qr_square")
banner("banner_story_1080x1920.png", 1080, 1920, "story", "qr_story")
banner("banner_leaderboard_1456x180.png", 1456, 180, "leader", "qr_leader")
qr_image("qr_standalone", 1000).save(os.path.join(OUT, "qr_only_1000.png"))
print("done")



# ---------------- 9:16 posters ----------------
def poster_light():
    w, h = 1080, 1920
    img = Image.new("RGB", (w, h), "#EAF3FF")
    px = img.load()
    for y in range(h):
        t = y / h
        c = (int(232 + (248 - 232) * t), int(243 + (250 - 243) * t), int(255 + (252 - 255) * t))
        for x in range(w):
            px[x, y] = c
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([60, 70, w - 60, 190], radius=60, fill="#DBEAFE")
    d.text((w / 2, 130), "FREE  |  OPEN SOURCE  |  WINDOWS 10/11", font=font(True, 34), fill="#1D4ED8", anchor="mm")
    d.text((w / 2, 330), "Reclaim 100+ GB", font=font(True, 112), fill="#0F172A", anchor="mm")
    d.text((w / 2, 450), "from your old", font=font(True, 112), fill="#0F172A", anchor="mm")
    d.text((w / 2, 570), "Windows drive", font=font(True, 112), fill="#2563EB", anchor="mm")
    items = ["Deletes Windows, Program Files & caches",
             "Keeps Desktop, Documents, Pictures",
             "Never touches your running C: drive",
             "Dry-run preview before anything is deleted"]
    y = 720
    for it in items:
        d.ellipse([110, y, 160, y + 50], fill="#10B981")
        d.line([123, y + 26, 133, y + 37, 150, y + 14], fill="white", width=7)
        d.text((190, y + 25), it, font=font(False, 42), fill="#334155", anchor="lm")
        y += 90
    qs = 470
    qr = qr_image("qr_poster_light", qs)
    cw = qs + 70
    d.rounded_rectangle([(w - cw) // 2, 1110, (w + cw) // 2, 1110 + qs + 150], radius=50, fill="white", outline="#CBD5E1", width=3)
    img.paste(qr, ((w - qs) // 2, 1145))
    d.text((w / 2, 1145 + qs + 50), "Scan to download - free", font=font(True, 44), fill="#1D4ED8", anchor="mm")
    pill(d, (140, 1780, w - 280, 90), "oldwincleaner-ads.vercel.app", font(True, 44), "#2563EB", "white")
    img.save(os.path.join(OUT, "poster_9x16_light_1080x1920.png"), quality=95)
    print("saved light poster")


def poster_dark():
    w, h = 1080, 1920
    img = gradient(w, h)
    d = ImageDraw.Draw(img)
    d.text((w / 2, 190), "113 GB.", font=font(True, 200), fill="white", anchor="mm")
    d.text((w / 2, 380), "8 minutes.", font=font(True, 150), fill="#7DD3FC", anchor="mm")
    d.text((w / 2, 540), "1,002,586 files gone from an", font=font(False, 48), fill="#DBEAFE", anchor="mm")
    d.text((w / 2, 605), "old Windows partition.", font=font(False, 48), fill="#DBEAFE", anchor="mm")
    d.rounded_rectangle([90, 720, w - 90, 1010], radius=40, outline="#7DD3FC", width=3)
    d.text((w / 2, 790), "Your personal files stay safe", font=font(True, 52), fill="white", anchor="mm")
    d.text((w / 2, 880), "Desktop  |  Documents  |  Pictures\nDownloads  |  OneDrive  |  CrossDevice",
           font=font(False, 40), fill="#BAE6FD", anchor="mm", align="center", spacing=14)
    d.text((w / 2, 975), "Mandatory dry-run + typed confirmation", font=font(False, 34), fill="#93C5FD", anchor="mm")
    qs = 520
    qr = qr_image("qr_poster_dark", qs)
    cw = qs + 70
    d.rounded_rectangle([(w - cw) // 2, 1090, (w + cw) // 2, 1090 + cw + 70], radius=46, fill="white")
    img.paste(qr, ((w - qs) // 2, 1125))
    d.text((w / 2, 1125 + qs + 40), "Scan - it's free", font=font(True, 44), fill="#1D4ED8", anchor="mm")
    d.text((w / 2, 1790), "Old Windows Partition Cleaner", font=font(True, 56), fill="white", anchor="mm")
    d.text((w / 2, 1860), "oldwincleaner-ads.vercel.app", font=font(False, 38), fill="#BAE6FD", anchor="mm")
    img.save(os.path.join(OUT, "poster_9x16_dark_1080x1920.png"), quality=95)
    print("saved dark poster")


poster_light()
poster_dark()
