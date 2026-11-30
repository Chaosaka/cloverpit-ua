from dataclasses import dataclass
import struct


def extend_to(value, multiple):
    return (value + multiple - 1) // multiple * multiple


class Reader:
    def __init__(self, data, pos=0):
        self.data = data
        self.pos = pos

    def take(self, count):
        if count < 0 or self.pos + count > len(self.data):
            raise ValueError((self.pos, count, len(self.data)))
        start = self.pos
        self.pos += count
        return self.data[start:self.pos]

    def read(self, fmt):
        return struct.unpack("<" + fmt, self.take(struct.calcsize("<" + fmt)))

    def i32(self):
        return self.read("i")[0]

    def upto(self, pos):
        return self.take(pos - self.pos)

    def aligned(self, multiple=4):
        self.upto(extend_to(self.pos, multiple))

    def blob(self):
        result = self.take(self.i32())
        self.aligned()
        return result

    def str(self):
        return self.blob().decode("utf-8")


def blob(value):
    if isinstance(value, str):
        value = value.encode("utf-8")
    return struct.pack("<i", len(value)) + value + bytes(-len(value) % 4)


@dataclass
class Object:
    index: int
    class_id: int
    offset: int
    length: int
    metadata: int
    data: bytes


class Asset:
    def __init__(self, data):
        self.data = data
        assert struct.unpack_from(">I", data, 8) == (22,) and data[16] == 0
        self.meta_size, file_size, self.data_offset, _ = struct.unpack_from(">I3Q", data, 20)
        assert file_size == len(data)
        self.unity = data[48:data.index(b"\x00", 48)].decode()
        r = Reader(data, 49 + len(self.unity))
        _, tree, type_count = r.read("i?i")
        assert not tree, "Expected serialized data without type trees"
        self.types = []
        for _ in range(type_count):
            class_id, _, script_index = r.read("i?h")
            if class_id == 114:
                r.take(16)
            r.take(16)
            self.types.append((class_id, script_index))
        self.objects = {}
        for _ in range(r.i32()):
            r.aligned()
            metadata = r.pos
            path, offset, length, type_index = r.read("qqIi")
            class_id = self.types[type_index][0]
            absolute = self.data_offset + offset
            assert absolute + length <= file_size
            self.objects[path] = Object(path, class_id, absolute, length, metadata, data[absolute:absolute + length])

    def names(self):
        for obj in self.objects.values():
            try:
                if obj.class_id == 114:
                    name = Reader(obj.data, 28).str()
                else:
                    name = Reader(obj.data).str()
            except (ValueError, UnicodeDecodeError):
                continue
            if name and len(name) < 150 and name.isprintable():
                yield obj, name


def source_terms(data):
    r = Reader(data, 28)
    assert r.str() == "I2Languages"
    r.take(12)
    terms = {}
    for _ in range(r.i32()):
        key = r.str()
        kind = r.i32()
        count = r.i32()
        values = []
        for _ in range(count):
            before = r.pos
            value = r.str()
            values.append((before, r.pos, value))
        flags = r.blob()
        assert len(flags) == count
        assert r.i32() == 0, "Unexpected touchscreen variants"
        assert key not in terms
        terms[key] = kind, values
    return terms, r.pos


def apply_edits(data, edits):
    offset = 0
    pieces = []
    for start, end, replacement in sorted(edits):
        assert offset <= start <= end <= len(data)
        pieces.append(data[offset:start])
        pieces.append(replacement)
        offset = end
    pieces.append(data[offset:])
    return b"".join(pieces)


def asset_edits(asset, changes):
    edits = []
    delta = 0
    for obj in sorted(asset.objects.values(), key=lambda item: item.offset):
        object_edits = changes.get(obj.index)
        if delta:
            new_start = obj.offset - asset.data_offset + delta
            edits.append((obj.metadata + 8, obj.metadata + 16, struct.pack("<q", new_start)))
        if object_edits is None:
            continue
        revised_length = obj.length
        for start, end, replacement in object_edits:
            assert 0 <= start <= end <= obj.length
            edits.append((obj.offset + start, obj.offset + end, replacement))
            revised_length += len(replacement) - (end - start)
        if revised_length != obj.length:
            edits.append((obj.metadata + 16, obj.metadata + 20, struct.pack("<I", revised_length)))
        old_end = obj.offset + obj.length
        rounded_end = min(extend_to(old_end, 8), len(asset.data))
        if any(asset.data[old_end:rounded_end]):
            raise ValueError(f"Nonzero object padding at {old_end:#x}")
        new_padding = bytes(-revised_length % 8) if rounded_end < len(asset.data) else b""
        if len(new_padding) != rounded_end - old_end:
            edits.append((old_end, rounded_end, new_padding))
        delta += revised_length - obj.length + len(new_padding) - (rounded_end - old_end)
    if delta:
        edits.append((24, 32, struct.pack(">Q", len(asset.data) + delta)))
    return edits
