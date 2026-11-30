import argparse
import gzip
import hashlib
import struct
import tempfile
from pathlib import Path, PurePosixPath


MISSING = bytes(32)
PATCH_COUNT = 13
FAN_ART = "CloverPit-UA-fan-art.zip"
REPLACEMENTS = {
    "RuntimeInitializeOnLoads.json", "ScriptingAssemblies.json",
    "Managed/CloverPit.Ukrainian.dll",
}


def read_exact(stream, count):
    if count < 0:
        raise ValueError("Invalid patch field")
    data = stream.read(count)
    if len(data) != count:
        raise ValueError("Truncated patch")
    return data


def read_name(stream):
    length = read_exact(stream, 1)[0]
    if not 0 < length < 128:
        raise ValueError("Invalid path length")
    name = read_exact(stream, length).decode("ascii")
    path = PurePosixPath(name)
    if path.is_absolute() or ".." in path.parts or name != path.as_posix() or "\\" in name or ":" in name:
        raise ValueError("Invalid patch path")
    return name


def assemble(stream, source, count):
    pieces = []
    cursor = 0
    for _ in range(count):
        start, remove, inserted = struct.unpack("<qii", read_exact(stream, 16))
        stop = start + remove
        if not cursor <= start <= stop <= len(source):
            raise ValueError("Invalid patch offset")
        pieces.extend((source[cursor:start], read_exact(stream, inserted)))
        cursor = stop
    pieces.append(source[cursor:])
    return b"".join(pieces)


def prepare(game, patch, output, fan_art=False):
    game = game.resolve()
    output = output.resolve()
    if not (game / "CloverPit.exe").is_file():
        raise ValueError("Select the folder containing CloverPit.exe")
    if output.is_relative_to(game) or output.exists():
        raise ValueError("Choose a new output directory outside the game")
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent, prefix="cloverpit-ua-") as temporary:
        stage = Path(temporary) / "result"
        hashes = {}
        seen = set()
        with gzip.open(patch, "rb") as stream:
            if read_exact(stream, 4) != b"CLU4" or struct.unpack("<i", read_exact(stream, 4))[0] != PATCH_COUNT:
                raise ValueError("Unsupported Ukrainian patch")
            for _ in range(PATCH_COUNT):
                name = read_name(stream)
                if name in seen:
                    raise ValueError(f"Duplicate path {name}")
                seen.add(name)
                before, after = read_exact(stream, 32), read_exact(stream, 32)
                read_exact(stream, read_exact(stream, 1)[0] * 32)
                count = struct.unpack("<i", read_exact(stream, 4))[0]
                path = game / "CloverPit_Data" / name
                if before == MISSING:
                    if path.exists() or name not in {"Managed/CloverPit.Ukrainian.dll", FAN_ART}:
                        raise ValueError(f"Unexpected existing file {name}")
                    original = b""
                else:
                    original = path.read_bytes()
                    if hashlib.sha256(original).digest() != before:
                        raise ValueError(f"{name} does not match clean Steam build 22785177")
                if count == 0:
                    if before != after:
                        raise ValueError(f"Invalid verification entry {name}")
                    continue
                if count < 0 or name not in REPLACEMENTS | {FAN_ART}:
                    raise ValueError(f"Unexpected file changes for {name}")
                result = assemble(stream, original, count)
                if hashlib.sha256(result).digest() != after:
                    raise ValueError(f"SHA-256 mismatch for {name}")
                if name == FAN_ART and not fan_art:
                    continue
                relative = Path("CloverPit_Data") / name
                target = stage / relative
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(result)
                hashes[name] = f"{after.hex()}  {relative.as_posix()}\n"
            expected = REPLACEMENTS | ({FAN_ART} if fan_art else set())
            if stream.read(1) or FAN_ART not in seen or hashes.keys() != expected:
                raise ValueError("Unexpected patch contents")
        (stage / "SHA256SUMS.txt").write_text("".join(hashes.values()), encoding="ascii")
        stage.rename(output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Prepare the CloverPit Ukrainian files outside the game")
    parser.add_argument("--game", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--patch", type=Path, default=Path(__file__).with_name("CloverPit-UA.patch.gz"))
    parser.add_argument("--fan-art", action="store_true")
    args = parser.parse_args()
    try:
        prepare(args.game, args.patch, args.output, args.fan_art)
    except (OSError, ValueError) as error:
        parser.exit(1, f"{error}\n")
    print(args.output.resolve())
