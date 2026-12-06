"""Generates the Microsoft Store / MSIX tile and logo images from assets/branding/folio-logo-v1.png.
Run from the repository root:  python3 packaging/msix/make-assets.py   (needs Pillow)"""
from pathlib import Path
from PIL import Image

root = Path(__file__).resolve().parents[2]
source = Image.open(root / "assets/branding/folio-logo-v1.png").convert("RGBA")
bounds = source.getbbox()
logo = source.crop(bounds)  # trim the empty margin so the mark fills its tile
out = root / "packaging/msix/Assets"
out.mkdir(parents=True, exist_ok=True)


def tile(name, width, height, fill=0.72):
    canvas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    box = min(width, height) * fill
    scale = min(box / logo.width, box / logo.height)
    size = (max(1, round(logo.width * scale)), max(1, round(logo.height * scale)))
    mark = logo.resize(size, Image.LANCZOS)
    canvas.alpha_composite(mark, ((width - size[0]) // 2, (height - size[1]) // 2))
    canvas.save(out / name)


for scale in (100, 125, 150, 200, 400):
    f = scale / 100
    tile(f"Square44x44Logo.scale-{scale}.png", round(44 * f), round(44 * f), .9)
    tile(f"Square150x150Logo.scale-{scale}.png", round(150 * f), round(150 * f))
    tile(f"Wide310x150Logo.scale-{scale}.png", round(310 * f), round(150 * f), .75)
    tile(f"StoreLogo.scale-{scale}.png", round(50 * f), round(50 * f), .9)
# The manifest names these unqualified files and makeappx requires them to exist; Windows scales them (drawn at 200 %).
tile("Square44x44Logo.png", 88, 88, .9)
tile("Square150x150Logo.png", 300, 300)
tile("Wide310x150Logo.png", 620, 300, .75)
tile("StoreLogo.png", 100, 100, .9)
for size in (16, 24, 32, 48, 256):
    tile(f"Square44x44Logo.targetsize-{size}.png", size, size, .95)
    tile(f"Square44x44Logo.targetsize-{size}_altform-unplated.png", size, size, .95)
listing = root / "packaging/store"
listing.mkdir(parents=True, exist_ok=True)
out_package = out
out = listing
tile("StoreListingLogo-300.png", 300, 300, .8)  # uploaded in Partner Center, not part of the package
out = out_package
print("wrote", len(list(out.glob("*.png"))), "images to", out)
