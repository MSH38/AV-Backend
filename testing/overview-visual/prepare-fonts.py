"""Materialize the exact Manrope weight instances WPF's non-variable font engine needs."""
import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).parent / '.packages'))
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
root = Path(__file__).resolve().parents[2] / 'src/AVSystem.Desktop/Assets/Fonts'
for weight in (400, 500, 550, 600, 650, 700, 750, 800):
    font = instantiateVariableFont(TTFont(root / 'Manrope-variable.ttf'), {'wght': weight}, inplace=True)
    # Separate families retain CSS intermediate weights without WPF synthesizing bold.
    family = f'Manrope {weight}'
    for record in font['name'].names:
        if record.nameID in (1, 16): record.string = family.encode(record.getEncoding())
        elif record.nameID in (2, 17): record.string = 'Regular'.encode(record.getEncoding())
        elif record.nameID == 4: record.string = family.encode(record.getEncoding())
        elif record.nameID == 6: record.string = f'Manrope-{weight}'.encode(record.getEncoding())
    font.save(root / f'Manrope-{weight}.ttf')
