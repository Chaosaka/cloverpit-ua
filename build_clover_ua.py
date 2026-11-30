from collections import Counter
from pathlib import Path
import argparse
import csv
import gzip
import hashlib
import io
import json
import re
import struct

from clover_assets import Asset, Reader, apply_edits, asset_edits, blob, source_terms
from clover_glyphs import (
    CyrillicFont, anatomy_caption, atm_caption, caption_edits, deep_caption,
    dlc_caption, inner_eye_caption, magazine_page_caption, memory_card_caption,
    memory_machine_caption, memory_pack_caption, plaque, warning_sign,
)


EN = 1
RU = 10
BUILD = "22785177"
BASE_SHA256 = {
    "Managed/Assembly-CSharp.dll": "7e904219b9c26bb58efd9170d13dfb5070bd848add6d2d117223910284a7498e",
    "resources.assets": "04ad78a021e834ab65052dd0a5962acf52a9d053de3a6f4b0cb45668444fc4d2",
    "sharedassets0.assets": "00560e5fed608b4677154b833e4e840055cff15029143bd8f59a2defedf80e9d",
    "sharedassets0.assets.resS": "22a76f2e5eea200eda237b801ed14ae857f8de4dfc90b26cd52aacbab63d940d",
    "sharedassets2.assets.resS": "53f17c4aaca1a89a5822a42ed57eb935c91b1d8433f97f40aa82f154023b1187",
}

ROOT = Path(__file__).resolve().parent
PREVIOUS_SHA256 = {
    "sharedassets0.assets.resS": (
        "c18a094aab95d51ba4663d13b023d989eae33fbe3a8a8c96838b92fd7f14a9ee",
        "03227e51564f3e12d8c2817f755b487f4886a17edd2b1fc494a4c92de28a6d65",
        "fd4ba33b15b9820d4cc617c4383600bf21251fcdca85aa7a1c2fd9a56b020837",
        "b753ff8d700815c8cb01f2909d463f1f16100ebbe45a089dd5469533120adce7",
    ),
    "sharedassets2.assets.resS": (
        "cdcfc57d82b4da4216b2622128c2708902452a838dc40a42c45cdc9eff18fb32",
        "6fcb995bab2211f084e17a2cbd89520ad6aa38bfebf49f7fdea33ea32a285b09",
        "e9428b14d9f4061be67f6bed2580a5c7c46c76eb16aff6f2913b757e1f6f229d",
        "9904da7f055515fd22118a722f660d26593c66377499082c63fef785f1ac55f0",
        "a667497590e86876bb34b323fb0716a5078300367d9ad34495dac27bd4d33cec",
    ),
}
# The 128 × 128 texture variants share the same inscription on their backs.
MEMORY_CARD_TEXTURE_OFFSETS = (
    0x457720, 0x4821E0, 0x9882A0, 0x9B3D60, 0xC788B0, 0x1E72EF0, 0x1F1E4D0,
    0x253C610, 0x2670100, 0x2685660, 0x2A29C00, 0x2C01180, 0x2C56720, 0x3174D90,
    0x33A4370, 0x34418F0, 0x3456E50, 0x3723C50, 0x46B3D70, 0x474A2F0, 0x51A28E0,
    0x5377420, 0x5593EF0, 0x586AF30, 0x588AF50, 0x61CEBB0, 0x63E1180, 0x662F600,
)
MEMORY_PACK_TEXTURE_OFFSET = 0x3F91A50
MEMORY_MACHINE_TEXTURE_OFFSET = 0x15ED900
TOKENS = re.compile(r"\[[^\]\n]+\]|<[^>\n]+>")
CELL = re.compile(rb'(?:"(?:[^"]|"")*"|[^,"\r\n]*)(?=,|\r\n|\n|\Z)')


def original_file(data_root, name):
    for root in (data_root, data_root.parent / "CloverPit-UA-backup"):
        path = root / name
        if path.is_file():
            content = path.read_bytes()
            if hashlib.sha256(content).hexdigest() == BASE_SHA256[name]:
                return content
    raise ValueError(f"{name}: expected original CloverPit Steam build {BUILD} files or backups")


def text_changes():
    entries = json.loads((ROOT / "uk.json").read_text("utf-8"))
    if not isinstance(entries, dict) or len(entries) != 1542:
        raise ValueError("uk.json must contain the 1542 text entries for this Steam build")
    if not all(isinstance(value, str) and value.strip() for value in entries.values()):
        raise ValueError("uk.json contains an empty or invalid translation")
    return entries


def csv_ranges(data):
    position = 0
    fields = []
    while position < len(data):
        match = CELL.match(data, position)
        assert match, data[position:position+64]
        start, end = match.span()
        fields.append((start, end))
        if data[end:end + 1] == b",":
            position = end + 1
            continue
        position = end + (2 if data[end:end + 2] == b"\r\n" else 1)
        yield fields
        fields = []


def encode_csv_cell(value):
    data = io.StringIO(newline="")
    csv.writer(data, lineterminator="\r\n").writerow([value])
    return data.getvalue().removesuffix("\r\n").encode("utf-8")


def set_csv_slot(data, ukrainian):
    r = Reader(data)
    assert r.str() == "Translations"
    offset = r.pos
    sheet = r.blob()
    assert r.pos == len(data)
    edits = []
    rows = list(csv.reader(io.StringIO(sheet.decode("utf-8"))))
    assert rows[0][-1] == "Russian" and rows[0][EN + 1] == "English"
    ranges = list(csv_ranges(sheet))
    assert len(rows) == len(ranges)
    for index, (row, cells) in enumerate(zip(rows, ranges)):
        assert len(row) == len(cells) == 12
        start, end = cells[-1]
        if index == 0:
            replacement = b"Ukrainian"
        elif row[0] in ukrainian:
            replacement = encode_csv_cell(ukrainian[row[0]].replace("\n", "\r\n"))
        else:
            replacement = b""
        if replacement != sheet[start:end]:
            edits.append((start, end, replacement))
    new_sheet = apply_edits(sheet, edits)
    parsed = list(csv.reader(io.StringIO(new_sheet.decode("utf-8"))))
    assert len(rows) == len(parsed)
    assert all(x[:-1] == y[:-1] for x, y in zip(rows, parsed))
    assert parsed[0][-1] == "Ukrainian"
    assert {row[0] for row in parsed[1:] if row[-1]} == ukrainian.keys()
    for row in parsed[1:]:
        assert row[-1].replace("\r\n", "\n") == ukrainian.get(row[0], ""), row[0]
    result = [
        (offset, offset + 4, struct.pack("<i", len(new_sheet))),
        *[(offset+4+a, offset+4+b, c) for a, b, c in edits],
    ]
    padding_start = offset + 4 + len(sheet)
    result.append((padding_start, r.pos, bytes(-len(new_sheet) % 4)))
    return result


def language_list(data, end):
    reader = Reader(data, end + 12)
    language_count = reader.i32()
    assert language_count == 11
    result = []
    for _ in range(language_count):
        start = reader.pos
        name = reader.str()
        code = reader.str()
        result.append((start, reader.pos, name, code))
        reader.take(4)
    return result


def set_runtime_slot(data, ukrainian):
    terms, end = source_terms(data)
    assert {key for key, (_, values) in terms.items() if values[EN][2]} == ukrainian.keys()
    slots = language_list(data, end)
    start, stop, name, code = slots[RU]
    assert (name, code) == ("Russian", "ru")
    edits = [(start, stop, blob("Ukrainian") + blob("uk"))]
    for key, (_, values) in terms.items():
        a, b, old = values[RU]
        translated = ukrainian.get(key, "")
        if Counter(TOKENS.findall(values[EN][2])) != Counter(TOKENS.findall(translated)):
            raise ValueError(f"Placeholder or tag mismatch in {key}")
        if "\r\n" in values[EN][2]:
            translated = translated.replace("\n", "\r\n")
        if translated != old:
            edits.append((a, b, blob(translated)))
    new_data = apply_edits(data, edits)
    new_terms, new_end = source_terms(new_data)
    new_slots = language_list(new_data, new_end)
    assert new_slots[RU][2:] == ("Ukrainian", "uk")
    assert [a[2:] for a in slots[:RU]] == [a[2:] for a in new_slots[:RU]]
    assert len(terms) == len(new_terms)
    for key, (_, old) in terms.items():
        current = new_terms[key][1]
        assert [v[2] for v in current[:RU]] == [v[2] for v in old[:RU]]
        assert current[RU][2].replace("\r\n", "\n") == ukrainian.get(key, ""), key
    return edits


def selector_edits(data):
    # The game already has a Ukrainian endonym and I2's language name in #US.
    # Change only the two operands used to initialize the active locale slot.
    strings_offset = 0x11de14 - 0x2bcbc
    for token, value in [
        (0x2bcbc, "Russian"), (0x2bda4, "Русский"), (0x2bd8e, "Українська"), (0x2e41c, "Ukrainian"),
    ]:
        position = strings_offset + token
        encoded = value.encode("utf-16-le")
        assert data[position] == len(encoded) + 1
        assert data[position+1:position+1+len(encoded)] == encoded
    for offset, was, now in ((0x5bc50, 0x2bcbc, 0x2e41c), (0x5bcc8, 0x2bda4, 0x2bd8e)):
        assert data[offset] == 0x72
        assert data[offset+1:offset+5] == struct.pack("<I", 0x70000000 | was)
        yield offset+1, offset+5, struct.pack("<I", 0x70000000 | now)


def game_patches(data_root, ukrainian):
    managed = original_file(data_root, "Managed/Assembly-CSharp.dll")
    yield "Managed/Assembly-CSharp.dll", managed, list(selector_edits(managed))

    resource = Asset(original_file(data_root, "resources.assets"))
    edits = asset_edits(resource, {
        74: set_csv_slot(resource.objects[74].data, ukrainian),
        1542: set_runtime_slot(resource.objects[1542].data, ukrainian),
    })
    yield "resources.assets", resource.data, edits

    font_file = Asset(original_file(data_root, "sharedassets0.assets"))
    font = CyrillicFont(font_file.objects[901].data)
    alphabet = "абвгґдеєжзиіїйклмнопрстуфхцчшщьюя"
    required = set(alphabet + alphabet.upper() + "’…−×№")
    letters = set().union(*(set(value) for value in ukrainian.values()))
    needed_punctuation = {char for char in letters if 0x21 <= ord(char) <= 0x7e}
    changes, pixels = font.add(required | needed_punctuation)
    yield "sharedassets0.assets", font_file.data, asset_edits(font_file, {901: changes})

    atlas = original_file(data_root, "sharedassets0.assets.resS")
    for start, end, _ in pixels:
        assert not any(atlas[start:end]), f"Atlas cell occupied at {start:#x}"
    pixels.extend(caption_edits(atlas, MEMORY_PACK_TEXTURE_OFFSET, 128, 128, (10, 72, 46, 91), memory_pack_caption))
    pixels.extend(caption_edits(atlas, 0x01F6DB10, 128, 128, (109, 70, 113, 94), magazine_page_caption))
    yield "sharedassets0.assets.resS", atlas, pixels

    sign_file = original_file(data_root, "sharedassets2.assets.resS")
    wall = warning_sign()
    shop = plaque()
    assert len(wall) == 0x7ffc and len(shop) == 0x4000
    texture_edits = [
        (0x033b98d0, 0x033b98d0 + len(wall), wall),
        (0x065fe080, 0x065fe080 + len(shop), shop),
    ]
    texture_edits.extend(caption_edits(sign_file, 0x5F275F0, 512, 256, (200, 104, 485, 214), dlc_caption))
    for offset in MEMORY_CARD_TEXTURE_OFFSETS:
        texture_edits.extend(caption_edits(sign_file, offset, 128, 128, (84, 54, 120, 73), memory_card_caption))
    texture_edits.extend(caption_edits(
        sign_file, MEMORY_MACHINE_TEXTURE_OFFSET, 128, 128, (101, 50, 107, 126), memory_machine_caption,
    ))
    texture_edits.extend(caption_edits(sign_file, 0x0210BAA0, 128, 128, (12, 57, 115, 65), inner_eye_caption))
    texture_edits.extend(caption_edits(sign_file, 0x03108290, 128, 128, (16, 57, 112, 78), deep_caption))
    texture_edits.extend(caption_edits(
        sign_file, 0x02161020, 96, 128, (6, 9, 43, 19),
        lambda pixels: anatomy_caption(pixels, "Око", 43, 19),
    ))
    texture_edits.extend(caption_edits(
        sign_file, 0x03CAA7C0, 96, 128, (6, 9, 92, 19),
        lambda pixels: anatomy_caption(pixels, "Кісткова система", 92, 19),
    ))
    for offset in (0x03AF57A0, 0x0687A0C0, 0x0693C500):
        texture_edits.extend(caption_edits(
            sign_file, offset, 256, 256, (144, 78, 177, 88), atm_caption, channels=3,
        ))
    yield "sharedassets2.assets.resS", sign_file, texture_edits


def write_patch(data_root, target):
    ukrainian = text_changes()
    count = 5
    target.parent.mkdir(parents=True, exist_ok=True)
    with gzip.GzipFile(target, "wb", mtime=0) as output:
        output.write(b"CLU3" + struct.pack("<i", count))
        written = 0
        for name, source, edits in game_patches(data_root, ukrainian):
            edited = apply_edits(source, edits)
            source_hash = hashlib.sha256(source).digest()
            result_hash = hashlib.sha256(edited).digest()
            print(name, len(edits), len(source), len(edited), result_hash.hex())
            if name.endswith(".assets"):
                original_asset = Asset(source)
                updated_asset = Asset(edited)
                assert set(original_asset.objects) == set(updated_asset.objects)
                for index in original_asset.objects:
                    if (name, index) not in [
                        ("resources.assets", 74), ("resources.assets", 1542),
                        ("sharedassets0.assets", 901),
                    ]:
                        assert original_asset.objects[index].data == updated_asset.objects[index].data
            encoded_name = name.encode("ascii")
            assert len(encoded_name) < 128
            output.write(bytes([len(encoded_name)]) + encoded_name)
            previous_hashes = PREVIOUS_SHA256.get(name, ())
            output.write(source_hash + result_hash + bytes([len(previous_hashes)]))
            for previous_hash in previous_hashes:
                output.write(bytes.fromhex(previous_hash))
            output.write(struct.pack("<i", len(edits)))
            for start, end, insert in sorted(edits):
                output.write(struct.pack("<qii", start, end-start, len(insert)))
                output.write(insert)
            written += 1
        assert written == count
    print(f"{len(ukrainian)} localized terms checked for placeholder parity; {target.stat().st_size} compressed patch bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=f"Build a Ukrainian installer payload for CloverPit Steam {BUILD}.")
    parser.add_argument("--game", type=Path, required=True, help="Folder containing CloverPit.exe")
    parser.add_argument("--output", type=Path, required=True, help="Output path for clover-ua.patch.gz")
    args = parser.parse_args()
    if not (args.game / "CloverPit.exe").is_file():
        parser.error("--game must point to the folder containing CloverPit.exe")
    write_patch(args.game / "CloverPit_Data", args.output)
