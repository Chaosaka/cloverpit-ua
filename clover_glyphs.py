import ctypes
from ctypes import wintypes as win
from dataclasses import dataclass
from functools import cache
import math
import random
import struct

from clover_assets import Reader, blob


class Fixed(ctypes.Structure):
    _fields_ = [("fraction", win.WORD), ("value", ctypes.c_short)]


class Matrix(ctypes.Structure):
    _fields_ = [(element, Fixed) for element in ("e11", "e12", "e21", "e22")]


class Metrics(ctypes.Structure):
    _fields_ = [
        ("width", win.UINT),
        ("height", win.UINT),
        ("origin", win.POINT),
        ("advance", ctypes.c_short),
        ("vertical_advance", ctypes.c_short),
    ]


@dataclass
class Letter:
    width: int
    height: int
    left: int
    top: int
    advance: int
    coverage: tuple


class WindowsFont:
    def __init__(self, family, size, weight=400):
        self.api = ctypes.WinDLL("gdi32")
        self.api.CreateCompatibleDC.argtypes = [win.HDC]
        self.api.CreateCompatibleDC.restype = win.HDC
        self.api.CreateFontW.argtypes = [ctypes.c_int] * 5 + [win.DWORD] * 8 + [win.LPCWSTR]
        self.api.CreateFontW.restype = win.HFONT
        self.api.SelectObject.argtypes = [win.HDC, win.HGDIOBJ]
        self.api.SelectObject.restype = win.HGDIOBJ
        self.api.DeleteObject.argtypes = [win.HGDIOBJ]
        self.api.DeleteDC.argtypes = [win.HDC]
        self.api.GetGlyphOutlineW.argtypes = [
            win.HDC, win.UINT, win.UINT, ctypes.POINTER(Metrics),
            win.DWORD, win.LPVOID, ctypes.POINTER(Matrix),
        ]
        self.api.GetGlyphOutlineW.restype = win.DWORD
        self.dc = self.api.CreateCompatibleDC(None)
        self.font = self.api.CreateFontW(-size, 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 4, 0, family)
        if not self.dc or not self.font:
            raise OSError("Could not create the Windows font rasterizer")
        self.previous = self.api.SelectObject(self.dc, self.font)
        self.matrix = Matrix(Fixed(0, 1), Fixed(0, 0), Fixed(0, 0), Fixed(0, 1))

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.api.SelectObject(self.dc, self.previous)
        self.api.DeleteObject(self.font)
        self.api.DeleteDC(self.dc)

    def rasterize(self, character):
        metrics = Metrics()
        gray_bitmap = 6
        codepoint = ord(character)
        size = self.api.GetGlyphOutlineW(self.dc, codepoint, gray_bitmap, metrics, 0, None, self.matrix)
        if size == 0xFFFFFFFF:
            raise RuntimeError(f"Windows font is missing U+{codepoint:04X}")
        result = ctypes.create_string_buffer(size)
        if size:
            output_size = self.api.GetGlyphOutlineW(
                self.dc, codepoint, gray_bitmap, metrics, size, result, self.matrix
            )
            assert output_size == size
        bitmap = result.raw
        stride = (metrics.width + 3) // 4 * 4
        coverage = tuple(tuple(bitmap[y * stride:y * stride + metrics.width]) for y in range(metrics.height))
        return Letter(metrics.width, metrics.height, metrics.origin.x, metrics.origin.y, metrics.advance, coverage)


def field_for_glyph(letter, padding):
    width = letter.width + padding * 2
    height = letter.height + padding * 2
    outline = set()
    for y, row in enumerate(reversed(letter.coverage)):
        for x, alpha in enumerate(row):
            if alpha >= 32:
                outline.add((x + padding, y + padding))
    assert outline
    ends = {(x, y) for x in range(width) for y in range(height)} - outline
    rows = []
    for y in range(height):
        row = []
        for x in range(width):
            filled = (x, y) in outline
            targets = ends if filled else outline
            dist = math.sqrt(min((x - qx) ** 2 + (y - qy) ** 2 for qx, qy in targets)) - 0.5
            if not filled:
                dist = -dist
            row.append(max(0, min(255, round(128 + dist * 128 / padding))))
        rows.append(bytes(row))
    return rows


class CyrillicFont:
    glyph_table = 0x1f128
    character_table = 0x21110

    def __init__(self, data):
        self.data = data
        glyphs = Reader(data, self.glyph_table)
        self.glyph_total = glyphs.i32()
        self.glyphs = [glyphs.read("I5f4if2I") for _ in range(self.glyph_total)]
        assert glyphs.pos == self.character_table
        chars = Reader(data, self.character_table)
        self.character_total = chars.i32()
        self.characters = {}
        for _ in range(self.character_total):
            element_type, code, glyph_id, scale = chars.read("IIIf")
            assert element_type == 1 and scale == 1.0
            self.characters[chr(code)] = glyph_id
        self.character_end = chars.pos
        assert chars.read("iiq") == (1, 0, 39)
        assert max(glyph[6] + glyph[8] for glyph in self.glyphs) < 2005

    def add(self, needed):
        glyph_data = []
        character_data = []
        pixels = []
        padding = 4
        column = 2006
        cursor = 104
        size = 2048
        first_id = max(glyph[0] for glyph in self.glyphs) + 1
        atlas_offset = 0x400000
        aliases = {"І": "I", "і": "i"}
        with WindowsFont("Arial", 32) as font:
            for char in sorted(set(needed) - self.characters.keys()):
                if char in aliases:
                    glyph_id = self.characters[aliases[char]]
                else:
                    letter = font.rasterize(char)
                    glyph_id = first_id + len(glyph_data)
                    assert column + letter.width + padding * 2 <= size
                    assert cursor + letter.height + padding * 2 <= size
                    glyph_data.append(struct.pack(
                        "<I5f4if2I", glyph_id, letter.width, letter.height,
                        letter.left, letter.top, letter.advance,
                        column + padding, cursor + padding, letter.width, letter.height,
                        1.0, 0, 0,
                    ))
                    for dy, raw in enumerate(field_for_glyph(letter, padding)):
                        start = atlas_offset + (cursor + dy) * size + column
                        pixels.append((start, start + len(raw), raw))
                    cursor += letter.height + 2 * padding + 2
                character_data.append(struct.pack("<IIIf", 1, ord(char), glyph_id, 1.0))

        sample = Reader(self.data, 0x12c)
        sample.blob()
        corpus = "".join(sorted(set(needed) | {
            c for c in self.characters if not ("\u0400" <= c <= "\u045f")
        }))
        changes = [
            (0x12c, sample.pos, blob(corpus)),
            (self.glyph_table, self.glyph_table + 4, struct.pack("<i", self.glyph_total + len(glyph_data))),
            (self.character_table, self.character_table,
             b"".join(glyph_data)),
            (self.character_table, self.character_table + 4,
             struct.pack("<i", self.character_total + len(character_data))),
            (self.character_end, self.character_end, b"".join(character_data)),
        ]
        return changes, pixels


def paint_line(pixels, width, height, text, baseline, font, color, jitter=None, left=None):
    letters = [font.rasterize(c) for c in text]
    advance = sum(letter.advance for letter in letters)
    cursor = (width - advance) // 2 if left is None else left
    assert 0 <= cursor <= width - advance
    for letter in letters:
        shift = jitter.randint(-2, 2) if jitter else 0
        for row, values in enumerate(letter.coverage):
            for col, coverage in enumerate(values):
                x = cursor + letter.left + col
                y = baseline - letter.top + row + shift
                if coverage == 0 or not (0 <= x < width and 0 <= y < height):
                    continue
                offset = (y * width + x) * 4
                alpha = min(255, coverage * 4)
                old = pixels[offset:offset + 4]
                if old[3] == 255:
                    pixels[offset:offset + 4] = bytes(
                        (color[i] * alpha + old[i] * (255 - alpha)) // 255 for i in range(3)
                    ) + b"\xff"
                else:
                    pixels[offset:offset+4] = bytes((*color, alpha))
        cursor += letter.advance


def plaque():
    w, h = 96, 32
    data = bytearray(w * h * 4)
    rng = random.Random(2851)
    for y in range(3, h - 3):
        for x in range(2, w - 2):
            distance_x = min(x - 2, 93 - x)
            distance_y = min(y - 3, 28 - y)
            if distance_x + distance_y < 2:
                continue
            border = min(distance_x, distance_y)
            color = (67, 47, 33) if border in (0, 3) else (177, 149, 104)
            variation = rng.randint(-11, 11)
            offset = (y * w + x) * 4
            data[offset:offset + 4] = bytes((*[base + variation for base in color], 255))
    with WindowsFont("Georgia", 12, 700) as font:
        paint_line(data, w, h, "Талісмани", 20, font, (38, 27, 20))
    return texture_mips(data, w, h)


def warning_sign():
    w, h = 96, 64
    data = bytearray(w * h * 4)
    rng = random.Random(283)
    with WindowsFont("Segoe Print", 19, 700) as font:
        paint_line(data, w, h, "НІКОМУ", 24, font, (167, 144, 100), rng)
    with WindowsFont("Segoe Print", 13, 700) as font:
        paint_line(data, w, h, "НЕ ДОВІРЯЙ", 49, font, (159, 34, 36), rng)
    return texture_mips(data, w, h)


def dlc_caption(pixels):
    width, height = 512, 256
    for top, bottom, left, right in ((104, 153, 200, 357), (156, 214, 202, 485)):
        for y in range(top, bottom):
            row = y * width * 4
            x = left
            while x < right:
                if pixels[row + x * 4 + 2] <= 21 or pixels[row + x * 4 + 3] <= 2:
                    x += 1
                    continue
                run = x
                while (x < right and pixels[row + x * 4 + 2] > 21
                       and pixels[row + x * 4 + 3] > 2):
                    x += 1
                before = pixels[row + (run - 1) * 4:row + run * 4]
                after = pixels[row + x * 4:row + (x + 1) * 4]
                span = x - run + 1
                for column in range(run, x):
                    weight = column - run + 1
                    start = row + column * 4
                    pixels[start:start + 4] = bytes(
                        (a * (span - weight) + b * weight + span // 2) // span
                        for a, b in zip(before, after)
                    )

    lettering = bytearray(width * height * 4)
    with WindowsFont("Segoe UI", 55) as font:
        paint_line(lettering, width, height, "ВЖЕ У", 148, font, (255, 255, 255), left=201)
        paint_line(lettering, width, height, "ПРОДАЖУ!", 200, font, (255, 255, 255), left=201)

    for y in range(104, 214):
        for x in range(200, 485):
            pos = (y * width + x) * 4
            top_alpha = lettering[pos + 3]
            if not top_alpha:
                continue
            bottom_alpha = pixels[pos + 3] * (255 - top_alpha)
            out_alpha = top_alpha * 255 + bottom_alpha
            pixels[pos:pos + 4] = bytes(
                (lettering[pos + i] * top_alpha * 255 + pixels[pos + i] * bottom_alpha + out_alpha // 2)
                // out_alpha for i in range(3)
            ) + bytes([(out_alpha + 127) // 255])


CARD_GLYPHS = {
    "К": ("#..#", "#.#.", "##..", "#.#.", "#..#", "#..#"),
    "А": (".##.", "#..#", "#..#", "####", "#..#", "#..#"),
    "Р": ("###.", "#..#", "#..#", "###.", "#...", "#..."),
    "Т": ("###", ".#.", ".#.", ".#.", ".#.", ".#."),
    "П": ("####", "#..#", "#..#", "#..#", "#..#", "#..#"),
    "М": ("#..#", "####", "####", "#..#", "#..#", "#..#"),
    "’": ("##", ".#", "#.", "..", "..", ".."),
    "Я": (".###", "#..#", "#..#", ".###", ".#.#", "#..#"),
    "І": ("###", ".#.", ".#.", ".#.", ".#.", "###"),
}


COMPACT_GLYPHS = {
    "А": (".#.", "#.#", "###", "#.#", "#.#"),
    "В": ("##.", "#.#", "##.", "#.#", "##."),
    "Г": ("###", "#..", "#..", "#..", "#.."),
    "Д": (".##.", ".#.#", ".#.#", "####", "#..#"),
    "И": ("#..#", "#.##", "#.#.", "##.#", "#..#"),
    "І": ("###", ".#.", ".#.", ".#.", "###"),
    "К": ("#.#", "#.#", "##.", "#.#", "#.#"),
    "М": ("#..#", "####", "#..#", "#..#", "#..#"),
    "Н": ("#.#", "#.#", "###", "#.#", "#.#"),
    "О": (".#.", "#.#", "#.#", "#.#", ".#."),
    "П": ("###", "#.#", "#.#", "#.#", "#.#"),
    "С": (".##", "#..", "#..", "#..", ".##"),
    "Т": ("###", ".#.", ".#.", ".#.", ".#."),
    "У": ("#.#", "#.#", ".##", "..#", "##."),
    "Ш": ("#.#.#", "#.#.#", "#.#.#", "#.#.#", "#####"),
    "Я": (".##", "#.#", ".##", "#.#", "#.#"),
    "’": ("##", ".#", "#.", "..", ".."),
    " ": ("..", "..", "..", "..", ".."),
}


def texture_pixel(pixels, x, y):
    start = (y * 128 + x) * 4
    return tuple(pixels[start:start + 3])


def put_texture_pixel(pixels, x, y, color, opacity=255):
    start = (y * 128 + x) * 4
    if opacity == 255:
        pixels[start:start + 4] = bytes((*color, 255))
    elif opacity:
        under = pixels[start:start + 4]
        foreground = opacity * 255
        background = under[3] * (255 - opacity)
        total = foreground + background
        mixed = tuple(
            (ink * foreground + base * background + total // 2) // total
            for ink, base in zip(color, under[:3])
        )
        pixels[start:start + 4] = bytes((*mixed, (total + 127) // 255))


@cache
def softened_ink_mask(glyph):
    width, height = len(glyph[0]), len(glyph)
    scale = 0.88
    inset_x = width * (1 - scale) / 2
    inset_y = height * (1 - scale) / 2
    coverage = [[0.0] * width for _ in range(height)]

    # Rasterize the smaller outline by the area it covers in each original texel.
    for y, row in enumerate(glyph):
        for x, cell in enumerate(row):
            if cell != "#":
                continue
            left, top = inset_x + x * scale, inset_y + y * scale
            right, bottom = left + scale, top + scale
            for py in range(math.floor(top), min(height, math.ceil(bottom))):
                overlap_y = min(bottom, py + 1) - max(top, py)
                for px in range(math.floor(left), min(width, math.ceil(right))):
                    overlap_x = min(right, px + 1) - max(left, px)
                    coverage[py][px] += overlap_x * overlap_y

    mask = []
    for y in range(height):
        row = []
        for x in range(width):
            neighbors = sum(
                coverage[y + dy][x + dx]
                for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1))
                if 0 <= x + dx < width and 0 <= y + dy < height
            )
            row.append(round(255 * (coverage[y][x] * 0.88 + neighbors * 0.03)))
        mask.append(tuple(row))
    return tuple(mask)


def scrap_letter(paint, glyph, x, y, ink, paper=None):
    width, height = len(glyph[0]), len(glyph)
    if paper is not None:
        for dy in range(-1, height + 1):
            for dx in range(-1, width + 1):
                if (dx, dy) in ((-1, -1), (width, height)):
                    continue
                shade = (x * 7 + y * 3 + dx * 11 + dy * 13) % 11 - 5
                paint(x + dx, y + dy, tuple(c + shade for c in paper))
    for dy, row in enumerate(softened_ink_mask(glyph)):
        for dx, opacity in enumerate(row):
            if opacity:
                paint(x + dx, y + dy, ink, opacity)


def memory_card_caption(pixels):
    background = {
        (25, 11, 10), (41, 16, 13), (80, 20, 19), (109, 22, 23),
        (113, 27, 34), (142, 28, 35), (137, 25, 25), (170, 29, 36),
    }
    ink = set()
    for y in range(55, 72):
        for x in range(84, 120):
            color = texture_pixel(pixels, x, y)
            red_initial = 91 <= x <= 99 and 65 <= y <= 71 and color[0] >= 113
            if (color not in background and color != (0, 0, 0)) or red_initial:
                ink.add((x, y))

    source = bytes(pixels)
    for x, y in ink:
        neighbors = []
        for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            for distance in range(1, 9):
                px, py = x + dx * distance, y + dy * distance
                if not 82 <= px < 120 or not 52 <= py < 75:
                    break
                color = texture_pixel(source, px, py)
                if (px, py) not in ink and color in background:
                    variation = (px * 17 + py * 11 + x * y) % 5
                    neighbors.append((distance * 3 + variation, color))
                    break
        fill = min(neighbors)[1] if neighbors else (25, 11, 10)
        put_texture_pixel(pixels, x, y, fill)

    def paint(x, y, color, opacity=255):
        put_texture_pixel(pixels, x, y, color, opacity)

    cream, gold = (195, 173, 132), (209, 179, 115)
    letters = [
        ("К", 85, 56, (83, 26, 23), (173, 108, 66)),
        ("А", 91, 58, cream, None),
        ("Р", 96, 57, gold, None),
        ("Т", 102, 58, (211, 201, 155), (63, 85, 84)),
        ("К", 107, 58, cream, None),
        ("А", 112, 59, gold, None),
        ("П", 88, 65, (175, 65, 58), None),
        ("А", 93, 66, gold, None),
        ("М", 98, 65, cream, None),
        ("’", 103, 64, gold, None),
        ("Я", 106, 65, (211, 172, 101), (117, 69, 40)),
        ("Т", 112, 66, cream, None),
        ("І", 116, 65, gold, None),
    ]
    for letter, x, y, color, paper in letters:
        scrap_letter(paint, CARD_GLYPHS[letter], x, y, color, paper)


def memory_pack_caption(pixels):
    ink_colors = {
        (25, 11, 10), (237, 178, 76), (113, 27, 34), (144, 43, 42), (115, 60, 67),
        (85, 107, 104), (165, 171, 140), (208, 111, 75),
    }
    for y in range(74, 88):
        for x in range(11, 45):
            if texture_pixel(pixels, x, y) in ink_colors:
                paper = (245, 238, 201) if (x * 19 + y * 11) % 17 == 0 else (242, 226, 160)
                put_texture_pixel(pixels, x, y, paper)

    def paint(x, y, color, opacity=255):
        # The original UVs mirror the printed side of the pack.
        put_texture_pixel(pixels, 52 - x, y, color, opacity)

    # Lighten the paper grain where it crosses the K, O and B strokes.
    for left, top, right, bottom in ((34, 75, 40, 82), (15, 83, 19, 89), (37, 82, 42, 89)):
        for y in range(top, bottom):
            for x in range(left, right):
                red, green, _ = texture_pixel(pixels, 52 - x, y)
                if red < 211 or green < 170:
                    shade = (x * 19 + y * 11) % 7 - 3
                    tape = (240 + shade, 224 + shade, 158 + shade)
                    paint(x, y, tape, 165 if x == 41 else 230)

    pack_glyphs = {
        (76, 6): ("#..#", "#.#.", "##..", "#.#.", "#..#"),  # К
        (83, 2): ("###", "#.#", "#.#", "#.#", "###"),       # О
    }
    brown, burgundy = (56, 33, 21), (115, 39, 39)
    for text, y, first_x in (("ПАКУНОК", 76, 9), ("СПОГАДІВ", 83, 8)):
        x = first_x
        for index, letter in enumerate(text):
            paper = None
            ink = brown
            if index == 0 and y == 76:
                paper, ink = (224, 158, 74), burgundy
            elif index == 0:
                ink = burgundy
            elif index == 4 and y == 76:
                paper, ink = (84, 105, 103), (242, 230, 171)
            elif index == 3 and y == 83:
                paper, ink = (153, 83, 60), (242, 220, 150)
            glyph = pack_glyphs.get((y, index), COMPACT_GLYPHS[letter])
            scrap_letter(paint, glyph, x, y + (index % 3 == 2), ink, paper)
            x += len(glyph[0]) + (2 if paper is not None else 1)


def memory_machine_caption(pixels):
    for y in range(50, 126):
        for x in range(102, 107):
            if texture_pixel(pixels, x, y) == (115, 105, 83):
                backing = texture_pixel(pixels, 101 if (x + y) % 3 else 107, y)
                put_texture_pixel(pixels, x, y, backing)

    def paint(x, y, color, opacity=255):
        put_texture_pixel(pixels, 101 + y, 126 - x, color, opacity)

    letters = [COMPACT_GLYPHS[c] for c in "МАШИНА ПАМ’ЯТІ"]
    x = (77 - sum(len(letter[0]) + 1 for letter in letters)) // 2
    for letter in letters:
        scrap_letter(paint, letter, x, 0, (139, 125, 94))
        x += len(letter[0]) + 1


def caption_edits(stream, offset, width, height, bounds, draw):
    row_size = width * 4
    source = stream[offset:offset + row_size * height]
    pixels = bytearray(b"".join(source[y * row_size:(y + 1) * row_size] for y in reversed(range(height))))
    draw(pixels)
    updated_bitmap = texture_mips(pixels, width, height)
    left, top, right, bottom = bounds
    level = 0
    while True:
        for y in range(top, bottom):
            row = level + (height - 1 - y) * width * 4
            start = row + left * 4
            stop = row + right * 4
            before = stream[offset + start:offset + stop]
            after = updated_bitmap[start:stop]
            if before != after:
                # Skip unchanged pixels at both ends so the patch leaves nearby art in place.
                while before[:4] == after[:4]:
                    start += 4
                    before, after = before[4:], after[4:]
                while before[-4:] == after[-4:]:
                    stop -= 4
                    before, after = before[:-4], after[:-4]
                yield offset + start, offset + stop, after
        if width == height == 1:
            assert level + 4 == len(updated_bitmap)
            return
        level += width * height * 4
        width, height = max(1, width // 2), max(1, height // 2)
        left, top = left // 2, top // 2
        right, bottom = min(width, (right + 1) // 2), min(height, (bottom + 1) // 2)


def texture_mips(rgba, width, height):
    output = bytearray()
    while True:
        stride = width * 4
        for y in reversed(range(height)):
            output.extend(rgba[y * stride:(y + 1) * stride])
        if width == height == 1:
            return bytes(output)
        w = max(1, width // 2)
        h = max(1, height // 2)
        lower = bytearray(w * h * 4)
        for y in range(h):
            for x in range(w):
                offsets = [
                    (oy * width + ox) * 4
                    for oy in range(2 * y, min(height, 2 * y + 2))
                    for ox in range(2 * x, min(width, 2 * x + 2))
                ]
                alpha = sum(rgba[offset + 3] for offset in offsets)
                if not alpha:
                    continue
                dst = (y * w + x) * 4
                for channel in range(3):
                    lower[dst + channel] = sum(
                        rgba[offset + channel] * rgba[offset + 3] for offset in offsets
                    ) // alpha
                lower[dst + 3] = alpha // len(offsets)
        rgba, width, height = lower, w, h
