"""Generate our own app mark: a small record with a progress arc."""
from pathlib import Path
from PIL import Image, ImageDraw

destination = Path(__file__).resolve().parents[1] / "SpotifyToGo" / "Assets"
destination.mkdir(parents=True, exist_ok=True)
image = Image.new("RGBA", (256, 256))
draw = ImageDraw.Draw(image)
draw.rounded_rectangle((8, 8, 248, 248), radius=56, fill="#1C1E21")
draw.ellipse((48, 48, 208, 208), outline="#39483F", width=20)
draw.arc((48, 48, 208, 208), start=270, end=500, fill="#1ED760", width=20)
draw.ellipse((111, 111, 145, 145), fill="#F4F6F5")
image.save(destination / "App.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
