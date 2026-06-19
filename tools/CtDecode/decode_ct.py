import re
import sys
import zlib
import xml.etree.ElementTree as ET
from pathlib import Path

CUSTOM_BASE85 = (
    "0123456789"
    "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
    "abcdefghijklmnopqrstuvwxyz"
    "!#$%()*+,-./:;=?@[]^_{}"
)
CHAR_TO_VAL = {c: i for i, c in enumerate(CUSTOM_BASE85)}


def base85_to_bin(s: str) -> bytes:
    out = bytearray()
    i = 0
    size = len(s)
    a = 0
    while i < size:
        a = CHAR_TO_VAL[s[i]] * 85**3
        i += 1
        if i < size:
            a += CHAR_TO_VAL[s[i]] * 85**2
            i += 1
        if i < size:
            a += CHAR_TO_VAL[s[i]] * 85
            i += 1
        if i < size:
            a += CHAR_TO_VAL[s[i]]
            i += 1
        if i < size:
            a += CHAR_TO_VAL[s[i]]
            i += 1
            out.extend([(a >> 24) & 0xFF, (a >> 16) & 0xFF, (a >> 8) & 0xFF, a & 0xFF])

    rem = size % 5
    if rem == 2:
        a += 84 * 85**2 + 84 * 85 + 84
        out.append((a >> 24) & 0xFF)
    elif rem == 3:
        a += 84 * 85 + 84
        out.extend([(a >> 24) & 0xFF, (a >> 16) & 0xFF])
    elif rem == 4:
        a += 84
        out.extend([(a >> 24) & 0xFF, (a >> 16) & 0xFF, (a >> 8) & 0xFF])
    return bytes(out)


def try_decompress(data: bytes) -> bytes | None:
    for skip in (0, 4):
        for wbits in (zlib.MAX_WBITS, -zlib.MAX_WBITS, 15 + 32):
            try:
                return zlib.decompress(data[skip:], wbits)
            except zlib.error:
                pass
    return None


def decode_x_attr(value: str) -> bytes | None:
    raw = base85_to_bin(value)
    return try_decompress(raw)


def scan_strings(data: bytes, min_len: int = 8) -> list[str]:
    return re.findall(rb"[\x20-\x7e]{%d,}" % min_len, data)


def main():
    path = Path(sys.argv[1])
    text = path.read_text(encoding="utf-8", errors="replace")
    root = ET.fromstring(text)

    x = root.get("x")
    if x:
        raw = base85_to_bin(x)
        print(f"CheatTable x: b85={len(x)} bin={len(raw)} head={raw[:16].hex()}")
        dec = try_decompress(raw)
        if dec:
            out = Path("decoded_cheattable.xml")
            out.write_bytes(dec)
            print(f"decoded -> {out} ({len(dec)} bytes)")
            print(dec[:800].decode("utf-8", errors="replace"))
            for s in scan_strings(dec)[:30]:
                print(" ", s.decode("ascii", errors="replace"))
        else:
            print("zlib failed; scanning raw for strings/aob")
            for s in scan_strings(raw)[:40]:
                print(" ", s.decode("ascii", errors="replace"))

    for entry in root.findall(".//CheatEntry"):
        ex = entry.get("x")
        if ex:
            raw = base85_to_bin(ex)
            dec = decode_x_attr(ex)
            print(f"CheatEntry x: b85={len(ex)} bin={len(raw)} decoded={dec is not None}")
            if dec:
                out = Path("decoded_cheatentry.xml")
                out.write_bytes(dec)
                print(dec[:1200].decode("utf-8", errors="replace"))
            break


if __name__ == "__main__":
    main()
