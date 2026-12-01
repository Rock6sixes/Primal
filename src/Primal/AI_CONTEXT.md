# Primal (Rain World mod) — context for picking this back up

Read this whole file before touching code. It exists because this project has gone through two
major architecture pivots and several misdiagnosed bugs, and re-deriving that history from the
code alone wastes time. Originally written 2026-09-11; reorganized and trimmed 2026-11-02 (see
"About this reorganization" at the very bottom for what changed and why, and where the old
day-by-day history actually went).

**2026-11-10 merge note:** this branch (its own Kill List rounds 1-4 and Rivulet Precycle
Timer/shelter-failure work, both below) and `main` (the "Open items" section and everything
through "Rivulet shelter routing" just below) had diverged and were merged here. One real design
conflict: this branch's own 2026-11-02 Precycle Timer work had bolted a configurable
"Shelter failure chance, out of 100" + "Permanent shelter failure" pair directly onto
`PrecycleTimerGimmick.cs`, which `main`'s later (2026-11-05) `PermanentShelterFailureGimmick.cs` +
`SleepEveryShelterRequirement` design superseded outright with something simpler (no chance roll —
every shelter slept in breaks for good). Resolved in favor of `main`'s design: the chance/Permanent
pair was removed from `PrecycleTimerGimmick.cs`/`PrecycleTimerSettings` entirely (see
`PrecycleTimerGimmick.cs`'s own header comment), so Rivulet now has exactly one shelter-breaking
mechanic, not two competing ones. The deferred "Rivulet shelter permanent failure" investigation
this paragraph used to flag is superseded by that same `main` design and no longer open.

**New, unfixed bug found 2026-11-08 (live play, Chains):** the user reported a chain visibly
anchored at a spot with no creature in it. Root cause: `MultiChain.Update` reads
`creature.realizedCreature.mainBodyChunk.pos` every tick with no check on `realized.inShortcut`.
Chains only seals room-to-room pipes/dens, not in-room `Normal` shortcuts (deliberate, see this
file's Chains history below) — when a tracked creature rides one of those (routine, since they're
left open on purpose), vanilla's `Creature.SuckedIntoShortCut`
(`reference/GameSource/Creature.cs:1049-1061`) sets `inShortcut = true` and removes it from the
room's physics/rendering, freezing `mainBodyChunk.pos` at the entry tile until it's spat back out.
`realizedCreature` stays non-null the whole time, so `MultiChain.Update`'s only guard never trips —
the chain keeps re-anchoring at that stale, now-empty position until the creature re-emerges. Not
a soft-lock (it self-corrects once the creature returns), just a visually wrong chain for the
transit duration. Proposed, not yet implemented: check `realized.inShortcut` in `MultiChain.Update`
and fade/hide the chain instead of repositioning it while true. Distinct from both Chains bugs in
"Chains: creatures left unchained" below (those are about creatures never getting tracked at all,
or the escape timer releasing a room early) — this one is purely cosmetic and only affects already-
chained creatures.

## Remix config screen: live layout audit (2026-11-19)

First pass where the config screen was actually driven in-game and screenshotted view by view
(every character's split view, every reachable gimmick/requirement settings sub-view, both
add-pickers and both their category tabs, the mode splash, and Primal read-only mode). **No
exceptions in `BepInEx/LogOutput.log` and no `exceptionLog.txt` the whole time** -- everything
below is pure layout, not a runtime fault. Nothing here is fixed yet.

**1. `OpListBox` grows UPWARD from its anchor, so both uses of it overlap what's above them.**
Confirmed against the decompiled control (`reference/GameSource/Menu.Remix.MixedUI/OpListBox.cs`):
`sizeY => 20f * lineCount + 34f`, and like every MixedUI element its `pos` is the BOTTOM-left, so
the box occupies `[pos.y, pos.y + sizeY]`. Both call sites were written as if it hung downward:
- `ChainsGimmick.cs:1512` anchors the 4-line quick-preset list at `presetY` (its own label's
  line). 4 lines = 114 units tall, so it covers the "Catch creatures that wander in" and
  "Faux-hunted burden" checkboxes above it, sits ~190px above its own "Quick preset:" label, and
  leaves a ~115-unit void between that label and "Never lock a room over these". The file's own
  comment already flagged this as "roughly ~96px tall; exact pixel fit is unverified in-game" --
  it's 114, upward. Anchoring at `presetY - 94f` puts its top level with the label and clears the
  checkbox at `topY - 80f` by 12 units.
- `Requirements.cs:4058` (Ending) anchors its 3-line list at `topY - 40f` = 94 units tall, so it
  paints straight over its own "Ending type that satisfies this requirement:" label and is then
  clipped by the viewport top. `topY - 104f` clears it.

**2. Three empty-state labels are drawn at the viewport's top edge, i.e. inside the header.**
`PrimalOptions.cs:1370` ("This gimmick has no additional settings.", at `ModalListViewportTop`)
collides with the "< Back" button and the title on every settings-less gimmick (Misery, Kill List,
No Passages, Threat Slowdown, Permanent Shelter Failure). `:1556` and `:1680` ("No
gimmicks/requirements in this category are available to add.", at `PickerListViewportTop`) collide
with the General/Specialized category tabs. An `OpLabel`'s y is its bottom, so each needs roughly
`- 24f`. (`:1284`/`:1333`, the two column empty-states, are placed correctly.)

**3. A label at x=416 in the settings modal runs under the scroll box's slide bar.**
`OpScrollBox` draws its bar at `size.x - 20f`, and `ModalListViewportWidth` is 524, so content must
end by 504. `PrecycleTimerGimmick.cs:397` "Force max precycle timer" starts at 416 and needs ~155
units -- the bar paints over it and the viewport clips it mid-word, so it reads "Force max
precycle". The same x=416 slot is used by `RainTimerGimmick.cs:302` and
`BlizzardTimerGimmick.cs:206` ("Disable timer", ~85 units) which fit with only ~14 units to spare.

**4. Picker buttons don't fit their own longest labels.** `PickerColumnWidth` works out to 114
units ((524 - 8 - 30 - 30) / 4). "Permanent Shelter Failure" (~145 units) spills past both edges of
its button and overlaps the neighbouring "Precycle Timer"; in the requirement picker "Sleep In
Every Shelter" and "Community Challenges" do the same, the latter running under the slide bar.
Nothing truncates or shrinks the text.

**5. Fixed-height viewports + unconditional slide bars = most of the screen is empty furniture.**
Both split columns and every modal create their `OpScrollBox` with `hasSlideBar: true` and a
viewport of the whole detail area (408 units tall), with `Mathf.Max` clamping content *up* to it
(`PrimalOptions.cs:1226`, `:1381`). So a full-height bar is always drawn with a full-height thumb
even when there is nothing to scroll, and the content stops wherever it stops: Master Spear's one
row fills 7% of its modal, Monk's split view 1 row of 11 per column. Making `hasSlideBar`
conditional on content actually exceeding the viewport, and/or shrinking the viewport to the
content, is the fix for the single most visible complaint.

**6. Smaller inconsistencies, same sweep.** Each settings builder picks its own x for the value
control, so the updown column jumps between views (Master Spear 485, Rain Timer 597, No Hold 710 in
screen px); a builder whose first row is a checkbox starts it at `topY - 44f` while a label-first
builder starts at `topY`, so Slugpup's single row sits ~44 units lower under the header than No
Hold's; Chains' ban grid puts column B at x=310 of a 524-wide viewport, leaving the right third
empty; the modal title is one line with no wrapping and "Permanent Shelter Failure settings --
Rivulet" already reaches x=1092 of 1130, so a longer character name would overflow; a gimmick row
with no settings opens a dead-end modal while a requirement row with no settings isn't clickable at
all (`PrimalOptions.cs:1426` documents the asymmetry as deliberate); and gimmick buttons tinted by
`HomeCharacter` are hard to read on black when that colour is dark (Inv's No Hold/No Yeeks/No
Squidcadas/No Mauling rows, and the Spearmaster/Inv grid buttons themselves).

**Verified NOT a problem any more:** the hover bump-highlight on column rows stays inside the
column (`ColumnSidePadding = 8f` is doing its job -- see that constant's own comment for the
history), and the Community Challenges picker tab, the one view with enough content to fill its
grid, looks right.

## Open items (as of 2026-12-01)

Built but **not yet tested in-game**:
- Primal characters button on the character-select screen (2026-12-01): top right, mirroring
  BACK. See "Character-select Primal button" below.
- King (InvHighestPointRequirement) height + dwell + on-screen confirmation (2026-12-01). See
  "King: height gate, dwell, and the first requirement confirmation" below. **Note the requirement
  itself was switched OFF in the live config** for its entire existence before this
  (`Inv_Requirement_InvHighestPoint = false`, a Gotcha #9 stale value); it has since been ticked on.
- Time Limit "per run" now reads MoreSlugcats' campaign timer (2026-12-01), so it matches the
  on-screen speedrun timer exactly. See "Time Limit: per run means the on-screen timer" below.
- Rain Timer HUD readout (2026-11-16): on by default, sits under the campaign timer, negative
  during a precycle. See its own section below.
- Rivulet shelter routing: Sleep In Every Shelter requirement + Permanent Shelter Failure gimmick
  (2026-11-05). Checklist in its own section below.
- Precycle Timer rework (2026-11-10): head start in seconds (0-480, default 60), Random length
  checkbox, 100% chance, 100% flood, on for Rivulet by default.
- Chains rescan fix (2026-11-10): untracked creatures in a tracked room get picked up within half a
  second. See "Chains: creatures left unchained" below.
- Survivor Community Challenges count requirement (2026-11-10), see its section below.
- Primal Spearmaster portrait art (2026-11-14): confirmed loading AND seen on screen; the user
  reported the first build was mis-framed (ran off the top, collided with the title text) and the
  framing was reworked against the Artificer reference — see Gotcha #10. The reframed art is
  deployed but **the corrected framing has not itself been seen on screen yet**. Still unseen at
  any point: the two ending scenes (`End_Spear`, `AltEnd_Spearmaster`).
- Rivulet shelter counter HUD (2026-11-17), see "Rivulet shelter counter" below.
- Precycle vs Remix "Disable shelter failures"/"Faster shelter opening" fix (2026-11-19), see
  "Precycle lost after death/sleep" below.
- Starving-sleep rollback for shelter markers (2026-11-20), see "Starving sleep then death" below.
- Creatures hiding in dens during Rivulet's precycle (2026-11-21), see "Precycle creatures vanish" below.
- Primal Rivulet portrait art (2026-11-30): Rivulet now has a real scene reskin
  (`PrimalRivuletScene`, art extracted from the user's .kra), not just un-blacked vanilla art as
  the 2026-11-16 round left it. Builds, deploys, loads clean; see "Primal Rivulet portrait scene".
- Portrait framing fix (2026-11-30, three rounds): all three Primal portraits were overlapping the
  name/description text. Final: Rivulet h 410, Spearmaster and Artificer h 451, all centred on
  (683, 359). Rounds one and two were seen in game by the user; **round three has not been**.
- Decided 2026-11-10 (user): Saint's No Hold skips the first cycle by default
  (`NoHoldSettings.DefaultInertUntilCycleFor` -> 1 for Saint, 0 for everyone else); Chains escape
  timer off by default (`DefaultEscapeTimerSeconds = 0`, was 90). Saved Remix values still win.

Waiting on a user decision:
- No design yet for Watcher (and any character missing from CHARACTER_DESIGN_STATUS.md).
- TimeLimit game-over screen: deliberately deferred by the user. As of 2026-12-01 the clock
  itself is correct and matches the on-screen timer, but the kill is still bare -- no warning,
  no presentation -- and with "per run" that means every respawn insta-dies with no explanation.
- Void Sea ending (Primal Artificer): **implemented 2026-11-14**, not merely investigated -- see
  "Chains: Primal Artificer's void-sea ending" below. Still unconfirmed on screen. (This bullet
  used to read "not yet designed or implemented", contradicting that section; corrected
  2026-12-01.)

Older items this doc still lists as untested (from Sept. 2026 -- may since have been checked by
the user; confirm and prune): Threat Slowdown, NoPassages, Inv roster entry, gimmick-assignment
persistence fix, multiple Primal slots (rounds 4-5), Remix gimmick-picker scrolling, Primal
character names.

Housekeeping: the claude.ai project's copy of this file (`claude/AI_CONTEXT.md`) is an old
snapshot; this repo copy is authoritative.

## Time Limit: "per run" means the on-screen timer (2026-12-01)

"Per run" had already been fixed once (2026-11-15) to stop reading `RainWorldGame.clock`. It then
derived the run clock itself from `SaveState.totTime + deathPersistentSaveData.deathTime` plus the
cycle in progress. Correct, but **not the number the player can see**, and the user compares the
two: MMF's "Speedrun timer" (`MMF.cfgSpeedrunTimer`) draws a readout at the top of the screen.

Both clocks are incremented *in the same method*, `StoryGameSession.TimeTick(float dt)`
(StoryGameSession.cs:283-313), called once per frame from `RainWorldGame.RawUpdate(dt)` under one
gate -- `!GamePaused && IsStorySession && !RainWorld.lockGameTimer`, plus MSC's `!safariMode &&
artificerDreamNumber == -1`. Both exclude void-sea time. They still differ in two ways, and both
make the save-state derivation read LOW:
- `AppendTimeOnCycleEnd` commits `records[0].time / 40` as whole seconds (StoryGameSession.cs:389,
  :395), discarding up to 0.975 s at **every cycle end**; the tracker keeps milliseconds.
- During `hud.textPrompt.gameOverMode` TimeTick routes time into `playerGrabbedTime` rather than
  `.time` (:295-301) while the tracker keeps counting.

So `HudTimerSeconds` now reads `SpeedRunTimer.GetCampaignTimeTracker(saveStateNumber).TotalFreeTime`
-- the exact accumulator the readout formats -- and `RunSeconds` is the fallback for when MMF is
absent. Gated on `ModManager.MMF` alone and deliberately **not** on `cfgSpeedrunTimer`: that option
only controls whether the HUD part is constructed (HUD.cs:342-344), while the tracker accumulates
regardless, so hiding the readout must not change when the character dies.

**Two facts worth not re-deriving.** `deltaTimer += dt * 40f` uses the REAL frame delta, so the
per-run clock is immune to `framesPerSecond` -- the tick-rate caveat applies only to the per-cycle
path. And the two stores are different files (the tracker lives in the progression file's MISCPROG
block, keyed by slugcat name; totTime/deathTime live in the save state), synced exactly once, only
while the tracker is still empty (`SlugcatSelectMenu.cs:697`). There is no later re-sync.

## King: height gate, dwell, and the first requirement confirmation (2026-12-01)

**A Requirement completing was silent unless it was one of the 50 Community Challenges.**
`CommunityChallengesNotifications` is the only subscriber that shows anything live and it filters
on `CommunityChallengesRoster.Contains(requirementID)` first, so every character-specific
requirement -- King, Food Quest, Sleep In Every Shelter -- completed with no feedback at all. The
only observable effect was the select-screen portrait flipping later via
`RequirementCompletionSummary`. Worth knowing before building any future requirement: **the payoff
is opt-in, not automatic.**

King also had a weak position test. `IsInHighestScreen` only asks which camera is showing you, and
in `LC_highestpoint` the top camera spans y 5309..6109 -- 800 units -- so it passed two thirds of
the way down the spire. Added `MinimumRoomY = 5750f`, derived from the room's own files
(`mods/moreslugcats/world/lc-rooms/lc_highestpoint.txt`: `100*312` tiles, camera positions on line
4, topmost (266, 5309), a 1400x800 view; the player stands on the tip at roughly y 5890). Plus a
3-second dwell over the whole condition set, reset on any lapse *including leaving the room* --
counting only position would let three seconds accumulate across separate visits.

`InvKingAnnouncement.cs` holds the payoff: `SoundID.HUD_Karma_Reinforce_Bump` (the thump alone --
vanilla's karma reinforce layers Flicker/Small_Circle/Contract too) and "Inv has become King"
fading in over 1 s at the bottom, holding 10 s, fading out. Firing once is
`RecordCompletion`'s existing idempotency, not re-implemented.

`[King]` log lines name which condition is blocking, and print the measured Y, so the 5750
threshold can be tuned against a real reading instead of another test run.

## Character-select Primal button (2026-12-01)

The Primal slots were reachable only by the configurable key (Tab by default) -- invisible, with
nothing on screen saying they existed. `PrimalSlotSelectButton.cs` adds a button reading
"PRIMAL CHARACTERS" on a real slot and "NORMAL CHARACTERS" on a Primal one (it names the
destination, like vanilla's BACK).

Placed top right, mirroring BACK: BACK is hardcoded at `(200f, 668f)` size `(110f, 30f)` in
SlugcatSelectMenu's constructor, so this takes the same 200px margin from the *right* edge and the
same y. The x is computed from `options.ScreenSize.x` (minus `SafeScreenOffset.x`), not hardcoded
-- a right-anchored element has to follow the real screen width, which is why this menu's own
colour interface uses `1000f - (1366f - ScreenSize.x) / 2f`. BACK gets away with a bare 200 only
because left-anchored constants are width-independent. BACK is the only vanilla element on page 0
anywhere in the y 580-720 band, so nothing is overlapped.

Hooked on the **constructor**, not AddSubObjects -- SlugcatSelectMenu builds its buttons inline in
the constructor and has no AddSubObjects to Postfix. The menu is fully rebuilt on every slot switch
(that rebuild *is* the switch), so the label is always right with no refresh logic.

The key handler's tail became `PrimalSlotSwitcher.TryBeginToggle`, which both triggers call --
factored out rather than copied, since the target-slot mapping and character preservation have to
stay identical between them. Not wired into `selectedObject`/`backObject`, so it is mouse-only;
gamepad focus order is unaddressed.

## Portrait framing fix: both Primal portraits overlapped the text (2026-11-30)

User report: "both the spearmaster and rivulet arts overlap with the text ui, which standard arts
dont. spearmaster is done correctly, follow that example" -- i.e. follow VANILLA Spearmaster.

**Root cause: the reference was a defective in-repo asset.** Spearmaster's and then Rivulet's
framing both targeted the Primal *Artificer* portrait's extent (x 401..963, y 132..670), recorded
as "known-good". It is not known-good; it has the same overlap. Measuring vanilla instead (from the
shipped PNG sizes + `positions.txt` + the half-height rule for non-Basic shaders, all in the same
1366x768 PNG space our full-screen plates sit in at position 0,0):

    vanilla Spearmaster   x 436..890,  y 131..587      <- the example to follow
    vanilla Rivulet       x 421..940,  y 203..587
    -- both stop at 587, just above the name label at y 578 --
    Primal Artificer                   y 133..668      (STILL DEFECTIVE, see below)
    Primal Spearmaster, before         y 132..609
    Primal Rivulet, before             y 133..669      (ran to the bottom of the description label)

After the fix, with both build scripts retargeted onto `y 131..587` centred on x 683:

    Primal Rivulet        x 448..918,  y 131..587
    Primal Spearmaster    x 469..896,  y 132..587

**This also finally explained Gotcha #10's "unidentified" ~83px render offset: it is
`SlugcatPage.sceneOffset`, `(10, 75)` for these characters.** See that gotcha for the detail and
for the text labels' position in PNG space (name y 578..608, description y 608..668) -- the scene
is shifted by sceneOffset but the labels are not, which is why art-vs-text reasoning kept coming
out 75px wrong.

**Measure source and target the same way.** Spearmaster's stored source-extent constants had been
measured with an "anything not pure black" rule while the vanilla figures use alpha-weighted
luminance > 8; mixing the two under-scaled the art by ~11% on the first attempt at this fix. Its
constants were re-measured (`x 262..795, y 214..779`, centre `(528, 496)`).

### Second round, same day: one shared size for all three

The user checked the first fix in game: Rivulet had moved up but was "a little too big", Artificer
had not moved at all (it was deliberately left out of round one), and they asked for all of them at
one size -- "scale them down to 90% and recenter them... make the portrait same size as the other
characters". So all three were put on one target: height 410, centred on (683, 359). Seeing THAT, the user then
asked for Spearmaster and Artificer 10% bigger, which is where it landed:

    Rivulet      y 154..564  h 410
    Spearmaster  y 134..585  h 451
    Artificer    y 134..585  h 451

The shared constant is TARGET_CENTRE (683, 359) -- all three grow symmetrically about it, so sizes
can be tuned per character without anything drifting off-centre. 451 still sits above vanilla's own
bottom edge (587 on both vanilla Rivulet and Spearmaster), so the extra size costs no text
clearance. Each script carries its own SCALE.

For context, the vanilla portraits this sits among (same measurement rule) are not themselves one
size -- Rivulet 384, Gourmand 429, Spearmaster 456, Artificer 465, Saint 515, and the three
base-game ones 597-650 with backgrounds running off the top of the screen. 410 sits at the small
end of that range, which is what the user asked for; it is not a number vanilla itself uses.

**Artificer got an art-source/ tree in the process.** It was the one character without one -- its
component plates WERE the source, already composed on the 1366x768 canvas -- so reframing in place
would have been a one-shot, non-idempotent edit (run twice, scaled twice). The untouched components
were copied to `art-source/primal artificer/` and the new `scripts/build-artificer-scene.py` derives
`scenes/` from them, matching how the other two work. `scripts/build-artificer-plates.py` is
superseded and marked as such; it is kept only for the layer-order history in its docstring.

## Primal Rivulet portrait scene (2026-11-30)

Third character to get custom select-screen art. Source was a Krita file the user dropped in
Downloads (`primal rivulet.kra`), now kept as the master at
`src/Primal/art-source/primal rivulet.kra` with its extracted layers beside it.

- **Extracting the layers needed a .kra reader, not an unzip.** Krita stores paint layers as
  tiled, channel-planarised, LZF-compressed raw buffers under `<doc>/layers/layerN`; there are no
  per-layer images in the file, and Krita's CLI has no batch layer export (that is a GUI/plugin
  feature). `scripts/kra-extract-layers.py` reads the format directly -- it is generic, so point
  it at the Artificer or Spearmaster masters too if those ever need re-extracting.
- **Three decisions in that reader are easy to get wrong and silent when wrong**: tiles are
  PLANARISED (plane j = byte j of every pixel, not interleaved RGBA), channel order as stored is
  **BGRA**, and these files are RGBA16 with a **linear** gamma TRC, so values need the sRGB
  transfer function on the way to 8-bit. The self-check that separates all three: composite the
  extracted layers bottom-up in linear light honouring each layer's own opacity/visibility, and
  compare to Krita's own `mergedimage.png`. Correct gives mean |error| **0.058/255**; compositing
  in sRGB gives 0.666 and reading channels as RGBA gives ~10. Use that test, don't eyeball a layer.
- **Two source-layer subtleties that the per-layer PNGs deliberately do NOT bake in** (the
  extractor writes every layer at full strength and reports the metadata instead, so the build
  script decides): `backgr rain` is a 66/255 opacity layer, and `ball 2` is *hidden* in Krita but
  wanted -- it is the alternate held item, which is exactly what the game's own `Slugcat - 1b` and
  `End Moon 2` slots are for (the `Slugcat_Rivulet_Cell` and `AltEnd_Rivulet_Robe` variants).
- **Framing reused the Spearmaster method and its warning** (Gotcha #10 -- never frame against a
  screenshot's coordinates). Measured in PNG space: this art's drawn extent is x 241..805,
  y 260..808, scaled by 535/548 and centred on (683, 401) lands it on **x 408..959, y 133..669**
  against the Artificer reference's x 405..960, y 133..668 -- within 3px on every edge. Measuring
  the Artificer art with the same "alpha-weighted luminance > 8" rule reproduces the extent its
  own build script recorded, so the two numbers are comparable. A plain alpha bbox is **not**: this
  art's near-invisible rain streaks reach ~150px further than anything visible.
- **The rain got its own depth plate** rather than being flattened into the backdrop -- it takes
  the `WaterPipes - 3` slot (depth 3.1), between the backdrop (3.6) and the plants (2.8), so it
  parallaxes separately. The black matte layer is omitted from every depth plate (menu rain shows
  through) and used only behind the opaque `- Flat` composites, same rule as Spearmaster.
- **FileMap is an exact bijection with the game's own layer names, checked mechanically**: the 21
  names the four builders (`BuildRivuletScene`, `BuildRivuletEndScene`, `BuildRivuletAltEndScene`,
  `BuildRivuletAltEndRobeScene`) pass, against the 21 keys in the map -- none missing, none extra.
  Note the last two scenes share one folder and differ only by the `Moon`/`Moon 2` and
  `Flat`/`Flat 2` swap, which is why five scene IDs map onto three folders.
- **Two non-art changes were REQUIRED for the art to be visible at all**, and are the thing to
  remember when a fourth character gets art: `PrimalUnimplementedPortraits` blacked Rivulet's
  portrait out on every frame (`GrafUpdate` Postfix), which would have painted over the new art
  regardless of what loaded; and `PrimalCharacterNames` still described Rivulet as "Primal version
  not implemented". Both now exclude Rivulet. **The new description's intro line is a placeholder**
  written to match Artificer's register -- unlike Spearmaster's, no specific wording was requested,
  so it is the one piece here the user may well want to rewrite.
- **Kept as a near-copy of the other two reskins rather than generalised.** Both existing files
  carry a note saying the third character is when to factor all three into one table-driven
  reskin; that was put to the user and they chose to copy once more, to keep two already-working
  portraits at zero risk. The note now stands for whoever adds a fourth.
- **Verified:** builds clean (0 warnings, 0 errors), deploys, and every deployed scene file is
  byte-identical to the repo copy. The mod loads in-game with no errors. **The art itself has NOT
  been seen on screen** -- the user was actively using the PC, so driving the menus was not
  attempted. Unseen: the select screen, both ending scenes, and all three flat-mode variants.

## Precycle creatures vanish (2026-11-21)

Reported: as Rivulet, all creatures disappear except the precycle ones. Cause: `RainCycle.TimeUntilRain`
= `cycleLength - timer`; the timer is frozen at 0 during the precycle, so with Rain Timer 0%
(cycleLength 40) the game reports rain 1 s away for the whole precycle. Creature AI reads it everywhere
(`AbstractCreature.WantToStayInDenUntilEndOfCycle` < 60 s in story -> home to den for the rest of the
cycle; scavenger/deer/miros/drill crab/loach abstract AIs < 800 ticks; overseers and cicadas < 4800;
spiders, leeches, insects), so every daytime creature went into its den. Precycle-only creatures follow
their own preCycle rules.

Fix: `RainTimerPrecycleCreatureHook` (end of `RainTimerGimmick.cs`), Postfix on the `TimeUntilRain`
getter: while `preTimer > 0` on the Primal slot for a character with Rain Timer assigned, report at
least `preTimer + 4840`, above every AI threshold, so creatures behave as in a vanilla precycle (a whole
cycle still ahead). After the precycle the real ~1 s applies and death rain catches anything still out.
Unaffected: death rain (triggers on `timer >= cycleLength`), story rain visuals/lighting
(`RainApproaching` uses `preTimer` during a precycle). Hot getter: `preTimer > 0` checked first, gimmick
check cached per RainCycle. Builds clean; **not yet tested in-game**.

**Follow-up the same day, after live play: the getter was not enough.** Tested as Rivulet; UW_D06's
two grapple worms (`(X-Red,Artificer,Spear,Inv)UW_D06 : 3-Tube-2` in
`mergedmods/world/uw/world_uw.txt` -- den 3, two TubeWorms) still never appeared. Reason: staying in
a den is a ONE-WAY LATCH, and the latch is in the getter's callers, not the getter.
`AbstractCreature.InDenUpdate` (`AbstractCreature.cs:346-356`) opens with
`if (!(remainInDenCounter > -1 && ...)) return;` and then
`if (WantToStayInDenUntilEndOfCycle()) { remainInDenCounter = -1; }` -- so the first tick that
answers "yes" pins the counter at -1 and every later tick returns at line one, whatever
`TimeUntilRain` says by then. Den spawns start at `Random.Range(100, 1000)` ticks
(`AbstractCreature.cs:300`), so that first answer lands within seconds of a world load, and nothing
reverses it until the next sleep. Worth noting for future patches of this shape: raising a number
that gates a latch only helps if the patch is already live the first time the latch is evaluated.

Second fix in `Gimmicks/PrecycleCreatureDens.cs`, patching the two latch points instead of the
number they read: `PrecycleDensWantToStayHook` (Postfix on
`AbstractCreature.WantToStayInDenUntilEndOfCycle`) flips "stay in" to "come out" while a Primal
precycle runs, keeping vanilla's own exceptions (dead, health < 0.6) and leaving `preCycle`-tagged
spawns to vanilla. This matches what vanilla itself wants during a precycle -- its own precycle
branch in that method (`PrecycleModule && maxPreTimer > 0`) deliberately ignores the abstract AI's
"stay in den" opinion and returns injury-only; the `TimeUntilRain < 60 s` line earlier in the method
is simply reached first at 0% cycle length. Prevention is enough on its own: the log shows the gate
going active at `preTimer=2399` of 2400, i.e. the precycle's first tick, before any creature's first
`InDenUpdate`.

**The UW_D06 grapple worms were never Primal's doing: KeepThatAwayFromMe bans them.** Worth
remembering before chasing the next "creature missing" report on this machine. That installed mod
("bans selected types of things from the game without damaging the save file", config
`ModConfigs/keepthatawayfromme.txt`) has **59 creature types banned here, `BanCritTubeWorm = true`
among them**, and it enforces bans through its own `AbstractCreature.InDenUpdate` hook,
`PhobiaScript.StayInDenUpdate`, which re-pins `remainInDenCounter = -1` every tick. A first version
of this fix also carried a `PrecycleDensLatchHook` that released already-pinned latches; the test
log showed it was fighting only that mod -- all 20 distinct types it released are on the ban list,
and Scavenger, the one type it never touched, is the one type not banned -- while overriding the
user's own bans and crashing in `AbstractCreature.IsExitingDen` (NullReferenceException in
`exceptionLog.txt`, through `MoveEntityOutOfDen` inside that mod's hook) by shoving a creature out
of a den another mod meant to hold shut. It was removed; don't reintroduce that shape of fix
without first establishing the latch is vanilla's.

Confirmed from the 2026-11-21 log: the getter Postfix does fire (`getter calls=15285/raised=15285`,
so no Mono-inlining problem) and creatures are released world-wide during the precycle. Still
unconfirmed visually, because almost every creature type is banned on this machine -- test with
Scavengers or Flies (the two unbanned types), or with KeepThatAwayFromMe off.
`PrecycleDens.Verbose` leaves diagnostics on: the gate line (cycle state + getter-Postfix call
count, which separates "patch never fires" from "latch already thrown") and a once-a-second dump of
the player's room's dens. Turn it off once confirmed.

## Starving sleep then death (2026-11-20)

Reported: starving in a shelter breaks it (fine), but dying afterwards sends you back to the
previous shelter while the starved-in one stays marked as slept in / broken. Vanilla: a
malnourished `Win` saves only death-persistent data to disk ("STARVED - NOT SAVING STATE TO DISK",
`PlayerProgression.SaveWorldStateAndProgression`) and continues from the in-memory
`starvedSaveState`; dying or quitting before the next real sleep reloads the last real save. Our
markers live in death-persistent data, so they survived that rollback.

Fix (`PermanentShelterFailureGimmick.cs` -> `ShelterSleepRecords`):
- `SurvivorWinHook` now exposes Win's `malnourished` as `SurvivorEvents.HibernationIsMalnourished`
  while OnSuccessfulHibernation is raised.
- A sleep marker written on a starving sleep also gets a pending entry
  (`PrimalShelterSleptPending<dpB>char<dpB><marker>`). SleepEveryShelterRequirement does the same
  for a region-complete marker and the requirement-completed marker earned on a starving sleep
  (`RequirementCompletion.CompletionMarker`, new).
- Next real sleep: pending entries dropped, markers kept (`ConfirmPending`).
- Any gameplay World loading from a save state with `malnourished == false` while pending entries
  exist means the game rolled back past the starving sleep: `RevertPendingIfRolledBack` (called from
  `PermanentShelterFailureGimmick.Apply`, before the forcing loop, for every Primal story World)
  removes the markers and their pending entries. Logs `game rolled back past a starving sleep --
  undid ...`.
- New `PrimalSaveMarkers.Remove` / `GetWithPrefix` (markers were write-once until now).
- Builds clean; **not yet tested in-game**. Test: starve in shelter B, die -> back in A, B usable and
  counter one lower; starve in B, then sleep fed in C -> B stays used.
- Not covered: other trackers' progress made during a rolled-back starving cycle (same
  death-persistent storage) -- pre-existing, separate issue.

## Precycle lost after death/sleep (2026-11-19)

Reported from another player's PC: as Rivulet, after dying or sleeping the precycle didn't happen;
exiting and reloading brought it back. Cause, from vanilla source:
`SleepAndDeathScreen`/`KarmaLadderScreen.CommunicateWithUpcomingProcess` set the next cycle's
`rainCycle.timer = 340` (skip the shelter-opening wait) when `(death || validation ||
MMF.cfgFasterShelterOpen || malnourished)` and `(!PrecycleModule || MSC cfgDisablePrecycles ||
preTimer == 0)`. With Remix "Disable shelter failures" (cfgDisablePrecycles) on, vanilla assumes no
precycle, but PrecycleTimerGimmick forces one. With Rain Timer 0% (cycleLength 40), timer 340 is
already past rain time, and `RainCycle.Update` starts death rain on `timer >= cycleLength` without
waiting for the precycle. Main-menu loads skip those screens, hence "reload fixes it".

Fix: `PrecycleScreenTimerFix` + `PrecycleSleepScreenTimerHook` / `PrecycleKarmaScreenTimerHook`
(in `PrecycleTimerGimmick.cs`): Prefix records the new cycle's timer, Postfix restores it when the
Precycle Timer is on for that character and `preTimer > 0`. Logs `[PrecycleTimer] ... screen
jumped the cycle timer ... restored`. The RainCycle Postfix already ignored cfgDisablePrecycles.
Only other vanilla reader of these options (SleepAndDeathScreen line ~772) just speeds up the
screen itself. Builds clean; **not yet tested in-game** -- test with "Disable shelter failures"
and "Faster shelter opening" both on: die, then sleep, and confirm a precycle each time.

## Void Sea ending sequence (investigation only, 2026-11-14)

User wants a future gimmick-gated change to Primal Artificer's void-sea ending (reached via
SB_L01 -> swim into the lake -> special no-drowning room -> dragged down -> cutscene), but asked
explicitly to find and understand the vanilla mechanism FIRST, before any code changes. **Nothing
in this section is implemented. No code was touched.** All `reference/GameSource/` paths below;
none of this is patched by Primal yet (confirmed by grepping `src/Primal/` for `VoidSea`,
`VoidSpawn`, `VoidWorm`, `SB_L01` -- zero hits).

**The no-drowning swim room.** Any room carrying the `RoomSettings.RoomEffect.Type.VoidSea` effect
(`RoomSettings.cs:89`) gets a `VoidSeaScene` object attached generically, by room EFFECT, not by
room name (`Room.cs:943-945`). That scene sets `Player.inVoidSea = true` once the player's Y
crosses its internal "horizon" line (`VoidSeaScene.cs:1047`), and every tick thereafter
`VoidSeaScene.VoidSeaTreatment()` forcibly resets `player.airInLungs = 1f; player.lungsExhausted =
false;` (`VoidSeaScene.cs:1307-1308`) -- not a one-time flag check, a continuous override, alongside
custom buoyancy/velocity math replacing normal swim physics.

**The drag-down creature is NOT `VoidSpawn`.** First guess was wrong: `VoidSpawn`/
`VoidSpawnKeeper`/`VoidSpawnWorldAI` (found via an SB_L01 grep hit) are purely cosmetic ambient
fish/particle swarms drifting through any void-sea room -- they never touch the player. The real
drag mechanism is **`VoidWorm`** (`VoidSea/VoidWorm.cs`), a `Phase` state machine: `Idle ->
GetToPlayer -> Looking -> AttachingString -> StringAttached -> SwimUp -> SwimDown ->
DepthReached` (plus a separate Saint-only ascension branch, irrelevant here). Triggers once the
player swims below Y < -25000 (`VoidWorm.cs:803-805`). The "drag" itself is direct velocity
injection into the player's body chunk (`VoidWorm.cs:936`), not a grab/parent relationship --
the player keeps normal physics/input the whole time, just continuously shoved toward the worm.

**Artificer's ending is a hard character-check branch, confirmed distinct from every other
character -- not a drowning death, a "dissolve" visual.** Two separate Artificer-specific checks in
`VoidWorm.cs`:
- `VoidWorm.cs:905-908`: while `Looking`, Artificer skips the normal `AttachingString` tether phase
  entirely and jumps straight to `SwimDown`.
- `VoidWorm.cs:966-995`: inside `SwimDown`, every OTHER character's path progressively destroys the
  ceiling/worms/distant-worms/etc. as they go deeper, eventually reaching `Phase.DepthReached` ->
  worm releases the player -> `TheEgg` (`VoidSeaScene.cs:325-439`, the literal "light" object)
  activates and the player swims into it for the real ending fade. For Artificer specifically
  (`VoidWorm.cs:966`'s `if` is skipped), none of that happens -- `Phase.DepthReached`/`TheEgg` are
  **never reached at all**. Instead, once the worm passes Y -35000 (`VoidWorm.cs:992-994`), it sets
  `voidSea.fadeOutLights = true`, which activates a wholly separate method:
  `VoidSeaScene.ArtificerEndUpdate()` (`VoidSeaScene.cs:1751-1807`). On a fixed timer tick it calls
  `player.InitiateDissolve()` (`Player.cs:3632-3640`: sets `player.dissolved = 0.01f` + a shockwave
  effect), then ramps `player.dissolved` up to 0.4 over ~1400 ticks (a looping "Core" sound plays
  throughout) -- this `dissolved` field IS the breaking-apart visual (consistent with Artificer
  being a machine, not flesh). Then a BLACK fade (`FadeOut`, not `TheEgg`'s white-then-grey fade),
  and once that completes, `ExitToVoidSeaSlideShow()` fires directly -- same final trigger everyone
  else reaches, via a completely different visual path. `inVoidSea` still prevents drowning for
  Artificer throughout -- this is not a breathing/drowning death, it is a scripted dissolve.

**The cutscene/ending trigger**, same for everyone once reached: `TheEgg` (non-Artificer) or
`ArtificerEndUpdate`'s black fade (Artificer) calls `RainWorldGame.ExitToVoidSeaSlideShow()`
(`RainWorldGame.cs:1769-1780`), which calls `BeatGameMode(this, standardVoidSea: true)`
(`RainWorldGame.cs:3056` on) -- sets `deathPersistentSaveData.ascended = true`, finalizes stats.
Primal already has a generic Postfix hook on `BeatGameMode` itself
(`SurvivorEvents.cs:308-318` -> `OnGameEnding` event, consumed by `AscensionRequirement`/
`PerseveranceRequirement`/`ReachEndingSettings` in `Requirements.cs`) -- but that only fires AFTER
the ending has already fully played out, so it's useless for intercepting or altering the
swim/drag/dissolve-or-egg sequence itself. Any gimmick-gated change to the sequence would need new
Harmony patches on `VoidSeaScene`/`VoidWorm` directly (and `Player.InitiateDissolve`/`TheEgg` if the
change needs to touch the visual side) -- none of which exist yet.

**SB_L01's actual role**: the whole chain above is generic, gated purely on the `VoidSea` room
effect -- `VoidWorm`'s state machine never checks room name. SB_L01 is just the one room in the
base SB region that happens to carry that effect for the standard ending; it's ALSO
hardcoded in a few places, but only in the cosmetic `VoidSpawn` ambient-particle layer (mill-around
rectangle `VoidSpawn.cs:129`, "always viewed" special case `VoidSpawnKeeper.cs:37`, pathing
behavior assignment `VoidSpawnKeeper.cs:173,224`, region flow-destination `VoidSpawnWorldAI.cs:38`)
-- none of which affect the actual drag/dissolve/cutscene mechanism traced above.

(That investigation is what the section below was then built from.)

## Chains: Primal Artificer's void-sea ending (2026-11-14)

Explicit request: when Artificer has the Chains gimmick enabled and takes the void-sea
(ascension) route, swimming down past SB_L01 attaches 10 custom void chains to her that come up
from far below; after ~10 s they quickly stiffen, a second later they drag her down at the void
worm's speed (more chains keep being added while pulling), and when vanilla's dissolve animation
finishes every chain shatters with a louder version of the Chains room-clear sound. Purely
cosmetic and entirely self-contained: no gameplay effect, no other gimmick/requirement involved,
nothing outside this one ending on this one character touched.

Implemented in `Gimmicks/ChainsVoidSeaEnding.cs` -- one Postfix on `VoidSeaScene.Update`
(namespace `VoidSea`, not global -- the decompiled source uses a file-scoped namespace line that's
easy to miss when reading from line 12 down), a `PullChain : VoidChain` subclass that re-implements
`VoidChain.Update` with a stiffness blend, and a `PullChainFragment` for the break (vanilla's
`ChainFragment` self-deletes below y = -100, i.e. instantly in the void sea). The file's header
has the full trace of vanilla's Artificer void-sea route (worm `SwimDown` -> `fadeOutLights` ->
`ArtificerEndUpdate` -> dissolve 960..2360 -> black fade -> `ExitToVoidSeaSlideShow`) and of
every design decision (anchors relative to Artificer, endpoints swapped so the bright end is on
her, halo hidden, layered sound). It reads vanilla's public timers and never alters them, so the
ending fires exactly when vanilla would.

Gotcha found while building: `Custom.DirVec` / `Custom.DistLess` / `Custom.RNV` fail to compile
from this project with "type 'float2' is defined in an assembly that is not referenced
(Unity.Mathematics)" -- the game assembly has overloads taking Unity.Mathematics types, and
overload resolution needs that assembly even when the Vector2 overload is meant. Plain
`Vector2` math was used instead; `Custom.LerpMap` has the same problem. No other file in this
project calls those four helpers, so this is the first time it has come up.

First in-game test (2026-11-14): chains attached (log line at y=-804), then the game crashed one
screen later -- `exceptionLog.txt` in the game folder: "MethodAccessException: Method
`MoreSlugcats.VoidChain.ConnectToWalls()' is inaccessible from `PullChain.Update`". Gotcha #1:
`reference/GameSource` AND `lib/PUBLIC-Assembly-CSharp.dll` both show that method as public; the
real game has it private. **Fast, reliable way to check real accessibility, now proven:** a
PowerShell 5.1 one-off that `ReflectionOnlyLoadFrom`s the REAL
`RainWorld_Data\Managed\Assembly-CSharp.dll` (with a `ReflectionOnlyAssemblyResolve` handler
pointing at that Managed folder) and prints `IsPublic`/`IsPrivate` for each member by name --
every member the new file touches was checked that way in one call; only `VoidChain.ConnectToWalls`,
`VoidChain.Connect` and `VoidWorm.behavior` turned out private. Fixed by re-typing the two
helpers inside `PullChain` and reflecting `behavior` via a cached `AccessTools.Field`. Note
`exceptionLog.txt`/`consoleLog.txt` in the game's root folder are where a hard crash's managed
stack trace actually lands -- BepInEx's `LogOutput.log` only had the mod's own last Info line.

Second in-game test (2026-11-14, after the fix): **the whole sequence worked.** Revisions then
requested and made in the same session: trigger moved from 800 px below SB_L01 to ~10 screens
(8000 px, "past the yellow background"); `Chain_Lock` stinger when the chains appear; pull speed
x10 (`PullSpeedMultiplier`); player input taken away at pull start (`Player.NullController`,
handed back only on abort); instead of one break at dissolve-end, chains are released one at a
time from dissolve START (ArtificerEndUpdate timer 720), each with a normal `Chain_Break`, evenly
spaced so the last one goes one second before the slideshow (timer 2560 - 40) with the louder
layered stinger.

Third in-game test (2026-11-14): worked, but "void worm could not catch up" at a flat 400 px/tick
(the ending's own trigger is the worm reaching her and looking for 600 ticks -- its Float()
movement is only ~50 px/tick once it is within 2000 px, so a fast-moving target keeps it out of
the 800 px Looking radius). Changes made: pull staged on the worm's phase (100 px/tick approach,
50 while it looks, 400 once SwimDown/fadeOutLights -- the 50 is this session's own addition on
top of the requested 100/400 so the worm can actually hold position beside her); control handed
back (NullController removed; only vel.y is owned, vel.x eased so her input still works);
sideways wander on the pull with the chains leaning to match (`Wander*` constants, `PullChain.Lean`);
stiffness 0.92 -> 0.98.

Fourth in-game test (2026-11-15): worked. Changes made: trigger 8000 -> 4000 px (~5 screens);
sideways wander REVERTED (chains visibly swayed) -- chains are straight down again and
"shaky" is now per-tick velocity jitter + `Room.ScreenMovement` camera shake scaled by speed;
slugcat stretch while dragged, done the way vanilla's worm thread does it (only `bodyChunks[0]`
gets the full pull, `bodyChunks[1]` lags by `StretchLag` so the 17 px body connection
over-stretches); chains moved from the "Foreground" sprite layer to "Background" (behind the
player's Midground sprites, above the void backdrop, same layer as the worms) -- done by
re-listing `IDrawable` on `PullChain` and re-implementing `InitiateSprites`/`AddToContainer`,
because `VoidChain.InitiateSprites` calls its own `AddToContainer` non-virtually.

Fifth test (2026-11-15): worked; one tweak -- `StiffnessMax` 0.98 -> 0.75 ("down from 100%
being what you have now to around 75%").

Sixth test (2026-11-15): lower stiffness did NOT give the wanted effect -- "as you are being pulled
by the chains, they are essentially static". Added an under-stress shake instead (per-tick
sideways jitter + travelling wave, scaled by pull speed, applied AFTER the stiffness pass so the
stiff line itself vibrates; `PullChain.Stress`, `Stress*` constants), anchors untouched. Also a
near-body fade: `PullChain` now re-implements `IDrawable.DrawSprites` and scales the chain
mesh's vertex alpha from 0.5 at her body to 1 one tile (20 px) out (`NearBody*` constants) --
`TriangleMesh.vertices`/`verticeColors` confirmed public in the real assembly first.

Seventh test (2026-11-15): worked. Tweaks: initial `Chain_Lock` now layered x3 (pitches 0.6 /
0.85 / 1.1) like the final `Chain_Break`, for volume; `StretchLag` 0.06 -> 0.085 so the body is
~1.5x at 100 px/tick and ~3x at 400 (PhysicalObject.Update integrates chunks before the
connection halves the excess, so steady-state over-stretch == per-tick lag; 17 px rest length).

Eighth test (2026-11-15): no stretch visible. A `Player.Update` Postfix that hard-set
`bodyChunks[1]` to a stretched distance from `bodyChunks[0]` was built (commit e8374f1), then
**reverted on request** (0b7c3b3) -- the lag-based version above is what's in the file now.
Two facts from that round are still true and worth keeping: `PhysicalObject.BodyChunkConnection`'s
constructor order is `(chunk1, chunk2, distance, type, elasticity, weightSymmetry)` and `Player`
passes `1f, 0.5f`, i.e. elasticity 1 (gap fully re-closed every tick), and
`Player.MovementUpdate` resets `bodyChunkConnections[0].distance` to 17 every tick -- so neither
chunk-velocity lag nor a one-off distance change can produce a lasting visual stretch. Any future
stretch attempt needs to act after her physics and before `graphicsModule.Update` (Room.Update
runs those back to back per object), as that reverted commit did.

## Primal Artificer layer order fix (2026-11-15)

Reported from live play with a reference image: the yellow chains were drawn behind Artificer and
the ground/grass ring cut across its legs. Both wrong — the chains belong in front, the ground
behind.

- **The trap: two component files sit in slots their names contradict.** `primal artificer
  smoke - 2.png` is actually the yellow CHAINS and `primal artificer fg - 0.png` is actually the
  GROUND. The names come from whichever vanilla slot they originally occupied, and the fix moves
  them: the ground now takes the `Smoke - 2` slot (behind `Slugcat - 1`) and the chains take the
  `Fg - 0` slot (in front). Same swap applied to the alt-ending scene's `- 3`/`- 0` slots. Don't
  "tidy" the FileMap by matching file names back to slot names — that re-introduces this bug.
- **Half the art is flattened, so remapping alone was not enough.** `flat`, `dark flat`, `end bkg`
  and `end a` are pre-composited stacks of the five component layers, which is why the *ending*
  scene (what the statistics/continue page shows) still had the old order baked in. Confirmed
  exactly rather than assumed: each shipped plate matched a stack of components with 0.00% of
  pixels differing by more than rounding. `scripts/build-artificer-plates.py` now regenerates all
  four from the components in the corrected order and is the authority on that stack.
- Artificer has **no `art-source/` tree** — the component layer PNGs *are* its source. That is why
  it needs this plate-rebuild script plus `unmatte-black-backdrop.py`, where Spearmaster just
  re-runs its own build script.

## Primal Spearmaster portrait scene (2026-11-14)

Second character to get custom select-screen art, built to the `PrimalArtificerScene.cs` pattern at
the user's explicit request ("as done by example for primal artificer"). **Confirmed loading
in-game** the same session: `LogOutput.log` shows `[PrimalSpearmasterScene] Using Primal Spearmaster
scene art from 'scenes\primal spearmaster'`, with no unmapped-layer warnings and no
`exceptionLog.txt`. Whether it *looks* right at every depth/parallax still wants a real eyeball pass.

- `Gimmicks/PrimalSpearmasterScene.cs` (new) — a deliberate near-copy of `PrimalArtificerScene.cs`,
  not a shared generalisation of it: that file is the only scene reskin confirmed working, and
  mirroring kept this one's risk at zero. **If a third character gets scene art, factor the three
  patches out into one table-driven reskin and port both characters at once** — two copies is where
  that stops being premature. Covers all three Spearmaster scenes (`Slugcat_Spear`, `End_Spear`,
  `AltEnd_Spearmaster`); its `FileMap`'s 15 keys were verified to be an exact bijection with the
  layer names `MenuScene.cs`'s own `BuildSpearScene`/`BuildSpearEndScene`/`BuildSpearAltEndScene`
  actually pass — no extras, none missed.
- **The art pipeline is new and worth reusing.** The user supplies hand-drawn layers on one shared
  canvas; `scripts/build-spearmaster-scene.py` turns them into the 1366x768 per-layer PNGs the game
  wants. Sources live in `src/Primal/art-source/primal spearmaster/` (NOT deployed); generated
  output goes to `src/Primal/scenes/primal spearmaster/` (deployed). Re-run the script after any
  source edit; don't hand-edit the generated PNGs.
- **Framing took two tries — see Gotcha #10 before making art for another character.** The first
  build placed the source 1:1 and centred its whole drawn area; in-game it ran off the top of the
  screen and collided with the name/description text. The first *correction* was also wrong, for a
  more interesting reason: it targeted coordinates measured off a screenshot, but the game draws a
  layer ~83px higher than its position in the PNG, so the screenshot numbers already had that
  offset baked in and applying them re-applied it. The fix that worked frames the art purely in PNG
  space against the known-good Artificer art (`x 401..963, y 132..670`), which lands it on exactly
  the same on-screen band the reference occupies.
- **Depth layers must be alpha-cut, never opaque rectangles (fixed 2026-11-14, affected BOTH
  characters).** The menu draws its rain effect *behind* the portrait scene, so an opaque backdrop
  layer hides the rain everywhere it covers — the user saw rain only outside the art. Vanilla's own
  depth layers are painted shapes with real alpha (opaque fraction 0.14–0.72 across the stock
  Artificer/Spearmaster scenes, checked directly in
  `StreamingAssets/mods/moreslugcats/scenes/`), transparent wherever nothing is painted. Flat-mode
  `- Flat` assets are the opposite — every stock one is a fully opaque 1366x768 composite — so those
  keep their black field. Spearmaster simply stopped using its source's `black.PNG` for the depth
  backdrop; Artificer has no source layers in this repo, so its black field was keyed out of the
  finished PNGs by `scripts/unmatte-black-backdrop.py` (that script is the only record of how, and
  explains its luminance thresholds). **When adding a character, audit every depth layer's opaque
  fraction before shipping** — anything at 1.00 that isn't a `- Flat` asset is this bug.
- **Layer sizing rule, now confirmed from `MenuDepthIllustration`'s own constructor** (worth knowing
  before making art for character #3): it sets `size = (width, height/2)` and then, for `Basic`/`Rain`
  ONLY, doubles `size.y` back and resets `scaleY` to 1. So `Basic` = a plain image drawn 1:1; every
  other shader = a `W x 2H` stack, colour over a red depth map, drawn at `W x H`. Both reskins force
  `Basic` on every layer and ship plain 1366x768 PNGs.
- **Fixed a live landmine while here:** the repo's own copy of the *Artificer* art was still the
  pre-fix 1366x1536 doubled version (exactly the "stretched the portrait 2x" bug this doc already
  described), while the working 1366x768 art existed only in the game install — the fix had been made
  by hand to the install and never committed back. Since `build-deploy-run.sh` now deploys `scenes/`,
  shipping that stale art would have actively re-broken a working portrait. The installed (good)
  copies were synced back into the repo. General lesson: **an asset fix applied straight to the
  install is invisible to the repo** — check both when a "known gap" says art is deployed by hand.
- `scripts/build-deploy-run.sh` now deploys `scenes/` too, closing this doc's own long-standing
  "Known gaps" entry about scene art needing a manual copy.

## HUD row collision: campaign timer / rain timer / shelter counter (2026-11-17)

Found while merging `main` (shelter counter) into the rain-timer branch. **Three centred labels
were competing for the same strip at the top of the screen**, and two of them landed on exactly
the same pixel row:

| Label | y | centred on |
| --- | --- | --- |
| Campaign timer (vanilla `MoreSlugcats.SpeedRunTimer`) | `H - (30 + 10*fade)` → `H-30`..`H-40` | screen centre |
| Rain timer (`RainTimerHud.cs`) | one line below the campaign timer → `H-45`..`H-55` | the campaign timer |
| Shelter counter (`ShelterCounter.cs`), originally | `H-40`, fixed | screen centre |

The shelter counter only ever shows inside a shelter, and inside a shelter
`hud.showKarmaFoodRain` is true, so the campaign timer is always at FULL fade there -- i.e.
exactly `H-40`, the shelter counter's own y. The two strings printed on top of each other.
**That was already true of `ShelterCounter.cs` on its own, before the rain timer existed** -- the
merge didn't cause it, it just added a third label to the pile and made it obvious.

First fix was to stack the shelter counter two text rows lower, keeping all three in the centre
column. **Superseded later the same day**: the user asked for the counter in the top-right corner
instead, which takes it out of the shared column entirely and is the better answer -- the
top-centre strip is now just the campaign timer and the rain timer one row below it, and the
counter owns a corner nothing else uses.

**Lesson for the next HUD element:** this top-centre strip is shared and nothing arbitrates it.
Before adding a fourth, check this table and claim a row explicitly rather than picking a pixel
offset that happens to look free in whatever state you tested in.

## Shelter count cache: recompute only when mods change (2026-11-17)

Request: "can we cache the whole shelter analysis thing, since it lags every cycle. run it only
after detecting mods changed."

**Correcting the premise first, because it matters for what to fix next:** it was NOT recounting
every cycle. `ShelterTotals._jobs` is a static dictionary that nothing ever clears, so the count
already survived for the life of the process — confirmed two ways: `BepInEx/LogOutput.log` shows
exactly one "counting shelters in 14 story regions" block and one "total 109" per launch, and
`_jobs` has no `Clear()` anywhere. The real cost was rebuilding all 14 regions' Worlds with
WorldLoader on **every game launch**, which is what gets noticed as an early-session hitch. So if
per-cycle lag is still visible after this change, **the shelter counter is not what's causing it**
and something else needs profiling.

What was added (`ShelterCountCache`, same file): the completed shelter-name set is written to
`Application.persistentDataPath/Primal/shelter-counts.txt` and read back on the next launch, so
after the first run no World is ever built.

- **Invalidation** is a fingerprint over `ModManager.ActiveMods` — each active mod's `id`,
  `version`, `checksum` and `loadOrder`, sorted by id, MD5'd. `checksum` is the game's own per-mod
  content hash (ModManager.cs computes it for its own `checksumChanged` flag), so a mod edited in
  place invalidates the cache too, not just a version bump. Load order is included because region
  merging is order-dependent.
- **Deliberately not narrowed to `mod.modifiesRegions`**, even though that flag exists and would
  invalidate less often: it is self-reported by each mod's metadata, and a wrong shelter total
  here is silent and STICKY (it would survive every later launch until some unrelated mod
  changed). Occasionally recounting after an unrelated mod updates is the cheaper mistake.
- **Not `Custom.RootFolderDirectory()`** — that's the game folder, under Program Files on a
  default Windows install and not writable without elevation. Not the game's own
  `UserData.GetPersistentDataPath()` either: `UserData` isn't in the reference assembly this
  project compiles against (it's referenced from `OptionInterface.cs` but has no decompiled source
  in `reference/GameSource/`).
- **An incomplete count is never cached** (`FinishIfDone` checks `FailedRegions`), for the same
  stickiness reason — a run that skipped a region would otherwise persist a wrong total forever.
- Every failure path is non-fatal: missing, unreadable, truncated, older-format or stale file all
  just mean "no cache", and the original background count runs exactly as before. A fingerprint
  that can't be computed deliberately becomes a unique value, so it can never accidentally match
  a stored one.
- **Reading the log:** `shelter-count cache is current` = used the cache, no scan;
  `mods changed since the shelter-count cache was written` = recounting on purpose;
  `no shelter-count cache yet` = first run after this change.

## Rivulet shelter counter (2026-11-17)

Explicit request: entering a shelter fades in a "slept / total" counter; the total is every shelter
in every region of the character's campaign. Built in `Gimmicks/ShelterCounter.cs`.

**Confirmed working in-game 2026-11-17** (screenshot: "SHELTERS  1 / 109" while standing in a
shelter). Two changes immediately after that screenshot, both by explicit request: the "SHELTERS"
caption was dropped (it's now just "1 / 109", and the counting placeholder is a bare "..."), and
the label moved from top-centre to the **top right** corner, right-aligned at a fixed inset. That
move also retires the two-row stacking workaround below -- see the HUD row collision section
above.

- **Regions:** `SlugcatStats.SlugcatStoryRegions` -- for Rivulet (MSC on) 14: SU HI DS CC GW SH VS
  SL SI LF UW RM SB MS. Rivulet has no optional regions (`SlugcatOptionalRegions`). Same list
  SleepEveryShelterRequirement already uses.
- **Total (`ShelterTotals`):** builds each region's World with vanilla's own `WorldLoader` in
  `LoadingContext.FASTTRAVEL` with `game == null` (exactly what FastTravelScreen does), stepped one
  `Update()` per frame from a `RainWorldGame.Update` Postfix (same non-blocking pattern OverWorld
  uses at region gates), one region at a time. Counts `World.shelters` minus `DisabledMapRooms`
  minus timeline-broken shelters (`ShelterSleepRecords.IsVanillaBrokenOrUnforced`, new -- reads the
  pre-forcing snapshot, or the live array when there is none), de-duplicated by room name. Cached
  for the whole process. Logs `[ShelterCounter] ... XX has N counted shelter(s)` per region and a
  final `total N`. A region that fails or isn't found is skipped and named in that final line.
- **Slept:** shelters in that set with a ShelterSleepRecords marker for the character.
- **HUD (`ShelterCounterHud`):** added to every Primal-slot single-player story HUD
  (`HUD.InitSinglePlayerHud` Postfix); shows only while the requirement is assigned and the player
  is in a shelter (not mid-shortcut). ~0.75 s fade in/out, recounted on entry and once a second.
  Right-aligned at the top-right corner (`TopInset` 40 / `RightInset` 30, matching the campaign
  timer's own 40px top inset). Shows "..." until the background count finishes.
- **Test:** as Primal Rivulet, the log should list all 14 regions with counts within a few seconds
  of starting a cycle; standing in a shelter shows the counter; after a sleep, the next cycle's
  counter is one higher.

## Survivor: Community Challenges count requirement (2026-11-10)

Explicit request: Survivor's goal is "complete N of the 50 community challenges", N configurable,
default 45; that's Survivor's only requirement, no gimmicks. All 50 must be trackable by Survivor,
Outlaw included.

- `Gimmicks/CommunityChallengeCountRequirement.cs` (new): requirement `CommunityChallengeCount`
  ("Community Challenges") + `CommunityChallengeCountSettings` (`<char>_CommunityChallengeCount_required`,
  1-50, default 45). Completes when `CountCompleted` (roster IDs with a completion marker) >= N.
  Re-checked on every roster completion (`RequirementCompletion.OnSatisfied`) and every sleep.
- **Tracking without assigning:** new `GimmickAssignments.IsTracked` / `IsTrackedForAnyCharacter`
  and `GimmickGate.IsTrackedFor` / `IsTrackedForCharacter` = directly assigned, OR a roster
  challenge while the character has CommunityChallengeCount. `Requirement.TryGetEnabledCharacter`
  now uses these, as do the two challenges that gated themselves (Triplopia's pole-mimic hook,
  Outlaw's score screen). The 50 are still not "assigned", so the all-requirements-complete check
  only waits on CommunityChallengeCount. Use IsTracked* for tracking, IsEnabled* for "assigned".
- CHALLENGES cycle-end button/dialog list all 50 for such a character; title shows `(need N)`.
- **Outlaw no longer Hunter-only:** every campaign ending reaches StoryGameStatisticsScreen
  (Survivor via statsAfterCredits after its ending), scored by the same ScoreKeeper, so the
  per-character threshold applies to whoever it is. Outlaw default is now 10000 (the community
  challenge's own number).
- **Slaughter** (same day, explicit request): Hunter's 100k goal split off into its own
  `SlaughterRequirement` (`<char>_Slaughter_requiredScore`, default 100000, HomeCharacter Hunter),
  driven by the same `OutlawScoreScreenHook`. Not in the roster, so only tracked where assigned.
  Replaces Outlaw as Hunter's default in `RequirementDefaults.cs`. Reaching it does not complete
  Outlaw.
- Defaults: `RequirementDefaults.cs` assigns CommunityChallengeCount to Survivor (White). No
  Survivor gimmick defaults exist.
- Builds clean; not yet tested in-game.

## Chains: creatures left unchained (2026-11-10)

Reported: one chainable creature sometimes stays unchained, mostly when few creatures are around
(e.g. only an overseer, room counted as cleared), possibly after it entered the room.

Two causes found by code review:
1. **Missed residents (bug, fixed).** Tracking started only from the room-entry scan
   (`GetCreatureList`, skips any creature `inShortcut` at that moment) and the `Creature.NewRoom`
   arrival hook. Vanilla calls `NewRoom` only when a creature exits a shortcut into a DIFFERENT
   room (`Creature.SpitOutOfShortCut`: `if (newRoom != room)`). A creature riding one of the room's
   own in-room shortcuts when you walked in was skipped by the scan and then came back out with no
   `NewRoom` -- never tracked. Creatures placed straight into a room (`PlaceInRoom`) never call
   `NewRoom` either. Fix: `RescanResidents` re-runs the entry scan every 20 ticks and feeds any
   untracked eligible creature to `TryAddArrivingCreature` (locks the room if it was empty/cleared).
   Gated on CatchLateArrivals (default on), skipped while the player is mid-shortcut, and suppressed
   for the rest of a visit after the escape timer released the room (`ChainState.Escaped`). Logs
   `[Chains] ... rescan found untracked X in ROOM -- adding`.
2. **Escape timer (by design).** When it fires the room unlocks with creatures still alive and
   unchained; the log line says how many were left. Default changed from 90 s to off (0) on
   2026-11-10 at the user's request.

Overseers are chainable by default (their ban checkbox defaults off).



## Rain Timer HUD readout (2026-11-16)

Explicit request: "add an option turned on by default that shows the rain timer in game, below the
current campaign timer. this timer should be slightly smaller and slightly bluer. if a precycle is
in place, show the time in negative, as in, how much time there is until the rain timer, so it
should go -5s, -1s, 0s, 1s, 5s so on."

- New file `Gimmicks/RainTimerHud.cs`: `RainTimerHudPart` (a `HUD.HudPart`) plus
  `RainTimerHudHook`, a Postfix on `HUD.InitSinglePlayerHud(RoomCamera)` that adds it to
  `fContainers[1]` -- the same container and the same method vanilla uses to add
  `MoreSlugcats.SpeedRunTimer`, which IS "the current campaign timer" (an MMF-gated HudPart; read
  from `reference/GameSource/MoreSlugcats/SpeedRunTimer.cs`, not guessed at).
- **The displayed value is `rainCycle.timer - rainCycle.preTimer` in ticks.** That single
  expression covers both halves exactly, not approximately: `RainCycle.Update` skips its `timer++`
  branch entirely while `preTimer > 0`, so during a precycle `timer` is still exactly 0 (value is
  `-preTimer`, counting up toward zero) and afterwards `preTimer` is exactly 0 (value is `timer`).
  There is no window where both are nonzero, and both are 0 when there's no precycle at all.
- Format drops all-zero leading segments, so the request's own example sequence is literal: `-5s`,
  `-1s`, `0s`, `1s`, `5s`, then `1m:31s`, then `1h:00m:30s` for a long cycle. Negative seconds are
  CEILINGed so it holds at `-1s` until the precycle genuinely ends (a plain floor would show `0s`
  up to 39 ticks early); positive seconds floor, i.e. ordinary elapsed counting.
  `RainTimerHudPart.FormatCycleTicks` is static and standalone specifically so this can be checked
  without the game -- 12 cases plus a monotonicity sweep over -2400..2400 ticks were run against a
  verbatim copy of it before commit.
- Smaller/bluer = `FLabel.scale = 0.85f` and `new Color(0.65f, 0.78f, 1f)`. Position/fade/alpha
  rules are copied from SpeedRunTimer so the two lines move and dim together.
- **Gotcha worth not re-deriving: the anchoring has to happen in `Draw`, not `Update`.** `HUD.Update`
  walks `parts` BACKWARDS, and this part is added last, so it Updates *before* the campaign timer
  does -- reading `SpeedRunTimer.pos` from `Update` is always one tick stale and visibly lags it
  while either line fades. `HUD.Draw` is a separate forward pass after every Update has run, so
  `SpeedRunTimer.DrawPos(timeStacker)` there is the campaign label's real position this frame; this
  part therefore needs no position interpolation of its own. (Found by reading HUD.cs's two loops,
  after first writing it the wrong way round.)
- If the campaign timer is turned OFF (MMF's own `cfgSpeedrunTimer`), there's nothing to anchor to,
  so it recomputes vanilla's same `ScreenSize.y - (30f + 10f * fade)` formula and sits where the
  second line would have been, rather than disappearing because of an unrelated vanilla HUD option.
- New per-character setting `<char>_RainTimer_showHud` ("Show rain timer on HUD"), **default on**,
  second row of the Rain Timer settings panel. Not greyed out by "Disable timer" -- with the timer
  disabled the readout still shows real elapsed cycle time. The part is added for every character
  and re-checks PrimalSlot + gimmick assignment + the checkbox every `Update`, so toggling it in
  Remix mid-session works without a HUD rebuild.
- `[HarmonyPatch]` argument types are pinned explicitly even though `InitSinglePlayerHud` has no
  overloads, per the `PatchAll()` crash lesson in commit c05af62 (one ambiguous target takes down
  the entire plugin, Remix config included -- PatchAll has no per-patch isolation).
- Builds clean (0 warnings); **not yet tested in-game.** Test: as Rivulet on the Primal slot, a
  second bluer line under the campaign timer should count `-1m:00s` up to `0s` during the precycle,
  then climb; unchecking "Show rain timer on HUD" in Remix should fade it out immediately.

## Precycle Timer: head start in seconds, 100% chance, on for Rivulet (2026-11-10, later)

Explicit request, supersedes parts of the section below:
- **Length is now set in seconds**, not percent of vanilla: `<char>_PrecycleTimer_headStartSeconds`
  (new config key, so old percent values are never misread), range 0-480, **default 60 (1 minute)**.
  Default = exactly that; "Random precycle length" rolls between it and 2.5x it (vanilla's
  4800:12000 ratio, so 120 s + Random = vanilla's 2-5 min); "Force max" = 2.5x it (max 20 min).
  The seconds box no longer greys out under Force max. Old `_durationPercent` key is unused.
- **0 seconds** = no head start: the Postfix zeroes `maxPreTimer`/`preTimer` and returns before
  rain pulses/flood, i.e. exactly vanilla's own no-precycle state (every vanilla reader of
  `maxPreTimer` already guards 0 -- checked RainCycle, ShelterDoor, ElectricDeath, AbstractCreature).
- **Frequency default 100%** (was 2%).
- **Precycle Timer is now defaulted onto Rivulet** (`GimmickDefaults.cs`). Rivulet's default
  campaign: 1-minute precycle every cycle (floods), then Rain Timer 0% (~1 s), Permanent Shelter
  Failure, Sleep In Every Shelter, story ending.
- Builds clean; not yet tested in-game.

## Precycle Timer default changes (2026-11-10)

Explicit request. Applies to every character the gimmick is assigned to (these are the gimmick's
own defaults, not Rivulet-only):
- **Head start defaults to the minimum, not a random roll.** Vanilla rolls
  `Random.Range(4800f, 12000f)` ticks (2-5 minutes, `RainCycle.cs` lines 293/318). New
  per-character setting `<char>_PrecycleTimer_randomDuration` ("Random precycle length", default
  off): off = always the scaled minimum (`4800 * durationPercent / 100`, i.e. 2 minutes at 100%);
  on = vanilla-style roll between the scaled bounds. "Force max precycle timer" still overrides both
  (and greys the new checkbox out). New checkbox row sits at `topY - 204` in the settings UI.
- **Flood chance defaults to 100%** (was 2%), so every triggered precycle floods unless turned down.
- Frequency is still 2% by default, and Precycle Timer is still not assigned to Rivulet by default.
- Remix keeps saved values: a character whose Precycle settings were already saved keeps them; the
  new defaults only apply to settings never saved.
- Builds clean; not yet tested in-game.

## Rivulet shelter routing: Sleep In Every Shelter + Permanent Shelter Failure (2026-11-05)

**Design (user):** Primal Rivulet must sleep in every shelter, and every shelter slept in breaks for
the rest of the campaign -- "a game of routing to get every shelter without being able to go back."
Built in a cloud session from the GitHub repo; compiles clean (`dotnet build --source <empty dir>`
on Linux, since nuget.org is blocked there and the project needs no packages). **Not yet tested
in-game.**

- `Gimmicks/PermanentShelterFailureGimmick.cs` (new):
  - `ShelterSleepRecords` -- shared per-(character, shelter room) sleep markers on
    DeathPersistentSaveData (`PrimalShelterSlept`), recorded from
    `SurvivorEvents.OnSuccessfulHibernation` (Win Prefix, so it lands in the save Win writes). Only
    recorded while the gimmick or the requirement is assigned to that character. Also snapshots
    vanilla's own `brokenShelters` per World right after load (timeline-broken shelters only).
  - `PermanentShelterFailureGimmick` (ID `PermanentShelterFailure`) -- Postfix on
    `World.LoadWorld(Timeline, ...)` and `World.LoadWorldForFastTravel`: forces
    `brokenShelters[i] = true` for every shelter with a sleep marker. Fast-travel World has
    `game == null`, so it reads `rainWorld.progression.currentSaveState` instead. `Register()` is
    wired into `RainWorldHooks.Postfix` after `RequirementRegistry.RegisterAll()`.
  - Vanilla side effects of a broken shelter: you wake in the (now broken) shelter you slept in;
    used shelters drop their icon on the HUD map; Room lets rain into a broken shelter if its
    DangerType allows; passages can't target a used shelter; running out of reachable shelters
    ends the run.
- `Gimmicks/Requirements.cs` -> `SleepEveryShelterRequirement` (ID `SleepEveryShelter`, "Sleep In
  Every Shelter"): same scope as VisitShelter (World.shelters minus DisabledMapRooms, every
  SlugcatStoryRegions region) but counts only sleeps, and skips timeline-broken shelters.
  Region-complete marker `PrimalShelterSleptRegionComplete`; logs `n/m shelters slept` per sleep.
- Defaults: `GimmickDefaults.cs` adds PermanentShelterFailure to Rivulet; `RequirementDefaults.cs`
  swaps Rivulet's VisitShelter default for SleepEveryShelter (VisitShelter still registered). An
  existing saved Remix config keeps whatever was assigned before.
- **Untested risk (Gotcha #1):** reads `World.brokenShelters`/`shelters`/`DisabledMapRooms`
  directly. These look public, and existing code (VisitShelter, PrecycleForceShelterUnavailableHook)
  already does the same, but neither has been confirmed against the real assembly. A
  `FieldAccessException` in `BepInEx/LogOutput.log` would mean switching to AccessTools.
- **Test checklist:** on a fresh Primal Rivulet save, sleep once -> log shows `[ShelterSleepRecords]
  ... slept in X`; next cycle the door of X doesn't close and log shows `[PermanentShelterFailure]
  ... broken: X`; X's map icon is gone; X stays broken after a death and after a game restart; a
  passage can't target X; `[SleepEveryShelter] n/m` count climbs per region.

## Mod renamed: AltCharacters -> Primal (2026-09-12)

This mod was originally built and shipped under the name **AltCharacters** (namespace
`AltCharacters`, assembly `AltCharacters.dll`, plugin/config GUID `rokas.altcharacters`, project
folder `src/AltCharacters/`). At the user's request it was fully rebranded to **Primal** on
2026-09-12 — namespace, assembly name, project folder, every class/file whose name derived from
"AltCharacters" or "AltChar" (`AltCharactersOptions` -> `PrimalOptions`, `AltSlot` -> `PrimalSlot`,
`AltCharSlotOptionsMenuHooks` -> `PrimalSlotOptionsMenuHooks` and its four hook classes, the "ALT
CHAR SLOT" Options-menu button text -> "PRIMAL SLOT", the Remix screen title, `modinfo.json`'s
`name` field), and **the plugin GUID itself, `rokas.altcharacters` -> `rokas.primal`** (the user
explicitly chose this over keeping the old GUID, understanding it means Rain World treats this as a
fresh mod install and every previously-saved (character, gimmick) assignment in
`ModConfigs\rokas.altcharacters.txt` is orphaned — starts over at hardcoded defaults under the new
`ModConfigs\rokas.primal.txt`, same as the very first launch ever). `OneSpearGimmick.cs`'s
`SaveMarkerKey` ("ALTCHAR_ONESPEAR", used to count lifetime spear-pulls already spent per save file)
was deliberately left **unrenamed** despite the "ALTCHAR" prefix — unlike the config file, this key
is embedded inside actual save files, and renaming it would silently reset every save's pull count
to 0 for no real benefit (it's invisible internal bookkeeping, never shown in any UI).

This file (`AI_CONTEXT.md`) was renamed throughout to match — every current/forward-looking mention
of the old name, namespace, or paths now says "Primal" — **except** the handful of places that
quote an exact historical log or exception line verbatim (grep for `AltCharacters` if you need to
find them): those are left exactly as actually captured, since the whole point of quoting them is
that they're byte-for-byte reproducible from a real log file, and at the time they were captured
the mod really was still called AltCharacters. Don't "fix" those quotes to say Primal.

**2026-09-15: the leftover pre-rename `src/AltCharacters/` project tree deleted entirely.** The
rename above only ever touched `src/Primal/` — the old `src/AltCharacters/` folder (its own full
copy of the source at the time of the rename, its own build output, and its own now-superseded
duplicate of this exact file) had been left sitting untouched in the repo since 2026-09-12, not
excluded from anything, not referenced by any build, just dead weight that could easily be mistaken
for a second active project by a future session. Deleted outright (`git rm -r`) rather than
excluded — this repo is real git history now, so removing it loses nothing recoverable. If you're
looking for the pre-rename version of any of this doc's own history, it's in this file's own git
log, not a second file on disk.

## 2026-09-15 (later): sessions now run directly on the user's own Windows machine, not a cloud container

Every "Container environment notes" section and every "this session's container has no `.NET`
toolchain / no git / has to push files through `device_commit_files`" caveat elsewhere in this doc
describes a **different, no-longer-current** setup. As of this update, the working directory
(`C:\Users\rokas\Documents\RWMods`) **is** the user's real machine — a real git repo (not
"no git repo here" as the Build & deploy workflow section still claims), with a working `dotnet`
(confirmed: `dotnet --version` -> 8.0.425) and direct filesystem access to both the source tree and
the actual Steam game install. `scripts/build-deploy-run.sh` can now be run directly and actually
builds/deploys/launches for real, instead of being hand-reviewed-only and shipped through a
device-bridge as described throughout the rest of this file. Don't assume the container limitations
(no toolchain, no decompiler, file transfer via `SendUserFile`/`device_commit_files`) still apply —
check directly (`dotnet --version`, `git status`) before assuming either way, the same "verify,
don't assume" discipline Gotcha #5 already established for build staleness.

**First real build in this environment found the 2026-09-15 whole-codebase refactor didn't actually
compile.** `dotnet build` (via `scripts/build-deploy-run.sh`) failed with 9x `CS0103: The name
'MoreSlugcatsEnums' does not exist in the current context`, all in `Gimmicks/GimmickRegistry.cs`
(the new `homeCharacter:` arguments added that day — see "Gimmick buttons colored by their home
character" above). Root cause was mundane: that file was missing `using MoreSlugcats;` entirely (no
`using` directives at all at its top), unlike every sibling file (`GimmickDefaults.cs`, etc.) that
already has it. **Fixed** by adding the one `using` line. Rebuilt clean (0 errors), the
`CopyToModFolder` post-build step + the script's own deploy step copied the DLL into
`...\StreamingAssets\mods\Primal\plugins\Primal.dll`, and `./RainWorld.exe` launched successfully —
`BepInEx/LogOutput.log` shows a clean chainloader startup with no errors, and no `exceptionLog.txt`
was generated. This is the first confirmed-clean build+launch since the 2026-09-15 refactor; **it
does not mean any individual gimmick/feature listed as "not yet tested" elsewhere in this doc is now
verified** — only that the mod loads without immediately crashing BepInEx's own chainloader. Note
also: `BepInEx/LogOutput.log` shows `Primal` (along with every other optional local mod --
moreslugcats, watcher, jollycoop, rwremix, versioning) as **"Skipping loading [Primal] because it's
not enabled"** — this is the in-game Mods-menu enabled/disabled list, unrelated to the build/deploy
fix above, and needs to be toggled on from Rain World's own mod-manager screen before any gimmick
can actually be exercised in-game.

## Maintenance policy — keep this document current

**This file is a living document, not a one-time snapshot.** Whoever (whichever session) is
working on this mod should update it as you go, not just when explicitly asked to summarize:

- After any architecture decision, pivot, or discarded approach — add it to History so it isn't
  re-litigated later.
- After root-causing any bug, especially a "silent"/hard-to-diagnose one — add it as a Gotcha, with
  the symptom, the actual cause, and how it was found (not just the fix), so the same investigation
  isn't repeated from scratch.
- After adding, removing, or substantially changing a file — update the file map.
- After the user reports a test result (confirmed working, still broken, wrong behavior) — update
  **Current status** so the next session knows current status without re-reading the whole
  conversation history.
- Before a conversation is likely to end (context running low, task paused, user says they'll test
  and report back later) — do a pass over this whole file to make sure it still matches reality.

**Keep it accurate over keeping it short — but don't duplicate what a `.cs` file's own header
comment already says.** Every gimmick/requirement file in this codebase carries a thorough doc
comment at its own top with the real implementation trace (reverse-engineering notes, exact vanilla
mechanisms, why a given approach was chosen). This file's job is the *cross-cutting* picture a
single source file can't carry: current status across the whole mod, lessons that apply to more
than one file (Gotchas), major pivots, and pointers into the source — not a second copy of each
file's own comment. When adding detail about one specific gimmick's mechanism, prefer putting it in
that gimmick's own `.cs` file and linking to it here, over growing this file's own prose. Prune
stuff that's no longer true rather than leaving stale info. This instruction itself should stay in
the document — don't remove this section when editing.

## What this is, in plain terms

Rain World is a Unity game moddable via BepInEx + Harmony. This is a BepInEx plugin, C#, targeting
.NET Framework 4.8, built with `dotnet build` (MSBuild), using Harmony to patch the game's own
compiled methods at runtime (no source access to the game itself — only a decompiled/"publicized"
reference DLL to compile against, see **Gotcha #1** below, which matters a lot).

**The feature, from the player's perspective:** the Options menu gets a 4th save-slot button,
"PRIMAL SLOT", alongside vanilla's 3 normal save slots (one Primal counterpart per real slot — see
Current architecture). Switching to it is a completely normal save-slot switch (same vanilla code
path, same busy-spinner, same failure/revert handling — this mod does not reimplement any of that).
On that slot, and only that slot, real vanilla characters can have extra "gimmicks" layered on top
of them — small gameplay modifiers like "Gourmand gets exhausted much more easily" or
"Spearmaster's iconic tail-spear-pull only works a limited number of times" — plus a separate
"Requirements" system tracking run-completion conditions (including the Rain World community's own
50-challenge list). Off that slot, every character plays 100% unmodified vanilla.

**Important: there are no custom characters.** Two earlier designs tried creating new SlugBase
characters (clones of the vanilla roster) to carry the alt-mode identity. Both were scrapped by
explicit user decision — see **History** below. The current, correct design applies gimmicks
directly to the real vanilla `Player` object, gated on which save slot is mounted. If you ever find
yourself wanting to add a new SlugBase character or a "roster" concept back in: don't. That was
tried twice and rejected both times for good reasons.

## History — major pivots and discarded designs

- **Design #1 and #2 (both discarded): custom SlugBase characters.** Two earlier attempts built 9
  new SlugBase characters (clones of the vanilla roster) to carry the alt-mode identity, plus a
  character-select roster filter and forced session-identity hooks. Both were rejected by explicit
  user decision in favor of the current design (gimmicks applied directly to real vanilla
  characters, gated by save slot). Every trace of both designs (`Characters/`, `CharacterSelect/`,
  `Gimmicks/AltCharacterIdentity.cs`, the per-character SlugBase JSON files, the SlugBase
  dependency) has been deleted from the repo and the installed mod — if any of it ever reappears,
  that's a bug worth investigating on its own, not a sign the design changed back.
- **Mod renamed: AltCharacters → Primal (2026-09-12).** Namespace, assembly name, project folder,
  every class/file whose name derived from "AltCharacters"/"AltChar", and the plugin GUID itself
  (`rokas.altcharacters` → `rokas.primal` — a deliberate choice, understood to orphan any
  already-saved config under the old GUID). `OneSpearGimmick.cs`'s `SaveMarkerKey`
  (`"ALTCHAR_ONESPEAR"`) was deliberately left unrenamed — it's embedded inside actual save files,
  and renaming it would silently reset every save's pull count for no benefit.
- **Sessions moved onto the user's real Windows machine (2026-09-15).** Earlier sessions ran in a
  cloud container with no `.NET` toolchain, no git, and no direct access to the game install —
  changes went through a file-transfer bridge and the user built/deployed by hand. That limitation
  is gone; see "Environment" below for the current, real setup. Do not reintroduce
  container-bridge-style workflow assumptions.

## Environment (verify before assuming either way)

This now runs directly on the user's own machine — real git repo, real toolchain, direct
filesystem access to both the source tree and the actual Steam install. Confirmed repeatedly across
sessions, most recently 2026-11-02:

- `C:\Users\rokas\Documents\RWMods\` — this repo. `git status`/`git log` work normally.
- `cd src/Primal && dotnet build` — builds clean against `.NET Framework 4.8`, 0 errors, in ~1-2s.
- Steam install: `C:\Program Files (x86)\Steam\steamapps\common\Rain World\` — the game root.
  `BepInEx\LogOutput.log` (plugin load log + any `Logger.LogError`/`Plugin.Log` calls this mod
  makes), `exceptionLog.txt`/`consoleLog.txt` (Unity's own per-tick exception logs — **check these
  before theorizing** when a bug is "silent", see Gotcha #1).
- Installed mod: `...\RainWorld_Data\StreamingAssets\mods\Primal\` — `modinfo.json` +
  `plugins\Primal.dll`(+`.pdb`). This is what BepInEx actually loads; a rebuild does **not**
  auto-deploy here (see Build & deploy workflow).
- **Live Remix config**, read/written by the actual running game — NOT in the repo:
  `C:\Users\rokas\AppData\LocalLow\Videocult\Rain World\ModConfigs\rokas.primal.txt`. Every
  per-character gimmick/requirement assignment and setting value lives here once it's ever been
  bound (see **Gotcha #9**) — check this file directly, not just the source code, whenever a
  "changed the default and nothing happened" report comes in.
- `scripts/build-deploy-run.sh` does build + copy-to-install + launch in one step
  (`--no-build`/`--no-launch` for a partial run); see Build & deploy workflow below. As of
  2026-11-14 it copies `modinfo.json` + `Primal.dll` **and** the whole `src/Primal/scenes/` tree
  (the portrait art), so scene art no longer needs a manual copy.
- `ilspycmd` **is** installed at `~/.dotnet/tools/ilspycmd.exe` — re-confirmed working 2026-12-01
  and used there to settle Gotcha #1 questions against the real assembly (see Gotcha #1's "How to
  actually check, rather than guess"). It is a `dotnet` global tool, so it can disappear with a
  toolchain reinstall; check before assuming. When no decompiler is available, a hand-rolled
  pure-Python ECMA-335 metadata/IL reader is a viable fallback (parse the PE/CLI headers and
  `#~`/`#Strings`/`#US` streams directly) — built from scratch in at least one earlier session;
  worth writing fresh rather than hunting for a scratch copy that may not have survived.
- **The GitHub CLI (`gh`) is NOT installed** (checked 2026-12-01; `winget` is available if it's
  wanted). So a release cannot be created or drafted from the shell as things stand — see
  "Packaging a release". A pre-filled `https://github.com/Rock6sixes/Primal/releases/new?tag=...`
  URL is the no-install substitute, but note a URL cannot carry the zip: the asset still has to be
  attached by hand.
- The game locks `Primal.dll` while running, and **a deploy that fails for that reason is easy to
  miss**: on 2026-12-01 a test run was spent on a build that had never been copied, because the
  copy had failed earlier with "permission denied" and nothing re-ran it. After any deploy, verify
  — `cmp -s src/Primal/bin/Debug/Primal.dll "<install>/plugins/Primal.dll"` — rather than assuming
  the copy landed.

## Current architecture

- `PrimalSlot.ReservedSlot = 666666` — the first of a range of save-slot numbers this mod reserves,
  one per real vanilla slot: real slot N's Primal counterpart is `ReservedSlot + N`
  (`PrimalSlotFor`/`RealSlotFor` in `PrimalSlot.cs`). Safe because Rain World only ever uses
  `saveSlot` to build a filename string, never as an index.
- `PrimalSlot.IsActive(RainWorld)` — `rainWorld.options.saveSlot >= ReservedSlot`, a **range**
  check (not equality against one fixed slot — see `PrimalSlot.cs`'s own header for the
  multiple-Primal-slots history). This is the gate every gimmick/requirement patch checks.
- A **gimmick** is one Harmony patch class + a stable string ID, registered in
  `GimmickRegistry.All` (currently 16: `Misery`, `Slugpup`, `OneSpear` ["Master Spear"],
  `TimeLimit`, `NoHold`, `Chains`, `NoYeeks`, `NoCicadas`, `NoMauling`, `NoPassages`,
  `ThreatSlowdown`, `ThreatPanic`, `CreatureKillList` ["Kill List"], `RainTimer`, `BlizzardTimer`,
  `PrecycleTimer`). Each one's own `.cs` file has a header comment with the real implementation
  trace — see the file map below. `GimmickAssignments` is the runtime enabled/disabled lookup
  (Remix-bound, falling back to `GimmickDefaults`); `GimmickGate` is the one shared "should this
  gimmick do anything for this player right now" check every patch funnels through.
- A **Requirement** (`Requirement.cs`/`Requirements.cs`/`RequirementRegistry`) is a separate,
  parallel system: a named, persistent, per-character condition that becomes true and stays true
  (e.g. "reached a given ending", "killed every creature type once"). Currently ~56 registered,
  including the Rain World community's own 50-challenge list (curated in
  `CommunityChallengesGimmick.cs`'s `CommunityChallengesRoster`, cross-referenced against
  `COMMUNITY_CHALLENGES.md`) plus a handful of character-specific ones (Food Quest, Quick
  Broadcast, King, Visit Shelter) and general ones (Ending, Unique Kills). Enabled per character
  through the same `GimmickAssignments` store gimmicks use — a requirement ID and a gimmick ID are
  both just strings to it. `RequirementCompletion` persists satisfied (character, requirement)
  pairs and fires `OnSatisfied` for any consumer (Community Challenges' own cycle-end popup is one;
  nothing assumes it's the only one).
- `PrimalOptions.cs` is the Remix config screen: a **permanent character grid** (one button per
  real vanilla character, colored by `GimmickDef.HomeCharacter`/`PlayerGraphics
  .DefaultSlugcatColor` where set) with a **detail area appended below it** that swaps between a
  character's Gimmicks tab, Requirements tab, a gimmick/requirement's settings sub-view, or an
  add-picker — switching characters always overwrites whatever the detail area was showing. A
  **mode gate** (Primal/read-only vs. Custom/editable) sits in front of this, chosen once per
  session from a splash screen built from `modinfo.json`'s own `name`/`version`/`authors`/
  `description` (so the mode-select screen's title/credits/blurb can never drift from
  `modinfo.json`).
- **Shared helpers** every gimmick/requirement leans on instead of reimplementing: `GimmickGate`
  (the player → real character → `IsActive` → `IsEnabled` gate), `PrimalSaveMarkers` (this mod's
  `unrecognizedSaveStrings` marker convention + a cached lookup), `PrimalMenuAccess` (the one
  reflected `KarmaLadderScreen.saveState` handle menu-side patches share), `ThreatReader` (the
  threat-number lookup both Threat gimmicks read, memoized per frame), `PrimalSettings` (mod-wide,
  not per-character, settings — currently just the Tab slot-switch hotkey), and `SurvivorEvents`/
  `PrimalKillTracker`/the various `Survivor*.cs` files (global, gimmick-agnostic tracking
  mechanisms — room transitions, kills, taming, toll state, etc. — that Requirements subscribe to).
- `PrimalSlotOptionsMenuHooks.cs` adds the 4th "PRIMAL SLOT" button to the vanilla Options menu,
  driving the exact same `Menu.OptionsMenu.SetCurrentlySelectedOfSeries`/`GetCurrentlySelectedOfSeries`
  machinery vanilla's own 3 buttons use. `PrimalSlotTabSwitchHook.cs` adds a Tab-to-switch shortcut
  on the character-select screen with its own black-screen-cover + animated slide transition — see
  that file's own header for the full mechanism (it replicates `OptionsMenu`'s own slot-switch
  three-liner directly, since there's no live `OptionsMenu` instance on that screen to call).
- `RainWorldHooks.cs` — a Postfix on `RainWorld.OnModsInit`. Runs `GimmickDefaults.Apply()`,
  `RequirementDefaults.Apply()`, `RequirementRegistry.RegisterAll()`, registers the Remix screen.
  **Do not move any of this earlier** — see Gotcha #2.

### File map (`src/Primal/`)

Each gimmick/requirement file's own header comment is the authoritative source for its mechanism —
this list is for orientation, not a substitute for reading the file.

- `Plugin.cs` — BepInEx entry point; `OnEnable()` only does `_harmony.PatchAll()` (see Gotcha #2).
- `PrimalSlot.cs` — reserved-slot mapping + `IsActive` gate (see Current architecture).
- `Gimmicks/GimmickDef.cs` / `GimmickRegistry.cs` / `GimmickAssignments.cs` / `GimmickGate.cs` /
  `GimmickDefaults.cs` — the gimmick system itself (definition, registry, runtime
  enabled/disabled store, shared gate, default assignments).
- `Gimmicks/Requirement.cs` / `Requirements.cs` / `RequirementDefaults.cs` — the parallel
  Requirements system (base class + registry + completion tracking in `Requirement.cs`; every
  concrete requirement in `Requirements.cs`, the biggest single file in the project at ~4,100
  lines, one class per requirement with its own detection trace in its own doc comment).
  `COMMUNITY_CHALLENGES.md` is the reference list of all 50 community challenges' names and
  original source descriptions, used when matching up `RequirementRegistry` entries to that list.
- `Gimmicks/PrimalOptions.cs` — the Remix config screen (~1,700 lines: character grid, mode gate,
  Gimmicks/Requirements tabs, settings sub-views, add-pickers). See Current architecture above.
- `Gimmicks/PrimalSaveMarkers.cs` / `PrimalMenuAccess.cs` / `ThreatReader.cs` / `PrimalSettings.cs`
  — shared helpers (see Current architecture above).
- `Gimmicks/RainWorldHooks.cs` — mod-startup wiring (see Current architecture above).
- `Gimmicks/PrimalSlotOptionsMenuHooks.cs` / `PrimalSlotTabSwitchHook.cs` /
  `PrimalSlotSelectButton.cs` — the three ways to reach the Primal slot (Options-menu button; the
  configurable key, Tab by default, on character-select; and the top-right PRIMAL CHARACTERS
  button added 2026-12-01). The last two share `PrimalSlotSwitcher.TryBeginToggle` so they cannot
  diverge. See Current architecture above.
- `Gimmicks/PrimalCharacterNames.cs` — relabels every character "PRIMAL &lt;NAME&gt;" on the
  character-select "new game" screen while on the Primal slot, with a written description for the
  4 characters with real content (Gourmand/Spearmaster/Sofanthiel/Artificer — gimmick-driven,
  rebuilt live from `GimmickAssignments`) and a static "Primal version not implemented" for the
  other 6 (Survivor/Monk/Hunter/Rivulet/Saint/Watcher). Edit this file's `if`/`else if` chain to
  change a character's Primal name/description.
- `Gimmicks/PrimalUnimplementedPortraits.cs` — blacks out the character-select portrait for those
  same 6 "not implemented" characters on the Primal slot (Postfix on
  `Menu.MenuDepthIllustration.GrafUpdate`, recoloring the specific "Slugcat" illustration layer).
- `Gimmicks/PrimalPortraitOverride.cs` — a Primal-mode-specific character-select portrait override
  (added during the 2026-09-17 UI redesign — see that file's own header for exactly what it swaps
  and when).
- `Gimmicks/MiseryGimmick.cs`, `SlugpupGimmick.cs`, `OneSpearGimmick.cs`, `TimeLimitGimmick.cs`,
  `NoHoldGimmick.cs` (generalized 2026-09-18 from the old single-purpose `NoSpears`, now deleted),
  `ChainsGimmick.cs`, `NoYeeksGimmick.cs`, `NoCicadasGimmick.cs`, `NoMaulingGimmick.cs`,
  `NoPassagesGimmick.cs`, `ThreatSlowdownGimmick.cs`, `ThreatPanicGimmick.cs`,
  `CreatureKillListGimmick.cs`, `RainTimerGimmick.cs`,
  `BlizzardTimerGimmick.cs`, `PrecycleTimerGimmick.cs` — one file per gimmick (see Current
  architecture's list above and each file's own header comment). `PrimalArtificerScene.cs` and
  `PrimalSpearmasterScene.cs` reskin those two characters' select-screen/ending PORTRAIT art for
  the Primal slot (see `scenes/primal artificer/`, `scenes/primal spearmaster/`, and the
  2026-11-14 section above — including the "factor these two into one table-driven reskin before
  adding a third" note). `PrimalRivuletScene.cs` does the same for Rivulet as of 2026-11-30
  (art extracted from the user's .kra — see "Primal Rivulet portrait scene" above). That
  supersedes this map's previous claim that "Rivulet has no custom reskin", which held only
  between 2026-11-16 — when the portrait stopped being blacked out by
  `PrimalUnimplementedPortraits.cs` and fell back to plain vanilla art — and the 11-30 reskin. Generated portrait art is built from `art-source/<character>/` by
  `scripts/build-<character>-scene.py`; `scenes/` holds only generated output and is deployed, while
  `art-source/` is the hand-drawn input and is not. None of these touch the ending CUTSCENE: the
  void-sea ending slideshow (`ArtificerOutro`, `Outro_Artificer1..5`) is untouched by art, and
  `ChainsVoidSeaEnding.cs` is the one file that changes what happens during that ending (see the
  2026-11-14 section near the top).
  `PrimalKillTracker.cs` is the global (not per-gimmick) "which creature types has this character
  ever killed" tracker both `CreatureKillListGimmick` and the Unique Kills requirement read.
- `Gimmicks/CommunityChallengesGimmick.cs` / `CommunityChallengeCountRequirement.cs` — the
  cycle-end CHALLENGES button and its summary dialog, plus Survivor's "complete N of the 50"
  requirement. Both are CONSUMERS of the Requirements layer, not owners of it (see
  `Requirement.cs`'s header). `CommunityChallengesNotifications` in the first file is also the only
  thing that shows a live "challenge complete" popup — and it filters to the 50-challenge roster,
  which is why every other requirement completes silently (see `InvKingAnnouncement.cs`).
- `Gimmicks/InvKingAnnouncement.cs` — the "Inv has become King" banner and karma thump for
  `InvHighestPointRequirement` (2026-12-01); the first per-requirement completion feedback in the
  mod, and the template for giving any other requirement a payoff.
- `Gimmicks/PermanentShelterFailureGimmick.cs` — every shelter successfully slept in stays broken
  for the rest of the save (Rivulet's default; see "Rivulet shelter routing" above).
- `Gimmicks/PrecycleCreatureDens.cs` — keeps creatures from hiding in dens for the whole of
  Rivulet's precycle (see "Precycle creatures vanish" above).
- `Gimmicks/RainTimerHud.cs` / `ShelterCounter.cs` — the two custom HUD parts (rain countdown under
  the campaign timer; `slept / total` top-right inside shelters). Together they are the working
  reference for adding an `HUD.HudPart` here: fade handling, the `_lastAlpha`/`_alpha` +
  `timeStacker` pair, and `SafeScreenOffset`. `ShelterCounter.cs` also holds the background
  shelter-count job and its on-disk cache.
- `Gimmicks/Survivor*.cs` (CheckpointRun, CreatureTracking, CreatureVariant, DreamState,
  EchoEncounter, Events, HazardDeath, MoonDelivery, Pinning, PoleMimicPredation, Predation,
  RegionMarkers, SeedCobEaten, ShelterContents, Taming, TollRoster, TollState, VanillaProgress,
  VultureSignal) — the global, gimmick-agnostic tracking mechanisms the Requirements system
  subscribes to (room transitions, eating, death causes, taming, toll outposts, etc.). Each file's
  own header comment explains exactly which vanilla mechanism it reads and why.
- `CHARACTER_DESIGN_STATUS.md` — a self-contained status audit matching a user-supplied
  per-character gimmick+requirement target table against what's actually implemented; the
  authoritative source for "is X character's intended default setup actually done" as of
  2026-09-18 (see that file directly rather than this doc for the current answer on any specific
  row — it was kept up to date through several follow-up rounds the same day it was written).

## Gotchas

Read these before debugging anything that "silently doesn't work," crashes the Remix menu, or
"does nothing" after a change. Each one cost real time to root-cause; the lesson at the end of each
is the part worth remembering even if the specific symptom never recurs exactly.

### Gotcha #1 — direct field/property access can compile fine and still crash at runtime

The compile-time reference assembly (`lib/PUBLIC-Assembly-CSharp.dll`) is a "publicized" copy of
the game's real assembly, with every field/method's accessibility forced to `public`. **The actual
assembly running on the user's machine still enforces the ORIGINAL (non-public) accessibility.**
Code that directly reads/writes a field that's non-public in the real game (e.g.
`PlayerGraphics.player`) compiles cleanly against the publicized reference, but throws
`FieldAccessException` at actual runtime once Harmony JITs the patch against the real assembly.

This caused the long-running "Spearmaster's grab freezes the game" bug: `OneSpearGimmick.cs`'s
`Prefix` on `setSpearProgress` did `__instance.pGraphics.player`, and `PlayerGraphics.player` is
non-public in the real assembly. The exception threw silently every tick near spear-charge
completion, swallowed by the game's per-creature update loop — the character just stopped
responding to input, nothing in BepInEx's log. **Found via Unity's `exceptionLog.txt`**, not by
reading code. Fixed by reading the field through reflection (`AccessTools.Field(...).GetValue(...)`,
cached), which bypasses the JIT-level accessibility check.

**Lesson:** if a character "just stops responding to input" or something "silently doesn't work"
with nothing in BepInEx's log, stage and read `exceptionLog.txt`/`consoleLog.txt` from the game
root FIRST, before theorizing from code review. Audit for this same class of bug wherever this
codebase directly accesses a field/property on a vanilla type via `.` — if it isn't something a
`[HarmonyPatch]` attribute already targets by name (which goes through reflection and is safe),
check real accessibility before trusting the publicized reference. Method calls patched by name
(`nameof(...)` in `[HarmonyPatch]`) and type tokens (`typeof(X)` in `[HarmonyPatch(typeof(X), ...)]`)
are NOT subject to this — only a plain `.field`/`.Method()` access on a vanilla instance is at risk.

**Applies to `reference/GameSource/` too** — it's decompiled from the same publicized assembly, so
its access modifiers prove nothing either (confirmed: it shows `public Player player;` on
`PlayerGraphics`, the exact field this Gotcha proved non-public). Use it to find a *method* to
Harmony-patch by name (unaffected), not to decide whether a *field* is safe to access directly.

**How to actually check, rather than guess** (the step this Gotcha asks for but never spelled out
— added 2026-12-01): read the modifier off the REAL shipped assembly, which is a different file
from both `lib/PUBLIC-Assembly-CSharp.dll` and `reference/GameSource/`:

```sh
REAL="/c/Program Files (x86)/Steam/steamapps/common/Rain World/RainWorld_Data/Managed/Assembly-CSharp.dll"
~/.dotnet/tools/ilspycmd.exe -t <Type> "$REAL"
```

Use the control case to confirm the dump is the real one before trusting it: `PlayerGraphics`
must show `private Player player`. If it says `public`, you're reading a publicized copy — stop.
Nested types work as `-t MoreSlugcats.SpeedRunTimer`. This is how TimeLimitGimmick's per-run
rewrite (2026-12-01) established that the whole MSC campaign-timer surface is genuinely public and
needed no reflection; that file's header carries the resulting verified member list.

**Applies to methods too, not just fields (confirmed via Gotcha #7's own investigation):**
`ConfigHolder.Save()` shows public in the compile-time reference but threw
`MethodAccessException` at runtime every time it was called directly — fixed the same way, via
`AccessTools.Method(...).Invoke(...)`.

### Gotcha #2 — game-registered content isn't safely readable from `Plugin.OnEnable`

`MoreSlugcatsEnums.SlugcatStatsName.Gourmand`/`.Spear` and similar `ExtEnum` values are registered
by the game itself during its own startup — not compile-time constants. Reading `.value` on them
from `Plugin.OnEnable()` (BepInEx's Chainloader stage, before any `RainWorld` instance exists)
throws `NullReferenceException`. This previously happened inside `GimmickDefaults.Apply()`, called
first thing in `OnEnable()` with nothing catching it — **silently disabling every single Harmony
patch in the mod**, including the PRIMAL SLOT button, with no error in BepInEx's log (just a
missing "loaded" line, easy to miss).

**Fix, in place:** `GimmickDefaults.Apply()`/`RequirementDefaults.Apply()`/Remix-screen
registration all run from a Postfix on `RainWorld.OnModsInit` (`RainWorldHooks.cs`) — the standard
point by which all game-registered enums already exist. `Plugin.OnEnable` now does nothing but
`_harmony.PatchAll()`, wrapped in try/catch with `Logger.LogError`.

**Lesson:** anything touching `MoreSlugcatsEnums`, `WatcherEnums`, or similar game-registered
content must not run from `Plugin.OnEnable`. Use `RainWorld.OnModsInit` (or later).

### Gotcha #3 — verifying real accessibility without a live test: cross-check another installed mod

When it isn't possible to just run the game and check, a cheap, reliable substitute: disassemble
another mod already installed on the user's machine and known to work, and grep it for the same
member access. If a real, currently-running mod already does the exact same direct (non-reflection)
access, that member is genuinely accessible on this game version. Used to greenlight
`RainWorldGame.clock`, `Creature.Die()`, and `Creature.get_dead()` by finding them used directly in
**Rain Meadow** and **Pupify** (both confirmed actually installed/running on this machine).

**Lesson:** when a live test isn't available, "does another real, working mod already do this
exact thing directly" is a solid substitute for guessing from the publicized reference assembly's
access flags alone.

**Superseded as the first resort (2026-12-01).** This is circumstantial evidence -- "another mod
gets away with it" -- and it only answers the question for members some other mod happens to
touch. Reading the modifier straight off the real shipped assembly with `ilspycmd` answers it
directly, for any member, in one command: see Gotcha #1's "How to actually check, rather than
guess". Use that first; keep this one for when no decompiler is available.

### Gotcha #4 — a `Configurable<T>` can only ever be bound to one UIconfig element at a time

Opening the same gimmick's Remix settings sub-view a **second** time crashed the whole
`OptionInterface` with `Menu.Remix.MultiuseConfigurableException: Configurable X is bound to
multiple UIconfigs`. Root cause: a `Configurable<T>` keeps an internal reference to whichever
UIconfig control (`OpCheckBox`, `OpUpdown`, etc.) is currently bound to it, and `OpTab.RemoveItems`
only detaches an element from the tab's display list — it does **not** unbind it from its
`Configurable`. So rebuilding a fresh `OpCheckBox` against the same `Configurable<bool>` a second
time collided with the still-bound first instance.

**Fix, in place:** every `*Settings`/settings-building class lazily builds its `List<UIelement>`
once per character and caches it in a `Dictionary<string, List<UIelement>>`, returning the exact
same instances on every later call instead of constructing fresh ones.

**Lesson:** any `UIelement` wrapping a `Configurable<T>` must be constructed **at most once** per
`Configurable` for the life of the `OptionInterface` instance. A drill-down/paged Remix UI that
shows the same setting more than once must build it once and cache+reuse — never rebuild fresh.

### Gotcha #5 — a stale, un-rebuilt DLL silently masks every source change, and looks exactly like a broken feature

A reported "did nothing at all" bug turned out to be a build artifact predating every relevant
source change — the DLL being tested simply didn't contain the new code yet. Checking build
timestamps (local `bin/Debug/Primal.dll` / `mod/plugins/Primal.dll` vs. the newest relevant `.cs`
file) ruled this in directly rather than re-deriving the feature's logic from scratch. The deeper
root cause that round: `dotnet build` itself had been silently failing for an unknown number of
past sessions (`Gimmicks/AltCharacterIdentity.cs`, leftover dead code from discarded design #2,
called a method that no longer existed) — meaning an unknown number of earlier "confirmed working"
results may have actually been tested against a stale DLL too.

**Lesson:** when a change "does nothing at all" (as opposed to doing the *wrong* thing), a stale
build/deploy is at least as likely a cause as a silent logic bug — check `dotnet build`'s own
output and artifact timestamps/sizes before re-deriving the feature's logic. A successful
`dotnet build` only updates `bin/Debug/` and (via the csproj's `CopyToModFolder` target)
`mod/plugins/Primal.dll` — it does **not** touch the actually-installed copy at
`...\StreamingAssets\mods\Primal\plugins\Primal.dll`, which still needs a manual (or
scripted) copy every time. A "rebuilt but forgot to redeploy" report looks identical to a real bug.

### Gotcha #6 — leftover Harmony patches from a discarded design can be broken by construction, with no external trigger needed

Deleting a discarded design's *source files* isn't enough if a `[HarmonyPatch]`-decorated class
from that design is still being compiled — it runs every frame regardless of whether anything else
still references it, and can fail in a very active, very visible way even though the design itself
is abandoned. A leftover `SlugcatSelectMenuHooks.cs` (from discarded design #2) was still patching
`SlugcatSelectMenu.Update` every frame; its own "is this character visible" check could never
return true once the registry it depended on stopped being populated, so it burned its per-frame
budget in an infinite loop with no valid target — producing an almost-blank, slow-loading character
select screen that looked like a UI/sizing bug but was actually this.

**Lesson:** when cleaning up a discarded design, find and remove *every* `[HarmonyPatch]` class it
left behind, not just whatever causes a compile error. "Dead code, doesn't run anymore" isn't true
for an active Harmony patch just because the design around it was abandoned.

### Gotcha #7 — Remix's own config-load pass silently skips any OptionInterface with nothing Bound yet

Per-character gimmick/requirement assignments weren't surviving a game restart. Root cause, from
disassembling the real game assembly's Remix/config plumbing:

- `RainWorld.PostModsInit` (runs automatically on every launch) calls `MachineConnector
  ._LoadAllConfigs()`, which calls `_LoadConfigFile()` on every registered `OptionInterface`.
- `OptionInterface._LoadConfigFile()` is a **no-op unless `HasConfigurables()` is already true** —
  i.e. unless `config.Bind()` has already run for at least one key on that OI.
- A newly-registered OI's `Initialize()` (where this mod used to do all its `config.Bind()` calls)
  is only ever called once the player actually opens that mod's own Remix page — nothing calls it
  automatically at startup.
- So on every launch, by the time `PostModsInit`'s automatic load pass ran, `HasConfigurables()`
  was still false, the saved file was never read into memory, and every gimmick's
  `GimmickAssignments.IsEnabled()` fell back to the hardcoded default — looking exactly like
  "assignments silently reset to default every restart."

**Fix, round 1 (load side):** split the config-binding loop into an idempotent
`EnsureConfigBound()`, called eagerly from `RainWorldHooks.Postfix` (during `OnModsInit`, before
`PostModsInit`) in addition to its existing lazy call from `Initialize()`.

**Round 2 (save side) — still didn't work.** Remix's own per-mod config screen has a separate,
native "SAVE" button, distinct from just backing out — which this mod's own full-screen custom UI
gives no indication of and may crowd out entirely. Fixed by having the one method every assignment
change already funnels through call `config.Save()` immediately and unconditionally.

**Round 3 — still didn't work, and this is the one that actually closed the loop.** Checked real
evidence instead of re-theorizing: the user's actual `ModConfigs` folder had **zero bytes ever
written** for this mod, and `LogOutput.log` had the exact answer already logged by round 2's own
try/catch — `ConfigHolder.Save()` was throwing `MethodAccessException` on every call (Gotcha #1,
applying to a method this time, not a field; its `public` flag in the compile-time reference proves
nothing). **Fixed** by calling it through `AccessTools.Method(...).Invoke(...)` instead of
directly — now actually reaches `File.WriteAllText` inside the real `ConfigHolder.Save()`.

**Lessons:**
- A `Configurable<T>` only reflects a previously-saved value once *both* `Bind()` and
  `ConfigHolder.Reload()` have run for that key — any value that needs to be correct on the very
  first frame needs its `Bind()` to happen at `OnModsInit`, not lazily inside `Initialize()`.
- Don't assume a framework's standard UI affordance (a native "SAVE" button) is reachable once a
  mod has replaced that screen's content with its own layout.
- When a defensive try/catch exists specifically to survive an unknown failure mode, the exception
  it logs is the fastest way to find that failure mode — check the log before re-theorizing.
- Checking the actual on-disk artifact a fix is supposed to produce (here: the mod's own
  `ModConfigs\*.txt`) is a strong, cheap sanity check, immediately distinguishing "never wrote
  anything" from subtler bugs like "wrote it to the wrong place."

### Gotcha #8 — an `OpScrollBox`'s own `AddItems`'d children are never cleaned up by the ordinary teardown

A real, reproducible bug found by actually running the game and clicking through the Remix menu
live (not reasoning from disassembly alone): after visiting the add-gimmick picker or any gimmick's
settings sub-view (both wrapped in `OpScrollBox`) and then navigating elsewhere, the new view's
elements sometimes didn't respond to clicks, or a click silently fired a stale, invisible control
left over from the *previous* screen (confirmed directly: a click aimed at one character's grid
button instead fired a leftover row from an earlier picker visit, silently assigning a gimmick to
the wrong character).

**Root cause, from reading the decompiled framework source:** `OpScrollBox.AddItems(items)` adds
each item directly to the owning `OpTab` as its own child — but `PrimalOptions.ShowDetail(items)`
only ever tracked the scroll box *container* in its teardown list, never the rows/controls added to
it afterward (they didn't exist yet when `ShowDetail` was called — the scroll box has to be
attached to the tab before it can accept items at all, see the `OpScrollBox`-ordering note just
below). `OpTab._RemoveItem` detaches an element from the tab's list but **never calls
`Deactivate()`** — the method that cascades into a scroll box's own children — so removing the
by-then-empty-as-far-as-tracking-knows scroll box left every row/control it ever held permanently
attached, still drawn, still wired to its original closure.

**Fix, in place:** both picker and settings renderers now also append the scroll box's
dynamically-built children into the same teardown list, right after handing them to
`scrollBox.AddItems(...)` — no new API, just extending existing bookkeeping to cover these too.

**Separate, related fact about `OpScrollBox` (not itself a leak, but a hard requirement found the
same way):** `OpScrollBox.AddItems` throws `InvalidOperationException` if called before the scroll
box itself has been committed to its `OpTab` — so any renderer using one must call `ShowDetail` (or
equivalent) with the still-empty scroll box first, and only populate its rows afterward in a second
step.

**Lesson, methodology:** this was found by *reproducing the actual behavior live* and reading the
exact framework source that explains it — not by re-guessing pixel coordinates. For any future
"layout looks wrong"/"clicks misbehave" report: get it on screen first; if something behaves oddly,
check whether it's a *stale/leftover element* problem before assuming it's a `pos`/`size` number
that needs nudging — anything going through `OpScrollBox`, or any other framework object with its
own child-tracking, is a candidate. Also: synthetic/automated clicks against this game window have
been unreliable in testing (hover state updates correctly, but `OnClick` itself is intermittent) —
a real in-person test is still the reliable way to confirm any Remix UI fix.

### Gotcha #9 — changing a `Configurable<T>`'s default in source code never retroactively changes an already-saved value

`owner.config.Bind(key, defaultValue, ...)` only ever writes `defaultValue` into
`rokas.primal.txt` the FIRST time that key is ever bound. Every later `Bind` call for that same
key reads whatever's already on disk and ignores `defaultValue` — forever, no matter how many times
the source code's own default changes afterward.

**Why this matters, concretely:** Chains' escape-timer default was fixed from 90 to 0 in code,
rebuilt, redeployed, verified byte-identical on disk — and changed *nothing* observable in-game,
because every character's `*_Chains_escapeTimerSeconds` key had already been written as `90`
during earlier testing, before the fix existed. The fix was correct; it just wasn't reachable,
because the live value was coming from disk, not the constant that got changed.

**General lesson — this will happen again for ANY setting, not just this one.** Once a character
has ever had Remix open (or this mod has ever run with that character selected, which binds every
setting for them regardless of whether a Settings sub-view was actually opened), every one of that
character's `Configurable<T>` keys is permanently written to `rokas.primal.txt` at whatever value
was in effect then. Tuning a default afterward only affects a *fresh* character — fixing a value
for a character/save that already exists requires directly editing (or clearing) their key in the
live config file too. There's no migration mechanism in this codebase for forcing an existing saved
value to a new default; building one (e.g. a version-stamped marker) would be a deliberate choice,
not something that happens for free.

**How this is actually caught:** log the LIVE bound value at the exact moment it's used, not just
that something happened (`UpdateLock`'s escape-timer check now logs the real seconds value) — then
grep `rokas.primal.txt` directly once the log shows a value the source no longer defaults to. Reach
for this on any future "I changed the default and nothing happened" report, before re-suspecting
the surrounding logic.

### Gotcha #10 — a portrait layer renders ~83px HIGHER than its own position in the PNG

Framing new scene art by measuring a screenshot and treating those coordinates as PNG coordinates
produces art that sits too high and gets clipped at the top edge. **The game draws a portrait layer
about 83px higher (in 1366x768 canvas units) than where the content sits in its own PNG.**

Measured, not guessed: composite a character's layer PNGs, then search for the (dx, dy) shift that
best aligns that composite's mask against a real screenshot of it (best intersection-over-union).
Artificer came out at `dy=-88` (IoU 0.889) and Spearmaster at `dy=-78` (IoU 0.959), consistently,
across every scene variant. The ~10px spread between them is parallax — `MenuDepthIllustration`
moves a layer by up to `80/depth` (~22-38px) depending on the instant the shot was taken — so treat
the offset as ~83px ± parallax, not an exact constant. Horizontal is 1:1 (dx within a few px).

**CAUSE IDENTIFIED 2026-11-30: it is `SlugcatSelectMenu.SlugcatPage.sceneOffset`.** `AddImage()`
sets a per-character offset and the whole `InteractiveMenuScene` is drawn at it — for Rivulet,
Spearmaster, Artificer, Saint and Gourmand it is `new Vector2(10f, 75f)`; Survivor, Sofanthiel and
Watcher use `(-10f, 100f)` and Hunter `(10f, 45f)`. Menu y counts up, so `+75` draws the scene 75px
HIGHER on screen than its PNG row, with x shifted +10. That is the whole of the measured "~83px",
and the ±parallax spread explains the rest. Nothing mysterious, and nothing to do with Futile.

**The practical consequence, which bit twice:** the scene moves but the name/description labels do
NOT — they are separate `subObjects` of the page at absolute menu coords. So to reason about art vs
text in PNG space, shift the TEXT down by `sceneOffset.y`. The labels (`imagePos` is `(683, 484)`;
`difficultyLabel` at `imagePos.y - 249`, size 30; `infoLabel` 60 lower, size 60, both centred within
their rect — `MenuLabel.GrafUpdate` does `label.y = DrawY + size.y/2`) land, in PNG space, at:

    name         x 573..773,  y 578..608
    description  x 473..873,  y 608..668

**How to avoid the whole problem:** frame new art in PNG space against **vanilla's own portraits**,
never against another Primal one. Measured from the shipped PNGs' sizes + their `positions.txt` +
the half-height rule for non-Basic shaders: vanilla Spearmaster occupies x 436..890, y 131..587 and
vanilla Rivulet x 421..940, y 203..587 — **both stop at y 587**, i.e. just above the name label.
Use `y 131..587`, centred on x 683. `scripts/build-rivulet-scene.py` and
`build-spearmaster-scene.py` both document and implement exactly this.

**Lesson (updated 2026-11-30, after this bit a third time):** comparing ASSETS rather than
screenshots is necessary but not sufficient — the asset you compare against must be **vanilla**.
The first Spearmaster/Rivulet framing used the Primal *Artificer* art as the "known-good" box, but
that art has the same defect, so both inherited it and the user reported both portraits colliding
with the text. An in-repo asset is not a reference just because it shipped; only the game's own
art is.

## Current status (as of 2026-11-02)

> **Stale snapshot -- read "Open items (as of 2026-12-01)" near the top first.** This section was
> written 2026-11-02 and has not been rewritten since; a month of work (the whole Rivulet shelter
> routing / precycle / HUD / portrait / void-sea-ending run, and the 2026-12-01 Time Limit, King
> and character-select-button changes) landed after it. Where the two disagree, Open items wins.
> Kept rather than deleted because the "never confirmed in-game" inventory below is still the only
> list of what has and hasn't actually been seen working, and that distinction is the single most
> useful thing in this document. Two corrections known as of 2026-12-01: **TimeLimit** is no longer
> merely "implemented, never confirmed" -- its per-run clock was wrong twice (2026-11-15,
> 2026-12-01) and is now derived from the on-screen timer; and the Void Sea ending listed as
> un-implemented elsewhere was in fact built 2026-11-14.

**Confirmed working in-game, with real test evidence:**
- **Chains gimmick** — core lock/unlock mechanic, the creature-arrival fix, the shortcut-type
  sealing rules (room-to-room pipes + creature dens locked; within-room shortcuts + creature
  transport left open), and the escape-timer fix are all confirmed via direct play (most recently
  2026-11-02: three separate LC_SUBWAY02 locks, up to 62 creatures tracked, every one cleared
  legitimately via creatures dying — see `ChainsGimmick.cs`'s own header for the full trace).
  Settings-import (banlist checkboxes/presets, catch-late-arrivals, faux-hunted burden) is built
  and present but its own in-game status beyond the core mechanic is unclear.
- **Primal Slot Tab-switch** — base switch + the animated slide transition (rounds 1-3) confirmed
  working. Character preservation across the switch and per-real-slot Primal counterparts (rounds
  4-5) are implemented but not yet confirmed in-game.
- **Config menu UI** — the permanent character-grid-plus-detail-panel layout, settings sub-views,
  and scrollable add-pickers are confirmed working in-game (2026-09-13).

**Implemented, present in current source, builds clean — but never confirmed in-game.** This is
everything else: Misery, Slugpup (including its 2026-09-15 rewrite onto `isSlugpup` rather than
`SlugCatClass`, and its "ends on beating the game" feature), OneSpear/Master Spear, TimeLimit,
NoHold, NoYeeks, NoCicadas, NoMauling, NoPassages, Threat Slowdown, Threat Panic, Kill List, Rain
Timer, Blizzard Timer (including its render-bug fix), Precycle Timer, the entire Requirements
system (all ~56 requirements, including all 50 community challenges), and every UI redesign round
since the character/requirements split (icons, Primal/Custom mode gate, scrollbar/padding fixes).
**Why:** most of this was written during a period with no local build toolchain available, so it
was implemented from careful reading of decompiled vanilla source and cross-referenced reference
mods, but genuinely never compiled or run before being handed off — and the "no toolchain" caveat
attached to each of these in this doc's older history is itself now obsolete (a real toolchain has
been available on this machine since 2026-09-15), which is exactly why **the absence of a build
excuse doesn't mean these are untested — they're specifically waiting on an in-game test pass,**
not a compile check. Each file's own header comment states what to check when testing it. Treat
none of this as "probably fine" until actually played.

**New, not yet tested at all (2026-11-02): Rivulet's Precycle Timer, completed and defaulted.**
Rivulet previously had `PrecycleTimer` built but never actually assigned (see `GimmickDefaults.cs`,
new line) -- now defaulted onto Rivulet with `FrequencyPercent=100`/`DurationPercent=50` (the
original design table's own "50% multiplier, 100% chance" row), completing it. Also rebuilt the
old plain on/off "Force shelter unavailable" checkbox into two new settings, per direct request:
`ShelterFailureChancePercent` (0-100, an independent roll alongside the flood chance, defaulted to
100 for Rivulet specifically — the design table's own "100% shelter failure") and
`PermanentShelterFailure` (a new checkbox, off by default for everyone including Rivulet — not
part of either request). **Not to be confused with the separately-tracked, unrelated "Rivulet
shelter permanent failure" issue flagged at the top of this file** (that one is about
`VisitShelterRequirement`'s own shelter-visit tracking, deliberately deferred; this is a brand-new,
intentional PrecycleTimer feature with a similar-sounding name purely by coincidence). See
`PrecycleTimerGimmick.cs`'s own header comment for the full mechanism — in short: vanilla's own
`World.brokenShelters` flag is never cleared anywhere in vanilla's own code once set, so by default
(Permanent unchecked) this gimmick now actively resets a shelter it broke back to usable the moment
the character next successfully sleeps/saves anywhere (`PrecycleShelterFailureResetHook`, a new
Postfix on `RainWorldGame.Win`); checking Permanent skips that reset, reproducing vanilla's own
un-reset behavior instead. Builds clean. **When testing:** (1) as Rivulet, confirm a precycle
happens essentially every cycle and the head-start lasts roughly half of vanilla's own normal
range; (2) confirm the current shelter becomes unusable (can't hibernate there) during that
precycle; (3) with "Permanent shelter failure" unchecked (the default), sleep successfully in ANY
shelter and confirm the previously-broken one becomes usable again afterward; (4) check "Permanent
shelter failure" and confirm a broken shelter now stays broken even after a later successful sleep;
(5) check `BepInEx/LogOutput.log` for `[PrecycleTimer]` lines showing the shelter-failure roll and,
on a successful reset, the "shelter failure reset on successful sleep" line.

**RESOLVED (2026-11-07): Kill List now reads vanilla's own real, persistent per-species kill
counter (`SaveState.kills`) instead of this mod's own `PrimalKillTracker` record.** Full story,
across two rounds:

**Round 1 (2026-11-03):** the user asked to double-check the Kill List popup shows kills across
the whole playthrough. Code reading suggested it should (`PrimalKillTracker.IsKilled` checks
permanently-persisted markers OR the in-memory pending set) -- but reading the real save file
(`sav666667`, Artificer, 424 played cycles) found ZERO `PRIMAL_KILLLIST` markers ever persisted,
matching the user's symptom exactly (pending kills look right within one session, but nothing
ever reaches disk, so a relaunch wipes it). Added logging to the commit pipeline, and separately
(per direct request) hand-edited the live save file to mark every roster creature as killed for
Artificer except Rain Deer/Guardian, as a stopgap.

**Round 2 (2026-11-07) -- the stopgap itself became the next bug report, which pointed at the
real fix.** The user reported the popup then showing literally EVERY tracked species as killed
right after a cycle ended, correctly suspecting this mod's own tracking was "forcing the kill
list... the game actually thinks I killed those creatures" -- and asked directly for the popup to
instead read "the same data thats used at the end of a campaign to show how many killed creatures
there are," giving a concrete, checkable example: "over 1000 scavengers... exactly one
leviathan... no rain deers or guardians."

That data is real and already exists in vanilla, confirmed by reading `Menu
.StoryGameStatisticsScreen.cs` (the actual post-campaign Statistics screen) and `SaveState.cs`:
**`SaveState.kills`** (`List<KeyValuePair<IconSymbol.IconSymbolData, int>>`) is vanilla's own
persistent per-creature-type kill counter, the exact field that screen's own `KillsTable` reads.
Critically, `SaveState.AppendCycleToStatistics` populates it **unconditionally on every cycle end,
win OR death** (confirmed in its own source -- only the separate `deaths` counter is conditional
on the `death` parameter; `AppendKills` itself isn't) -- this is precisely why `PrimalKillTracker`
never matched what the user wanted: it deliberately discards a cycle's kills on death, which
vanilla's own real statistic never does.

**Fix:** `CreatureKillListGimmick.cs`'s `KillListDialog`/`ComputeSize`/`KillListSignalHook` all
take a `SaveState` now (not a bare `DeathPersistentSaveData`), and a new `GetKillCount` reads
`saveState.kills` directly by matching `.critType`. One real wrinkle found and fixed by reading
the actual live data, not just the vanilla source: plain `CreatureTemplate.Type.Centipede` splits
into MULTIPLE separate `kills` entries sharing that same `critType` but differing `intData` (a
cosmetic sprite-size variant, confirmed in `CreatureSymbol.cs`'s own `Kill_Centipede{1,2,3}`
lookup) -- `GetKillCount` sums every matching entry rather than returning the first match, which
is what a real save's data (two separate `Centipede` entries, intData 1 and 2) actually needed.
Killed entries in the popup now also show their real count next to the name (e.g. "Scavenger
(1595)"), not just a plain killed/not-killed flag.

**Independently verified against the real live save data before calling this done:** parsed
Artificer's full `KILLS` field directly and summed every one of the 55 roster creatures the same
way `GetKillCount` does -- `Scavenger: 1595`, `BigEel` (Leviathan): `1`, `Deer` (Rain Deer): `0`,
`TempleGuard` (Guardian): `0`, matching the user's own verification example exactly. Also reverted
the round-1 stopgap: removed all 106 injected `PRIMAL_KILLLIST` markers from the live save file
(found in both its "save" and "save__Backup" Hashtable entries -- the game's own backup rotation
had copied them into both since round 1) via a precise regex match on exactly the pattern
inserted, not a wholesale restore-from-backup (which would have discarded four real days of
progress since the round-1 backup was taken). A fresh backup
(`sav666667.bak-20261107-before-revert`) was taken first regardless.

**`PrimalKillTracker.cs` itself, and its own logging from round 1, were left exactly as they
were** -- Ranger, Massacre, Saint, Feast, and `UniqueKillsRequirement` all still read it for live,
mid-session detection, which is a genuinely different need (knowing about a kill the instant it
happens, including ones not on Kill List's own 55-species roster) than Kill List's own simple
"show the real ground truth" display -- only `CreatureKillListGimmick.cs`'s own display logic
changed.

**Round 3 (2026-11-08): round 2's fix didn't touch the actual thing the user was looking at.**
Reported tersely: "bug not fixed, still see end of cycle kills." Checked the deploy first (hash
matched the installed DLL -- not a deploy gap this time), then checked `LogOutput.log` directly,
which immediately explained it: `[PrimalArtificerKillList] Death/sleep screen kill list: 62 real
kill(s) this cycle + 53 added.` -- `PrimalArtificerKillList.cs`, a THIRD, entirely separate,
pre-existing patch neither created nor touched by rounds 1-2, never mentioned anywhere in this
doc's prose (only a bare filename in the old file map), and apparently from a session predating
this doc's own 2026-11-02 reorganization. Its own header comment explained everything at once,
including why round 1's save-file edit "changed nothing here": it patches vanilla's
`SleepScreenKills` constructor (the small kill-icon row vanilla itself draws directly on the
death/sleep screen -- a DIFFERENT UI element from this mod's own "KILL LIST" button + popup that
rounds 1-2 actually fixed) and, as originally written, unconditionally injected one FAKE kill of
every known creature type except Rain Deer/Guardian into that cycle's own kill list -- exactly
the "53 added" in the log line, and exactly the "show everything as killed" symptom reported both
originally and again just now, completely independent of anything rounds 1-2 touched.

**Fix, same principle as round 2 (real data, not fabricated data):** rewrote `Build`/`ShouldApply`
to merge in real entries from `SaveState.kills` (every creature genuinely killed at least once,
ever) instead of fabricating one for every known type. No more hardcoded `Names` list, no more
"except Deer/Guardian" special case needed at all -- since neither has a real `SaveState.kills`
entry (confirmed in round 2's own live-data audit: both `0`), accuracy alone reproduces exactly
the exclusion that used to be hardcoded, for the same reason it's now also correct for every other
creature. Reused `PrimalMenuAccess.GetSaveState` (already shared elsewhere in this codebase)
instead of this file's own duplicate reflection fields for the same lookup. Builds clean, deployed
(after waiting for the game to close -- the DLL is locked while Rain World is running, a first for
this mod's deploy history worth remembering: `Copy-Item` will fail with "a file with a user-mapped
section open" if the game is still up). **Not yet confirmed in-game** -- next: end a cycle as
Artificer on the Primal slot and confirm the death/sleep screen's own kill icons now show exactly
the character's real kill history (same creatures/counts as the "KILL LIST" button's own popup),
not every tracked species.

Whether `PrimalKillTracker`'s own commit pipeline has a real bug (the round-1 finding)
is now moot for Kill List specifically, but still relevant to those other consumers -- the
logging added in round 1 is still in place for whenever that's picked back up.

**Round 4 (2026-11-08): round 3's fix was correct but not what the user actually wanted here.**
A screenshot of the death/sleep screen after round 3's deploy still showed a large icon row --
round 3 made `PrimalArtificerKillList.cs` accurate (real `SaveState.kills` entries instead of
fake ones), but it still merged the character's *entire* kill history into that specific row,
and the user's actual intent for this particular UI element was different from "KILL LIST": they
wanted this small vanilla row to just show vanilla's own default per-cycle-only kills, with full
history staying exclusive to the separate "KILL LIST" button. Confirmed via `AskUserQuestion`
("Only this cycle's real kills (Recommended)"). Fix: deleted `PrimalArtificerKillList.cs`
entirely (confirmed via `grep` that nothing else referenced the type, and a clean `dotnet build`
afterward) rather than patching it further -- there was nothing left for it to do once the goal
was "don't touch this screen at all." The death/sleep screen's kill icon row is now 100% vanilla,
unpatched; the "KILL LIST" button (round 2's fix, `CreatureKillListGimmick.cs`'s `GetKillCount`
reading `SaveState.kills`) remains the only place full lifetime kill history is shown. Deployed
and hash-verified after the game was closed.

**Known issues from real testing, status checked against current source (2026-11-02):**
- **"Gourmand's Misery gimmick also spawns yeeks on room entrance; only the exhaustion effect
  should be part of it."** Checked `MiseryGimmick.cs` directly: it contains no yeek-related code at
  all — only the two documented effects (Jump/WallJump exhaustion-max, PainJumps). Either this was
  already fixed in a session not reflected in this doc, or the report doesn't match current source
  for some other reason. **Unresolved/unclear — re-verify in-game before assuming either way.**
- **"Gourmand does not grow up after visit to OE ending."** `SlugpupGimmick.cs`'s
  `SlugpupEndingHook` (Postfix on `RainWorldGame.BeatGameMode`, checking `!standardVoidSea`) looks
  correctly implemented on inspection and should cover this case per its own header's trace — but
  it has never been confirmed working in-game by anyone (see "implemented, never confirmed" above),
  and this report may be the first real test surfacing an actual bug in it. **Needs investigation**
  — don't assume the existing implementation is correct just because it reads correctly.
- **"New Gimmick — Food. Sets how much food the character needs to eat — one value sets minimum,
  other maximum. Give to Gourmand, default min 7, max 11."** Not implemented — no `Food`-related
  gimmick file exists. **Open feature request.**
- **"Spearmaster's death timer (TimeLimit), set to per-run by default, acted cycle-based instead —
  died after a minute in a shelter, and respawning didn't instantly re-kill, had to wait another
  minute."** **RESOLVED 2026-11-15** — it was two independent causes, which is why it read as one
  confusing bug:
  1. *"After a minute"* was not a rate bug at all: the live config had
     `Spear_TimeLimit_minutes = 1` while the source default is 60. Classic **Gotcha #9** — a saved
     Remix value outranks the source default forever. Set back to 60 in
     `ModConfigs\rokas.primal.txt` at the user's request. **Check the saved value before
     suspecting the code on any "it fired too early/late" report.**
  2. *"Per run acted cycle-based"* was a real code bug, now fixed. `RainWorldGame.clock` is a plain
     field on a RainWorldGame that `ProcessManager` reconstructs on **every** switch into
     `ProcessID.Game` (ProcessManager.cs:1004) — and `KarmaLadderScreen`, the base class of both
     the sleep and death screens, continues by requesting exactly that switch
     (KarmaLadderScreen.cs:278). So it restarted at 0 every cycle and after every death. "Per run"
     now reads vanilla's own persistent campaign clock instead — `SaveState.totTime +
     DeathPersistentSaveData.deathTime` (seconds, committed per cycle by
     `StoryGameSession.AppendTimeOnCycleEnd`, never reset anywhere in the game's code) plus the
     in-progress cycle from `playerSessionRecords[0].time`. That is the same number the continue
     page and statistics screen show. Not yet re-tested in-game.
  **Don't reintroduce `game.clock` for anything run-scoped** — it is per-cycle in all but name.
- **"Saint doesn't need the inert-until-cycle-1 gimmick anymore — default to 0, but keep the
  functionality, since it works."** **Resolved.** `NoHoldGimmick.cs`'s generic "inert until cycle
  N" setting already defaults to 0 for every character including Saint (confirmed in
  `CHARACTER_DESIGN_STATUS.md` and `NoHoldSettings`) — no nonzero default was ever specifically
  given to Saint. This also resolves this file's own long-standing "ask the user about this" note
  from before the reorganization.
- **"No Yeeks and No Squidcadas are now superseded by No Hold."** An observation, not yet acted on
  — `NoHoldGimmick.cs`'s Yeeks/Squidcadas categories do cover the same ground as the standalone
  `NoYeeksGimmick`/`NoCicadasGimmick`. Worth considering removing the two standalone gimmicks (and
  their `GimmickRegistry`/`GimmickDefaults` entries) in favor of `NoHold` alone, but **not yet
  done** — ask before removing, since some character's existing default assignment may rely on the
  standalone ID specifically.
- **"Chains shouldn't have visuals coming from creature dens — only from slugcat-enterable pipes
  and shortcuts."** **Resolved in current code.** `ChainsGimmick.cs`'s `ChainState.PipeShortcuts`
  (used for the visual chain anchors) already excludes `CreatureHole` and only includes
  `RoomExit`/`RegionTransportation` — per that field's own header comment, fixed exactly in
  response to this report. Not yet re-confirmed in-game since the fix, same as everything else in
  Chains beyond what's listed as confirmed above.
- **Rivulet's shelter-visit requirement ("Rivulet shelter permanent failure")** — flagged by the
  user as an important issue to eventually fix, but explicitly deferred (see the note at the very
  top of this file). `VisitShelterRequirement` (`Requirements.cs`) is the likely area — its own doc
  comment flags an unverified assumption (whether `ANCIENTSHELTER`/`SU_S05` should really count as
  "visitable") as the most probable source, but this hasn't been investigated yet. **Do not start
  on this unprompted.**

**Known gaps, not bugs:**
- ~~`scripts/build-deploy-run.sh` doesn't deploy the scene art under `src/Primal/scenes/`.~~
  **Fixed 2026-11-14** — the script now copies `scenes/` into the install alongside the DLL. See
  the "Primal Spearmaster portrait scene" section above (which also records the stale-repo-art
  landmine that gap had been quietly hiding).
- Rivulet now has both of her originally-designed gimmicks (Rain Timer + Precycle Timer) and
  requirements (Visit Shelter + Ending) defaulted — see the new entry above. No gimmick/requirement
  has been designed yet for Survivor beyond the "all 50 community challenges" requirement intent
  (see the bullet below — not yet wired up either). Watcher, Monk, and Hunter have only what
  `CHARACTER_DESIGN_STATUS.md` already covers (Monk/Hunter: Threat Panic / Ending; Watcher:
  nothing) — Remix checkboxes exist for every character regardless, just no further content
  assigned by default for these three.
- TimeLimit has no game-over presentation yet (just an instant kill) — deliberately deferred by the
  user ("later on we can implement some sort of game over screen"); don't build it unprompted.
- Several `Requirement`s in the 50-challenge community list haven't been default-assigned to
  Survivor (or any character) — each exists and is individually assignable via Remix, but there's
  no "give Survivor all 50" default yet; not yet requested.

## Branch hygiene -- main is the single source as of 2026-12-01, but verify it still is

Burned on 2026-11-30. This repo keeps real, finished work on long-lived branches under
`.claude/worktrees/`, not on main. A session merged `worktree-primal-spearmaster-scene` (the one it
happened to be looking at), shipped, and the user reported missing features -- the Rivulet shelter
counter among them. Four branches were unmerged at that point, and one of them,
`worktree-rain-timer-hud`, was an **integration branch**: 29 commits that had already merged the
other three into itself. Merging that single branch brought everything in.

**Before starting work, and before any merge:**

    git fetch origin --prune
    git branch -a
    for b in $(git branch --format='%(refname:short)' | grep -v '^main$'); do         echo "$b: $(git log --oneline main..$b | wc -l) not in main"; done

Anything with a non-zero count is unshipped work. Check whether one of them already merges the
others before merging them one at a time. Note also that `origin/main` can be *behind* local main
(it was by 8 commits here, and by 40 on 2026-12-01), so "pull" is not the operation -- the
branches are local.

**Resolved 2026-12-01.** Every branch, local and remote, was verified to be a strict ancestor of
main, main was pushed (40 commits), and all of them were then deleted -- the four
`worktree-*` branches plus `origin`'s `claude/*`, `rivulet-shelter-routing` and
`survivor-gimmick`. `git ls-remote --heads origin` now returns exactly one ref, `main`, and no
worktrees remain. Three dangling commits found at the same time were dropped stashes whose
content was already in main (two older `AI_CONTEXT.md` copies and one holding only
`bin/Debug` binaries) -- nothing was lost. So the survey above should come back empty today;
run it anyway, because the trap is cheap to re-create and expensive to miss.

The same trap in asset form: an art fix applied by hand to the game install is invisible to the
repo, and a repo asset can be stale while the deployed one is correct. Check both.

## Build & deploy workflow

```
cd src/Primal
dotnet build
```

Builds clean (net48) against `lib/*.dll` in ~1-2 seconds; 0 errors is the normal, expected outcome
on this machine. Output: `bin/Debug/Primal.dll`(+`.pdb`) — the project's own `CopyToModFolder`
target also mirrors the DLL into `mod/plugins/Primal.dll` automatically after every build.

**A successful build does NOT deploy to the actual game.** The installed copy BepInEx loads is a
separate file:
```
...\Rain World\RainWorld_Data\StreamingAssets\mods\Primal\plugins\Primal.dll
```
Either run `./scripts/build-deploy-run.sh` (build + copy `modinfo.json`+`Primal.dll`+`scenes/` +
launch, in one step — override `PRIMAL_SRC_DIR`/`RAINWORLD_GAME_DIR`/`RAINWORLD_MOD_DEST` env vars if
those paths ever drift), or copy `mod/plugins/Primal.dll`(+ the `bin/Debug/Primal.pdb` for
symbol-matched stack traces) to that path by hand.

## Packaging a release

The release artifact is a zip whose single top-level folder is `Primal/`, laid out exactly the way
`scripts/build-deploy-run.sh` installs it -- a player unzips it straight into
`RainWorld_Data/StreamingAssets/mods/`. Contents, and nothing else:

```
Primal/modinfo.json
Primal/plugins/Primal.dll
Primal/plugins/Primal.pdb      (ships deliberately: symbol-matched stack traces in exceptionLog.txt)
Primal/scenes/primal artificer/...    (11 png + positions.txt + positions_ims.txt)
Primal/scenes/primal rivulet/...      (13 png + positions.txt + positions_ims.txt)
Primal/scenes/primal spearmaster/...  (10 png + positions.txt + positions_ims.txt)
```

**The version lives in TWO places and they must agree** -- `src/Primal/Plugin.cs`'s
`PluginInfo.Version` (what BepInEx registers and what the "loaded" log line prints) and
`src/Primal/mod/modinfo.json`'s `"version"` (what the in-game mod list shows). Bump both, then
REBUILD before packaging, or the shipped DLL still carries the old version.

**Both `positions.txt` and `positions_ims.txt` ship** -- they are not scratch files; the scene
loader needs them to place each art layer. Easy to mistake for build leftovers when filtering a
scenes folder down to "just the images".

**Watch for strays in `plugins/`.** The 2026-11-17 release zip shipped a
`Primal.dll.spearmaster-backup` left behind by an earlier session, and a copy of it is still in the
local install. Build the zip from a clean staging tree copied file-by-file from the manifest above,
never by zipping the live install folder.

Verify before shipping: archive integrity, `modinfo.json`'s version, that the zipped DLL hashes
equal to `bin/Debug/Primal.dll`, that no name contains "backup"/".kra", and that the file list
matches a known-good install (the only expected difference being strays the install still has).
`dist/` is gitignored -- the zip is reproducible from source, so it is not committed.

**The DLL is locked while Rain World is running** — `cp`/`Copy-Item` fails with "a file with a
user-mapped section open". Close the game before deploying.

**If diagnosing a "silently doesn't work" report, in order:**
1. `BepInEx\LogOutput.log` — does the mod show a "loaded" line? Any `LogError`? Any `[GimmickName]`
   log lines showing the actual values/flow (several gimmicks, notably Chains, log fairly verbosely
   — grep for the gimmick's own tag).
2. `exceptionLog.txt`/`consoleLog.txt` at the game root — per-tick exceptions the game's own update
   loop swallows without crashing, invisible to BepInEx's log (see Gotcha #1).
3. `AppData\LocalLow\Videocult\Rain World\ModConfigs\rokas.primal.txt` — the live, actual bound
   value for any setting, which may not match what the source code's own default says (see
   **Gotcha #9**) — check this directly rather than assuming the code's default is what's live.
4. Only then, re-read the mod's own code looking for a logic bug. Every major "invisible" bug found
   in this project so far (Gotchas #1, #2, #7, #9) was found by checking real evidence first, not
   by code review.

## About this reorganization (2026-11-02)

This file used to be ~8,050 lines, almost entirely a chronological day-by-day development diary —
every gimmick/feature's full reverse-engineering trace, every failed attempt and fix-round,
reproduced here a second (often third) time on top of the same material already living in each
`.cs` file's own header comment and, for the 50-challenge system, `COMMUNITY_CHALLENGES.md`. Cross-
checked a representative sample of that duplication directly (Chains, character names, Slugpup,
NoYeeks/NoCicadas/NoMauling, NoPassages, Misery, TimeLimit/NoSpears) and confirmed each `.cs` file's
own header comment already carries the detailed trace this document was repeating.

**What changed:** rewrote the whole file around five things worth keeping centrally — the
architecture overview, the Gotchas (verified against the code, lightly trimmed of obsolete
cloud-container/file-bridge procedural detail that no longer applies, lessons kept intact), History
(the two discarded SlugBase designs + the rename + the move off the cloud container), a single
accurate Current status section built from actually-checkable evidence (what's genuinely confirmed
in-game vs. merely compiles, cross-referenced against the live BepInEx log and the actual
`rokas.primal.txt` config file where possible) and the seven items from the "human written issues"
list that used to sit as an unintegrated appendix at the very end — and an accurate Build & deploy
workflow for the real environment this now runs in (the old one still claimed "there is no git repo
here" and described a cloud-container file-transfer-bridge workflow that stopped being true
2026-09-15). Removed the "Container environment notes" section entirely — every claim in it (no
`dotnet`, no decompiler, proxy-blocked NuGet/package installs) describes a setup this project
hasn't run in since 2026-09-15 and isn't expected to run in again.

**What this did NOT do:** verify every historical implementation claim against a fresh
disassembly (e.g. re-confirming every vanilla IL trace in `Requirements.cs`'s ~56 requirement
classes). That would mean re-doing the original research from scratch, not a documentation
cleanup — the claims are left as originally recorded, on the strength of how thoroughly
cross-referenced they already were against real metadata/IL and other installed mods at the time.
What WAS verified directly: the file/class/gimmick/requirement counts and names in "Current
architecture" (against `GimmickRegistry.All`, `RequirementRegistry.All`, and the actual file
listing), that `dotnet build` succeeds cleanly on this machine right now, that the old "no toolchain"
container caveat is genuinely obsolete, and each "known issue from testing" claim against the
current state of the relevant file.

**Where the old detail went:** nowhere special — it's in this file's own git history if a future
session needs the exact day-by-day account of how a specific already-working mechanism was
originally found (e.g. the precise vertical-slide-transition disassembly trace, or the full
50-challenge-by-50-challenge construction order). It is very unlikely to be needed: every mechanism
that history described is either already captured in its own `.cs` file's header comment, or
superseded by a later round also described there.
