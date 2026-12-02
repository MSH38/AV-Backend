"""Inspect native text rasterization without smoothing or hiding pixel differences."""
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / '.packages'))
from PIL import Image, ImageDraw

sources = (
    ('Independent Lovable reference', 'reference-1360x820.png'),
    ('Before: forced grayscale, unsnapped layout', 'wpf-final.png'),
    ('After: ClearType, pixel-aligned layout', 'wpf-text-corrected.png'),
)
regions = ((252, 88, 650, 145), (20, 238, 210, 348), (322, 266, 502, 332))
width, column = 1220, 405
result = Image.new('RGB', (width, 650), 'white')
draw = ImageDraw.Draw(result)
for index, (label, filename) in enumerate(sources):
    x, y = index * column, 10
    draw.text((x + 5, y), label, fill='black')
    original = Image.open(ROOT / filename).convert('RGB')
    y += 25
    for region in regions:
        crop = original.crop(region)
        result.paste(crop, (x + 5, y))
        y += crop.height + 10
    draw.text((x + 5, y), 'Navigation detail: 2x nearest-neighbor zoom', fill='black')
    y += 20
    crop = original.crop((20, 238, 210, 348))
    result.paste(crop.resize((380, 220), Image.Resampling.NEAREST), (x + 5, y))
result.save(ROOT / 'text-detail-comparison.png')
