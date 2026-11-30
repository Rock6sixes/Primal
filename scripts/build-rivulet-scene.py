#!/usr/bin/env python3
"""Regenerate src/Primal/scenes/primal rivulet/ from the hand-drawn art in
src/Primal/art-source/primal rivulet/.

The source is `primal rivulet.kra` (kept alongside, it is the editable master); the eight
1024x1024 PNGs beside it are produced by scripts/kra-extract-layers.py and share one canvas, so
they composite at 0,0. Rain World wants each scene layer as its own 1366x768 PNG, drawn 1:1
because PrimalRivuletScene forces MenuDepthIllustration.MenuShader.Basic on every layer -- see
that file's header for why (Basic is the only shader that treats a PNG as a plain image rather
than a half-height colour-over-depth-map stack).

FRAMING -- measure against VANILLA, never against another Primal portrait (2026-11-30 fix).
The user reported this art and the Spearmaster art both colliding with the name/description text,
"which standard arts don't". Cause: the first build framed this against the *Primal Artificer*
portrait as the known-good reference, but that asset has the same defect, so the error propagated.

The real reference is what the game itself ships. Vanilla's own portrait art, measured from its
PNGs' sizes plus its positions.txt and the half-height rule for non-Basic shaders (so it is in the
same 1366x768 screen space as our plates, which sit at position 0,0 and so map 1:1):

    vanilla Spearmaster painted extent   x 436..890,  y 131..587   (h 456)
    vanilla Rivulet     painted extent   x 421..940,  y 203..587   (h 384)
    -- both stop at y 587 --
    Primal Artificer (defective)                      y 133..668
    Primal Spearmaster (defective)                    y 132..609
    Primal Rivulet, first build (defective)           y 133..669

All three Primal portraits share one vertical CENTRE, (683, 359), and sit inside the band every
vanilla portrait uses, clear of the name label. They do NOT share one height any more -- after
seeing them in game the user asked for Spearmaster and Artificer 10% bigger than Rivulet:

    Rivulet      y 154..564   h 410        Spearmaster  y 134..585   h 451
    Artificer    y 134..585   h 451

451 still lands above vanilla's own bottom edge (587 on both vanilla Rivulet and Spearmaster), so
the extra size costs nothing in text clearance. Each build script carries its own SCALE; the shared
thing is TARGET_CENTRE, so growing a portrait grows it symmetrically about that centre.

This art's own drawn extent is x 241..805, y 260..808 (centre (523, 534), height 548), so it is
scaled by 410/548 = SCALE and centred on TARGET_CENTRE, landing on x 471..894, y 154..564.

"Drawn extent" means alpha-weighted luminance > 8, measured on the composite with the black matte
excluded, and the vanilla figures above are measured the same way so the two are comparable. A
plain alpha bbox is NOT comparable: this art's near-invisible rain streaks reach ~150px further
than anything you can see.

Gotcha #10 still applies to any future change here: do NOT re-derive these numbers from a
screenshot's coordinates. Everything above is in PNG/screen space, computed from shipped assets.

TWO SOURCE-LAYER SUBTLETIES, both deliberate and both easy to lose:
 - "backgr rain" is a 66/255 layer in Krita. kra-extract-layers.py writes every layer at full
   strength on purpose, so that opacity is re-applied here (RAIN_OPACITY). Dropping it makes the
   rain roughly four times too strong.
 - "ball 2" is HIDDEN in Krita but wanted: it is the alternate held item, and it is what the
   game's own "Slugcat - 1b" / "End Moon 2" slots exist for (the Rivulet_Cell and Robe scene
   variants). It is not a discarded layer.

The black matte ("black phil") is deliberately NOT used for the depth layers: the menu draws its
rain effect *behind* the portrait, so an opaque backdrop hides it everywhere it covers. Vanilla's
own depth layers are alpha-cut painted shapes. Flat-mode "- Flat" assets are the opposite and are
correctly fully opaque, so those do get the black field. Same reasoning as the Spearmaster build.
"""

from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "src/Primal/art-source/primal rivulet"
DEST = ROOT / "src/Primal/scenes/primal rivulet"

SCREEN = (1366, 768)
SOURCE = 1024

SCALE = 0.749               # 410 / 548: source drawn-extent height -> the shared Primal target
SRC_EXTENT_CENTRE = (523, 534)
TARGET_CENTRE = (683, 359)  # screen centre horizontally; the shared Primal band vertically

_OX = round(TARGET_CENTRE[0] - SRC_EXTENT_CENTRE[0] * SCALE)
_OY = round(TARGET_CENTRE[1] - SRC_EXTENT_CENTRE[1] * SCALE)
BOX = (-_OX, -_OY, -_OX + SCREEN[0], -_OY + SCREEN[1])

RAIN_OPACITY = 66 / 255     # "backgr rain"'s own Krita layer opacity
DARKEN = 0.30               # locked-character "Dark" variants; alpha preserved, RGB scaled


def layer(name, opacity=1.0):
    scaled = round(SOURCE * SCALE)
    im = Image.open(SRC / f"{name}.png").convert("RGBA").resize((scaled, scaled), Image.LANCZOS)
    im = im.crop(BOX)       # PIL pads out-of-bounds with transparent, which is what we want
    if opacity < 1.0:
        r, g, b, a = im.split()
        im = Image.merge("RGBA", (r, g, b, a.point(lambda v: round(v * opacity))))
    return im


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

    background = layer("background")
    rain       = layer("backgr rain", RAIN_OPACITY)
    plants     = layer("backgr plants")
    ball1      = layer("ball 1")
    ball2      = layer("ball 2")
    cat        = layer("cat")
    foreground = layer("foreground")

    # Source stacking order (bottom -> top) is background, rain, plants, ball, cat, foreground;
    # the ball sits BEHIND the character, so the character's hand draws over it. Preserved here.
    scug       = stack(ball1, cat)
    scug_cell  = stack(ball2, cat)
    scug_dark  = darken(scug)

    black      = Image.new("RGBA", SCREEN, (0, 0, 0, 255))
    flat_base  = stack(black, background, rain, plants)
    empty      = Image.new("RGBA", SCREEN, (0, 0, 0, 0))

    written = {
        # Select screen (BuildRivuletScene): one plate per vanilla depth layer. The rain takes the
        # WaterPipes slot so it gets its own parallax depth (3.1) between the backdrop and plants,
        # rather than being flattened into the backdrop.
        "background - 4":     background,
        "waterpipes - 3":     rain,
        "bkgplants - 2":      plants,
        "slugcat - 1":        scug,
        "slugcat - 1b":       scug_cell,
        "slugcat - 1 - dark": scug_dark,
        "fgplants - 0":       foreground,

        # Story ending (BuildRivuletEndScene): only 3 depth layers, and "B" is an Overlay blend
        # layer, so everything in front of the backdrop merges into the single "A" plate.
        "end a":              stack(rain, plants, scug, foreground),
        "empty":              empty,

        # Alt ending (BuildRivuletAltEndScene / ...RobeScene): 4 layers, deep enough to keep the
        # character on its own plate. "Rocks" takes rain+plants, "Neurons" the foreground.
        "midground":          stack(rain, plants),

        # Flat mode (medium/low quality): fully opaque single-image composites, like vanilla's.
        "flat":               stack(flat_base, scug, foreground),
        "flat 2":             stack(flat_base, scug_cell, foreground),
        "dark flat":          stack(flat_base, scug_dark, foreground),
    }

    for name, im in written.items():
        path = DEST / f"primal rivulet {name}.png"
        im.save(path, optimize=True)
        print(f"{path.name:<42} {im.size[0]}x{im.size[1]}  bbox={im.getchannel('A').getbbox()}")

    # One "x, y" line per depth layer. Rivulet's biggest scene has 4; 6 lines is slack.
    for positions in ("positions.txt", "positions_ims.txt"):
        (DEST / positions).write_text("0, 0\n" * 6)
    print("wrote positions.txt / positions_ims.txt")


if __name__ == "__main__":
    main()
