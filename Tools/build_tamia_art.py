"""Export Tamia's 51 selected PNGs. Requires Pillow. Run from any directory."""
import csv
import hashlib
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
ART = ROOT / 'docs/art/Tamia'
TARGET = ROOT / 'Textures/NullIE/Tamia'
DIRECTIONS = ('east', 'south', 'north')
# Measured body axis on each square canvas, plus common ground line per view.
# Retain the head end (right, bottom, top) across live stages, not each crop's center.
# Silk's mature silk skirt is wider than it is tall; reserve space for it in all stages.
PAWNS = {
    'Bee': (256, (.91, .80, .80)),
    'Silk': (256, (.92, .765, .85)),
    'Smith': (384, (.92, .86, .86)),
    'Queen': (512, (.92, .78, .64)),
}
SINGLE = {
    'Building/Hive': (512, .67), 'Building/SampleBox': (256, .86),
    'Plant/SunAlgae': (128, .90), 'UI/Wave': (64, .875),
    'Item/Core': (128, .76), 'Item/InsectSilk': (128, .82),
    'Item/SunHoney': (128, .78), 'Item/SoilSac': (128, .81), 'Item/MedicalGel': (128, .82),
}


def selected():
    for name, (size, spans) in PAWNS.items():
        stages = {'': '', 'Dry': 'dry'} if name == 'Queen' else {
            '0': 'empty', '1': 'mid', '2': 'round' if name == 'Bee' else '', 'Dry': 'dry'}
        for suffix, prefix in stages.items():
            for direction, span in zip(DIRECTIONS, spans):
                yield (name, prefix + direction, f'Pawn/{name}{suffix}_{direction}', size, span, direction)
    for dest, (size, span) in SINGLE.items():
        group, name = dest.split('/')
        yield group, name, dest, size, span, None


def render(source, size, span, direction):
    with Image.open(source) as im:
        assert im.mode == 'RGBA', source
        box = im.getchannel('A').point(lambda a: 255 if a >= 8 else 0).getbbox()
        assert box and box[0] and box[1] and box[2] < im.width and box[3] < im.height, source
        body = im.crop((box[0]-1, box[1]-1, box[2]+1, box[3]+1))
    axis = body.width if direction == 'east' else body.height if direction else max(body.size)
    scale = min(size * span / axis, size * .92 / max(body.size))
    w, h = round(body.width * scale), round(body.height * scale)
    x = (size - w) // 2
    # Fixed foot line for side-on poses; vertical views keep a fixed longitudinal span.
    y = round(size * .75) - h if direction == 'east' else (size - h) // 2
    assert x >= 4 and y >= 4 and x+w <= size-4 and y+h <= size-4, source
    canvas = Image.new('RGBA', (size, size))
    canvas.alpha_composite(body.resize((w, h), Image.Resampling.LANCZOS), (x, y))
    return canvas


def main():
    rows = []
    for group, stem, dest, size, span, direction in selected():
        # Fail on competing drafts instead of silently picking an unreviewed one.
        source, = (ART / group).glob(stem+'[0-9][0-9]/raw.png')
        png = render(source, size, span, direction)
        path = TARGET / (dest+'.png')
        path.parent.mkdir(exist_ok=True, parents=True)
        path_to_root = lambda f: f.relative_to(ROOT).as_posix()
        png.save(path)
        rows.append((path_to_root(path), path_to_root(source), size,
                     hashlib.sha256(path.read_bytes()).hexdigest()))
    assert len(rows) == len(set(r[1] for r in rows)) == 51
    with (ROOT/'docs/塔米亚运行贴图.csv').open('w', encoding='utf-8-sig', newline='') as f:
        writer = csv.writer(f, lineterminator='\n')
        writer.writerow(('path', 'source', 'size', 'sha256'))
        writer.writerows(rows)
    print('Tamia: 51 RGBA textures exported')


if __name__ == '__main__':
    main()
