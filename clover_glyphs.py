import ctypes
from ctypes import wintypes as win
from dataclasses import dataclass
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


def paint_line(pixels, width, height, text, baseline, font, color, jitter=None):
    letters = [font.rasterize(c) for c in text]
    advance = sum(letter.advance for letter in letters)
    cursor = (width - advance) // 2
    assert cursor >= 0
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
