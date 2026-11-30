#!/usr/bin/env python3
"""Regenerate src/Primal/scenes/primal artificer/ from src/Primal/art-source/primal artificer/.

WHY THIS EXISTS (2026-11-30): Artificer was the last Primal portrait still at the old, oversized
framing -- the user reported it sitting too low and too large next to every other character. Unlike
Spearmaster and Rivulet there was no art-source/ tree for it: the component plates WERE the source,
already composed on a 1366x768 canvas. Reframing them in place would have been a one-shot,
non-idempotent edit (run it twice and the art is scaled twice), so the untouched components were
copied to art-source/ first and this script now derives scenes/ from them. Re-runnable, like the
other two characters' scripts.

FRAMING -- measure against VANILLA, never against another Primal portrait. (Framing Artificer's own
art against itself is what produced the defect; framing Spearmaster and Rivulet against Artificer is
how it spread. See AI_CONTEXT.md, "Portrait framing fix", and Gotcha #10.)

Vanilla select-screen portraits, measured from their shipped PNG sizes + positions.txt + the
half-height rule for non-Basic shaders, i.e. in the same 1366x768 space our full-screen plates
occupy at position 0,0 (alpha-weighted luminance > 8):

    White  y -29..621 (h 650)   Yellow y -26..586 (h 612)   Red   y -43..554 (h 597)
    Rivulet y 203..587 (h 384)  Spearmaster y 131..587 (h 456)
    Artificer y 125..590 (h 465)  Saint y 151..666 (h 515)  Gourmand y 174..603 (h 429)

All three Primal portraits share one vertical CENTRE, (683, 359), and sit inside the band every
vanilla portrait uses, clear of the name label. They do NOT share one height any more -- after
seeing them in game the user asked for Spearmaster and Artificer 10% bigger than Rivulet:

    Rivulet      y 154..564   h 410        Spearmaster  y 134..585   h 451
    Artificer    y 134..585   h 451

451 still lands above vanilla's own bottom edge (587 on both vanilla Rivulet and Spearmaster), so
the extra size costs nothing in text clearance. Each build script carries its own SCALE; the shared
thing is TARGET_CENTRE, so growing a portrait grows it symmetrically about that centre.

The labels sit at y 578..608 (name) and y 608..668 (description) in PNG space; the scene is drawn
75px higher than its PNG row via SlugcatPage.sceneOffset, the labels are not.

This art's own extent is x 405..960, y 133..668, centre (682, 400), height 535, so SCALE = 451/535.
Re-measure SRC_EXTENT_CENTRE/SCALE the same way (luminance > 8 on the depth composite) if the
source art is ever redrawn -- mixing measurement rules silently mis-scales the result.

Supersedes scripts/build-artificer-plates.py, which rebuilt only the four derived plates from
components already in scenes/. The ORDER list and the naming trap it documents live on below.
"""

from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "src/Primal/art-source/primal artificer"
DEST = ROOT / "src/Primal/scenes/primal artificer"
PREFIX = "primal artificer "
SCREEN = (1366, 768)

SCALE = 0.843                 # 451 / 535: source drawn-extent height -> this character's target
SRC_EXTENT_CENTRE = (682, 400)
TARGET_CENTRE = (683, 359)    # screen centre horizontally; the shared Primal band vertically

# Component plates. Two of them sit in a slot their vanilla-derived name contradicts: "smoke - 2"
# is actually the yellow CHAINS and "fg - 0" is actually the GROUND/grass ring. Vanilla draws
# 5,4,3,2,1,0 back to front, and the artwork wants the ground BEHIND the character and the chains
# IN FRONT, so the ground takes the Smoke-2 slot and the chains the Fg-0 slot. They are just opaque
# keys here; PrimalArtificerScene.cs's FileMap is where that mapping is stated.
BACKGROUND = "background - 5"
SPIKES = "vines - 4"
GROUND = "fg - 0"
SLUGCAT = "slugcat - 1"
SLUGCAT_DARK = "slugcat - 1 - dark"
CHAINS = "smoke - 2"
EMPTY = "midbg - 3"

ORDER = [BACKGROUND, SPIKES, GROUND, SLUGCAT, CHAINS]        # back to front
COMPONENTS = ORDER + [SLUGCAT_DARK, EMPTY]


def reframe(name):
    """Scale a full-canvas source plate about the art's centre onto the shared target."""
    im = Image.open(SRC / f"{name}.png").convert("RGBA")
    sw, sh = round(SCREEN[0] * SCALE), round(SCREEN[1] * SCALE)
    im = im.resize((sw, sh), Image.LANCZOS)
    # where the art's centre ended up inside the scaled image, vs where we want it on the canvas
    ox = round(TARGET_CENTRE[0] - SRC_EXTENT_CENTRE[0] * SCALE)
    oy = round(TARGET_CENTRE[1] - SRC_EXTENT_CENTRE[1] * SCALE)
    out = Image.new("RGBA", SCREEN, (0, 0, 0, 0))
    out.alpha_composite(im, (ox, oy))
    return out


def main():
    DEST.mkdir(parents=True, exist_ok=True)
    plates = {name: reframe(name) for name in COMPONENTS}

    def stack(names, opaque):
        out = Image.new("RGBA", SCREEN, (0, 0, 0, 255) if opaque else (0, 0, 0, 0))
        for n in names:
            out.alpha_composite(plates[n])
        return out

    dark_order = [SLUGCAT_DARK if n == SLUGCAT else n for n in ORDER]
    # Flat-mode assets are fully opaque composites, matching every stock "- Flat". Depth plates stay
    # alpha-cut so the menu's rain shows through -- see unmatte-black-backdrop.py for why.
    plates["flat"] = stack(ORDER, opaque=True)
    plates["dark flat"] = stack(dark_order, opaque=True)
    plates["end bkg"] = stack([BACKGROUND, SPIKES], opaque=False)
    plates["end a"] = stack([GROUND, SLUGCAT, CHAINS], opaque=False)

    for name, im in plates.items():
        path = DEST / f"{PREFIX}{name}.png"
        im.save(path, optimize=True)
        print(f"{path.name:<45} {im.size[0]}x{im.size[1]}  bbox={im.getchannel('A').getbbox()}")

    for positions in ("positions.txt", "positions_ims.txt"):
        (DEST / positions).write_text("0, 0\n" * 10)
    print("wrote positions.txt / positions_ims.txt")


if __name__ == "__main__":
    main()
