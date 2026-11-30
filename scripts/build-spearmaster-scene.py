#!/usr/bin/env python3
"""Regenerate src/Primal/scenes/primal spearmaster/ from the hand-drawn art in
src/Primal/art-source/primal spearmaster/.

The source art is six 1024x1024 layers drawn on one shared canvas (so they composite at 0,0).
Rain World wants each scene layer as its own 1366x768 PNG, drawn 1:1 because
PrimalSpearmasterScene forces MenuDepthIllustration.MenuShader.Basic on every layer -- see that
file's header for why (Basic is the only shader that treats a PNG as a plain image rather than a
half-height colour-over-depth-map stack).

The 1024 -> 1366x768 step is a scale plus a translate, both derived by measurement rather than
taste. A first attempt placed the art 1:1 and centred the whole drawn area; in-game that ran off
the top of the screen and collided with the name/description text.

**Do not frame this art against a screenshot's own coordinates.** The game draws a portrait layer
roughly 83px HIGHER than the layer's own position in its PNG. Measured by aligning each PNG
composite against a real screenshot of it (best intersection-over-union over candidate shifts):
Artificer dy=-88 at IoU 0.889, Spearmaster dy=-78 at IoU 0.959 -- the ~10px spread is parallax,
which moves a layer by up to 80/depth (~22-38px) depending on when the shot was taken. Mistaking
screen coordinates for PNG coordinates is exactly what made the first correction wrong a second
time, so the target below is expressed purely in PNG space.

**And do not frame it against another PRIMAL portrait either (2026-11-30 fix).** The first
correction targeted the Primal Artificer portrait's drawn extent (x 401..963, y 132..670) as
"known-good". It was not: the user reported this art and the Rivulet art both colliding with the
name/description text, "which standard arts don't", and Artificer has the same defect, so using it
as the reference propagated the error.

The real reference is what the game itself ships. Vanilla's portrait art, measured from its PNGs'
sizes plus its positions.txt and the half-height rule for non-Basic shaders (so it is in the same
1366x768 screen space as our plates, which sit at position 0,0 and so map 1:1):

    vanilla Spearmaster painted extent   x 436..890,  y 131..587   (h 456)
    vanilla Rivulet     painted extent   x 421..940,  y 203..587   (h 384)
    -- both stop at y 587 --
    Primal Artificer (defective, unfixed)             y 133..668
    Primal Spearmaster, previous build (defective)    y 132..609
    Primal Rivulet, first build (defective)           y 133..669

All three Primal portraits share one vertical CENTRE, (683, 359), and sit inside the band every
vanilla portrait uses, clear of the name label. They do NOT share one height any more -- after
seeing them in game the user asked for Spearmaster and Artificer 10% bigger than Rivulet:

    Rivulet      y 154..564   h 410        Spearmaster  y 134..585   h 451
    Artificer    y 134..585   h 451

451 still lands above vanilla's own bottom edge (587 on both vanilla Rivulet and Spearmaster), so
the extra size costs nothing in text clearance. Each build script carries its own SCALE; the shared
thing is TARGET_CENTRE, so growing a portrait grows it symmetrically about that centre.

This art's source extent is x 262..795, y 214..779, centre (528, 496), scaled by 410/565 = SCALE,
then centred on TARGET_CENTRE. The result lands on x 491..875, y 154..563.

Note the source extent above was RE-MEASURED on 2026-11-30 with the same "alpha-weighted
luminance > 8" rule used for the vanilla figures. The earlier constants here, (210,214)-(949,850)
centred (580,532), came from a looser "anything not pure black" rule; mixing the two
under-scales the art by ~11%. Measure source and target the same way or the scale is wrong.

Re-measure and update SRC_EXTENT_CENTRE/SCALE if the source art is ever redrawn.
"""

from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "src/Primal/art-source/primal spearmaster"
DEST = ROOT / "src/Primal/scenes/primal spearmaster"

SCREEN = (1366, 768)
SOURCE = 1024

SCALE = 0.799               # 451 / 565: source drawn-extent height -> this character's target
SRC_EXTENT_CENTRE = (528, 496)
TARGET_CENTRE = (683, 359)  # screen centre horizontally; the shared Primal band vertically

# Where the scaled source sits in the PNG, and so the crop box that realises it. PIL fills
# out-of-bounds area with transparent, which is exactly what the non-backdrop layers want.
_OX = round(TARGET_CENTRE[0] - SRC_EXTENT_CENTRE[0] * SCALE)
_OY = round(TARGET_CENTRE[1] - SRC_EXTENT_CENTRE[1] * SCALE)
BOX = (-_OX, -_OY, -_OX + SCREEN[0], -_OY + SCREEN[1])

DARKEN = 0.30  # locked-character "Dark" variants; alpha preserved, RGB scaled.


def layer(name):
    scaled = round(SOURCE * SCALE)
    im = Image.open(SRC / name).convert("RGBA").resize((scaled, scaled), Image.LANCZOS)
    return im.crop(BOX)


def stack(*layers):
    out = Image.new("RGBA", SCREEN, (0, 0, 0, 0))
    for im in layers:
        out.alpha_composite(im)
    return out


def darken(im):
    r, g, b, a = im.split()
    scale = lambda c: c.point(lambda v: int(v * DARKEN))
    return Image.merge("RGBA", (scale(r), scale(g), scale(b), a))


def main():
    DEST.mkdir(parents=True, exist_ok=True)

    foliage, poles, vines, scug = (layer(n) for n in
                                   ("backgorujnd.PNG", "poles.PNG", "vines.PNG", "scug.PNG"))

    # The source's black.PNG (a uniform opaque black field) is deliberately NOT used for the depth
    # layers. The menu draws its rain effect behind the portrait, so an opaque backdrop hides the
    # rain everywhere the backdrop covers -- which is what shipped first and looked wrong. Vanilla's
    # own depth layers are alpha-cut painted shapes (opaque fraction 0.14-0.72 across the stock
    # Artificer/Spearmaster scenes), transparent wherever nothing is painted, precisely so the rain
    # shows through. So the depth backdrop is just the painted foliage, keeping its own alpha.
    backdrop = foliage
    # Flat mode is the exception and matches vanilla the other way: every stock "- Flat" asset is a
    # fully opaque 1366x768 composite, so those do get the black field behind them.
    flat_base = stack(Image.new("RGBA", SCREEN, (0, 0, 0, 255)), foliage)
    scug_dark = darken(scug)

    written = {
        "background - 4": backdrop,
        "pipes - 3": poles,
        "vines - 2": vines,
        "slugcat - 1": scug,
        "slugcat - 1 - dark": scug_dark,
        "midground": stack(vines, poles),
        "foreground": stack(vines, poles, scug),
        "flat": stack(flat_base, vines, poles, scug),
        "dark flat": stack(flat_base, vines, poles, scug_dark),
        "empty": Image.new("RGBA", SCREEN, (0, 0, 0, 0)),
    }

    for name, im in written.items():
        path = DEST / f"primal spearmaster {name}.png"
        im.save(path, optimize=True)
        print(f"{path.name:<45} {im.size[0]}x{im.size[1]}  bbox={im.getchannel('A').getbbox()}")

    # One "x, y" line per depth layer. Spearmaster's biggest scene has 4; 6 lines is slack.
    for positions in ("positions.txt", "positions_ims.txt"):
        (DEST / positions).write_text("0, 0\n" * 6)
    print("wrote positions.txt / positions_ims.txt")


if __name__ == "__main__":
    main()
