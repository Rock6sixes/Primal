#!/usr/bin/env python3
"""Extract every paint layer of a Krita .kra file to its own straight-alpha PNG.

    python scripts/kra-extract-layers.py "<file.kra>" "<output dir>"

WHY THIS EXISTS: Krita does not store layers as images. A .kra is a zip whose
`<doc>/layers/layerN` entries are a tiled, channel-planarised, LZF-compressed raw buffer, so the
layers of a piece of character art can't just be unzipped -- and Krita's CLI has no batch
"export each layer" mode (that is a GUI/Python-plugin feature). Driving the GUI to export eight
layers by hand is also how layer names, opacities and hidden-layer state quietly get lost. This
reads the format directly instead.

THE FORMAT, as implemented below (all verified against this repo's own art, see VERIFICATION):
 - `maindoc.xml` holds the layer list in TOP-FIRST order with each layer's name, `filename`
   (which `layers/` entry holds it), `opacity` (0-255), `visible` and `compositeop`.
 - Each layer blob starts with five text lines: VERSION / TILEWIDTH / TILEHEIGHT / PIXELSIZE /
   DATA <tilecount>. Tiles are 64x64; PIXELSIZE is bytes per pixel (8 for the RGBA16 these files
   use, 4 for RGBA8).
 - Then one tile per DATA entry: a header line `<x>,<y>,LZF,<nbytes>\n`, then `nbytes` bytes of
   which the FIRST is a flag (1 = LZF-compressed, 0 = stored) and the rest the payload. x/y are
   pixel coordinates and may be negative or past the canvas -- Krita keeps tiles outside the
   image bounds, so they are clipped here rather than trusted.
 - A decompressed tile is PLANARISED, not interleaved: it is PIXELSIZE consecutive planes of
   tw*th bytes, where plane j holds byte j of every pixel. Reading it as interleaved RGBA gives
   plausible-looking noise, which is the failure mode to watch for.
 - Channel order as stored is **BGRA**, and 16-bit channels are little-endian.

COLOUR: these files are RGBA16 with a **linear** gamma TRC (see the `profile=` attribute in
maindoc.xml), so the stored 16-bit values are linear light and need the sRGB transfer function
applied on the way to an 8-bit PNG. Skipping it produces a recognisable but much too dark image.

VERIFICATION (worth repeating if this is ever pointed at a different file): compositing the
extracted layers bottom-up in LINEAR light, honouring each layer's own opacity and visibility,
and sRGB-encoding only the final result, reproduces Krita's own `mergedimage.png` to a mean
absolute error of 0.058/255 on "primal rivulet.kra". Compositing in sRGB instead gives 0.666 and
reading the channels as RGBA gives ~10 -- i.e. this test tells the three decisions apart sharply,
so use it rather than eyeballing a layer.

Hidden layers and layer opacity are NOT baked into the per-layer PNGs: every layer is written at
full strength and the metadata is reported on stdout (and in `layers.json`) so the consuming
build script can decide. `primal rivulet.kra`'s "backgr rain" is a 66/255 layer and its "ball 2"
is hidden-but-wanted (it is the alternate held item), so both choices have to stay with the
build script, not get frozen here.
"""

import json
import sys
import zipfile
import xml.etree.ElementTree as ET
from pathlib import Path

import numpy as np
from PIL import Image

KRITA_NS = {"k": "http://www.calligra.org/DTD/krita"}


def lzf_decompress(src, expected):
    """liblzf-compatible decompressor (Krita's "LZF" tiles are plain liblzf)."""
    out = bytearray()
    ip, n = 0, len(src)
    while ip < n:
        ctrl = src[ip]
        ip += 1
        if ctrl < 32:                      # literal run of ctrl+1 bytes
            run = ctrl + 1
            out += src[ip:ip + run]
            ip += run
        else:                              # back-reference
            length = ctrl >> 5
            if length == 7:
                length += src[ip]
                ip += 1
            ref = len(out) - ((ctrl & 0x1F) << 8) - 1
            ref -= src[ip]
            ip += 1
            length += 2
            if ref < 0:
                raise ValueError("LZF back-reference before start of output")
            for _ in range(length):
                out.append(out[ref])
                ref += 1
    if expected is not None and len(out) != expected:
        raise ValueError(f"LZF output {len(out)} bytes, expected {expected}")
    return bytes(out)


def parse_layer(blob, width, height):
    """Decode one `layers/layerN` blob to an (H, W, 4) array in BGRA order, as stored."""
    pos, hdr = 0, {}
    for _ in range(5):
        nl = blob.index(b"\n", pos)
        key, val = blob[pos:nl].split(b" ", 1)
        hdr[key.decode()] = int(val)
        pos = nl + 1

    tw, th, ps = hdr["TILEWIDTH"], hdr["TILEHEIGHT"], hdr["PIXELSIZE"]
    if ps not in (4, 8):
        raise ValueError(f"unsupported PIXELSIZE {ps} (expected 4 = RGBA8 or 8 = RGBA16)")
    depth = ps // 4                                   # bytes per channel
    canvas = np.zeros((height, width, 4), np.uint16 if depth == 2 else np.uint8)
    tilebytes = tw * th * ps

    for _ in range(hdr["DATA"]):
        nl = blob.index(b"\n", pos)
        xs, ys, _comp, size_s = blob[pos:nl].decode().split(",")
        pos = nl + 1
        x, y, size = int(xs), int(ys), int(size_s)
        flag, payload = blob[pos], blob[pos + 1:pos + size]
        pos += size
        raw = lzf_decompress(payload, tilebytes) if flag == 1 else payload[:tilebytes]

        # de-planarise: plane j holds byte j of every pixel
        planes = np.frombuffer(raw, np.uint8).reshape(ps, tw * th)
        px = planes.T.reshape(th, tw, 4, depth)
        tile = (px[..., 0].astype(np.uint16) | (px[..., 1].astype(np.uint16) << 8)
                if depth == 2 else px[..., 0])

        # Krita keeps tiles outside the canvas; clip instead of trusting the coordinates.
        x0, y0 = max(x, 0), max(y, 0)
        x1, y1 = min(x + tw, width), min(y + th, height)
        if x1 > x0 and y1 > y0:
            canvas[y0:y1, x0:x1] = tile[y0 - y:y1 - y, x0 - x:x1 - x]
    return canvas


def linear_to_srgb(c):
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(np.clip(c, 0, 1), 1 / 2.4) - 0.055)


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__.strip().split("\n\n")[1])
    src, dest = Path(sys.argv[1]), Path(sys.argv[2])
    dest.mkdir(parents=True, exist_ok=True)

    z = zipfile.ZipFile(src)
    img = ET.fromstring(z.read("maindoc.xml")).find("k:IMAGE", KRITA_NS)
    doc, W, H = img.get("name"), int(img.get("width")), int(img.get("height"))
    linear = "linear gamma" in (img.get("profile") or "")
    print(f"{src.name}: '{doc}' {W}x{H} {img.get('colorspacename')} "
          f"({'linear' if linear else 'sRGB'} TRC)")

    meta = []
    for el in img.iter():
        if not (el.tag.endswith("}layer") and el.get("nodetype") == "paintlayer"):
            continue
        arr = parse_layer(z.read(f"{doc}/layers/{el.get('filename')}"), W, H)
        a = arr.astype(np.float32) / (65535.0 if arr.dtype == np.uint16 else 255.0)
        rgb = a[..., [2, 1, 0]]                       # BGRA -> RGB
        if linear:
            rgb = linear_to_srgb(rgb)
        out = np.dstack([rgb * 255.0, a[..., 3] * 255.0]).round().clip(0, 255).astype(np.uint8)
        im = Image.fromarray(out, "RGBA")
        im.save(dest / f"{el.get('name')}.png", optimize=True)

        entry = dict(name=el.get("name"), opacity=int(el.get("opacity")),
                     visible=el.get("visible") == "1", composite=el.get("compositeop"),
                     bbox=im.getchannel("A").getbbox())
        meta.append(entry)
        print(f"  {entry['name']:<16} opacity={entry['opacity']:<4} "
              f"visible={str(entry['visible']):<5} blend={entry['composite']:<8} "
              f"bbox={entry['bbox']}")

    # TOP-FIRST, exactly as maindoc.xml lists them; the build script reverses to composite.
    (dest / "layers.json").write_text(json.dumps(meta, indent=2), encoding="utf-8")
    print(f"wrote {len(meta)} layers + layers.json to {dest}")


if __name__ == "__main__":
    main()
