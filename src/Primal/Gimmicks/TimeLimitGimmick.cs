using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Menu.Remix.MixedUI;
using MoreSlugcats;
using UnityEngine;

namespace Primal.Gimmicks
{
    /// <summary>
    /// The "Time Limit" gimmick: a hard playtime cap. Once the configured clock (see
    /// TimeLimitSettings below -- minutes, and whether that's measured per-cycle or for the whole
    /// run) has elapsed, the character dies outright, that same tick. No warning, no game-over
    /// presentation yet -- per the user's own spec, that's a later step; for now this is just the
    /// kill.
    ///
    /// Two clocks are available:
    ///  - "per run": total campaign play time. Read from MoreSlugcats' own
    ///    SpeedRunTimer.CampaignTimeTracker when MMF is active (HudTimerSeconds below), which is
    ///    *exactly* the number the toggleable top-of-screen timer shows -- so with Remix's
    ///    "Speedrun timer" (MMF.cfgSpeedrunTimer) enabled, a 60-minute limit fires the moment that
    ///    readout reaches 01:00:00. When MMF is off, and only then, this falls back to vanilla's
    ///    persistent `SaveState.totTime + DeathPersistentSaveData.deathTime` (seconds) plus the
    ///    cycle in progress (RunSeconds below) -- the number the character-select "continue" page
    ///    and the end-of-campaign statistics screen show. The two agree closely but not exactly;
    ///    RunSeconds's own comment lists the two ways they drift, which is why the tracker is
    ///    preferred when it's there.
    ///  - "per cycle": World.rainCycle.timer, an incrementing tick counter for the CURRENT cycle
    ///    only -- it's what vanilla itself compares against cycle length to decide when rain
    ///    starts, and it resets to 0 at the start of every new cycle.
    ///
    /// **Fixed 2026-11-15: "per run" previously did not measure a run.** It read
    /// RainWorldGame.clock, and this comment claimed that field resets "only when a fresh
    /// RainWorldGame is created (a brand new game, or continuing/reloading one) -- NOT between
    /// cycles". The first half is true and the conclusion was false, because *continuing from a
    /// shelter is itself a fresh RainWorldGame*: ProcessManager does `if (ID == ProcessID.Game)
    /// currentMainLoop = new RainWorldGame(this)` unconditionally (ProcessManager.cs:1004), and
    /// KarmaLadderScreen -- the base class of BOTH the sleep and death screens -- continues by
    /// requesting exactly that switch (KarmaLadderScreen.cs:278). `clock` is a plain int field with
    /// no save/restore, so it restarted from 0 every cycle AND after every death, making "per run"
    /// behave almost identically to "per cycle" and contradicting its own UI description. That was
    /// the root cause of the long-standing report that the timer "acted cycle-based" and that
    /// "respawning didn't instantly re-kill, had to wait another minute". `game.clock` is no longer
    /// read by this gimmick at all -- don't reintroduce it for anything run-scoped.
    ///
    /// Tick rate (still relevant for the per-cycle path): RainWorldGame sets framesPerSecond = 40
    /// at the top of every RawUpdate. It can be lowered from there (Adrenaline, VoidMelt,
    /// redsIllness, MMF slow-time, ghostMode) or forced to 10/400 by dev-tools keys, but it is
    /// never raised above 40 in ordinary play -- and a lower rate means fewer ticks per real
    /// second, i.e. the limit takes LONGER in real time, never shorter. So a too-early kill is not
    /// a tick-rate problem; check the character's saved `_TimeLimit_minutes` value first, which is
    /// what actually caused the 2026-11-15 report (it was 1, not the source default of 60 -- see
    /// AI_CONTEXT.md's Gotcha #9).
    ///
    /// Gotcha #1 status for this file: every vanilla member it touches directly was verified
    /// against the REAL shipped assembly -- `RainWorld_Data/Managed/Assembly-CSharp.dll`, read
    /// with `~/.dotnet/tools/ilspycmd.exe -t &lt;Type&gt; &lt;that dll&gt;` on 2026-12-01 -- and every one is
    /// genuinely public, so the plain `.` access below is safe and needs no reflection:
    ///  - per-run: SaveState.totTime, SaveState.deathPersistentSaveData,
    ///    DeathPersistentSaveData.deathTime, StoryGameSession.saveState / .saveStateNumber /
    ///    .playerSessionRecords, PlayerSessionRecord.time, RainWorldGame.GetStorySession,
    ///    ModManager.MMF, and MoreSlugcats.SpeedRunTimer with its nested CampaignTimeTracker,
    ///    .GetCampaignTimeTracker() and .TotalFreeTime.
    ///  - per-cycle and the kill: UpdatableAndDeletable.room (which is where Player.room comes
    ///    from), Room.world, World.rainCycle, RainCycle.timer, and `public virtual Creature.Die()`.
    ///  - reached via GimmickGate: AbstractWorldEntity.world and World.game -- the latter is
    ///    `{ get; private set; }`, so the getter is public and reading it is all this does.
    ///
    /// That supersedes the older justification for the same access, which was circumstantial
    /// rather than direct: Rain Meadow (workshop 3388224007), disassembled with ikdasm, reads
    /// World.rainCycle.timer by plain field access and calls Creature.Die() as a plain virtual
    /// call in several places without incident. Still true -- but "another shipped mod gets away
    /// with it" is weaker evidence than reading accessibility off the real assembly, so prefer the
    /// list above if these ever need re-checking.
    ///
    /// **Do NOT re-check accessibility against `reference/GameSource/` -- that tree is a decompile
    /// of the PUBLICIZED dll, so every member in it reads `public` whether or not it really is.**
    /// The control case is Gotcha #1's own crash field: `PlayerGraphics.player` reads as
    /// `public Player player` in `reference/GameSource/PlayerGraphics.cs` and as
    /// `private Player player` in the real assembly. Use ilspycmd on the install, as above.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.Update), new Type[] { typeof(bool) })]
    internal static class TimeLimitGimmick
    {
        public const string ID = "TimeLimit";

        /// <summary>Ticks per real-world second at RainWorldGame's fixed simulation rate.</summary>
        public const int TicksPerSecond = 40;

        // Guards against calling Die() more than once for the same player -- the relevant clock
        // keeps climbing past the threshold for as long as the character survives whatever Die()
        // itself does, so without this the Postfix below would otherwise invoke Die() again every
        // single tick.
        private static readonly ConditionalWeakTable<Player, object> _alreadyKilled =
            new ConditionalWeakTable<Player, object>();

        // Latched by HudTimerSeconds the first time the MSC campaign timer can't be read, so the
        // per-run path quietly degrades to RunSeconds instead of throwing once per tick forever.
        private static bool _hudTimerUnavailable;

        private static void Postfix(Player __instance)
        {
            Player self = __instance;
            if (!GimmickGate.IsActiveFor(self, ID, out string characterID))
            {
                return;
            }

            // The gate above can resolve its RainWorld through the abstract creature rather than
            // the realized room (see GimmickGate), so don't assume a room exists just because the
            // gate passed -- both tick sources below need one.
            RainWorldGame game = GimmickGate.GameFor(self);
            if (game == null)
            {
                return;
            }

            bool perCycle = TimeLimitSettings.GetPerCycle(characterID);
            int limitSeconds = TimeLimitSettings.GetMinutes(characterID) * 60;

            int elapsedSeconds;
            string clockSource;
            if (perCycle)
            {
                elapsedSeconds = (self.room?.world?.rainCycle?.timer ?? 0) / TicksPerSecond;
                clockSource = "per cycle";
            }
            else
            {
                // Prefer the clock the player can actually see (see HudTimerSeconds); the
                // save-state derivation is only the MMF-absent fallback.
                int? hudSeconds = HudTimerSeconds(game);
                elapsedSeconds = hudSeconds ?? RunSeconds(game);
                clockSource = hudSeconds.HasValue ? "per run, MSC campaign timer" : "per run, save-state fallback";
            }

            if (elapsedSeconds < limitSeconds)
            {
                return;
            }

            if (_alreadyKilled.TryGetValue(self, out _))
            {
                return;
            }
            _alreadyKilled.Add(self, null);

            // Logs the LIVE limit, not just that something happened -- per Gotcha #9, a saved
            // Remix value silently outranks the source default forever, and this line is what
            // makes "it killed me way too early" answerable without guessing.
            Plugin.Log?.LogInfo($"[TimeLimit] {characterID}: limit reached ({elapsedSeconds}/{limitSeconds} s, {clockSource}) -- killing character");
            self.Die();
        }

        /// <summary>Total play time for this save, in seconds -- vanilla's own persistent campaign
        /// clock, i.e. the number the character-select "continue" page and the end-of-campaign
        /// statistics screen both report.
        ///
        /// `SaveState.totTime` accumulates survived cycles and
        /// `DeathPersistentSaveData.deathTime` accumulates died/ghosted ones; StoryGameSession
        /// .AppendTimeOnCycleEnd commits one or the other at every cycle end (seconds =
        /// ticks / 40), and neither is reset to 0 anywhere in the game's own code -- a fresh save
        /// simply starts at 0. That is what makes this a genuine per-RUN measure, unlike
        /// RainWorldGame.clock, which this used to read and which restarts from 0 every cycle (see
        /// the known-bug note in this class's header).
        ///
        /// Those two fields only advance at cycle END, so the cycle in progress is added from
        /// `playerSessionRecords[0].time` -- the same live counter AppendTimeOnCycleEnd is about to
        /// divide by 40 and commit. **It is incremented in `StoryGameSession.TimeTick(float dt)`
        /// (StoryGameSession.cs:283-308), called once per frame from `RainWorldGame.RawUpdate(dt)`
        /// (RainWorldGame.cs:2150) -- NOT in Player.Update, as this comment used to claim.** The
        /// correction matters: TimeTick does `deltaTimer += dt * 40f` on the REAL frame delta, so
        /// this counter advances 40 per real-world second and is immune to `framesPerSecond` being
        /// lowered. The tick-rate caveat in this class's header therefore applies to the per-cycle
        /// path only, never to this one. Without the in-progress cycle the limit could only ever
        /// trigger in the first moments after a cycle began.
        ///
        /// This is the per-run FALLBACK, used only when MMF is absent -- HudTimerSeconds is
        /// preferred. It approximates that tracker closely (both are driven from the same TimeTick
        /// call, off the same `dt`) but is not equal to it, in two ways that both make this one
        /// read LOW, i.e. fire late rather than early:
        ///  - Truncation: AppendTimeOnCycleEnd commits `records[0].time / 40` as whole seconds
        ///    (StoryGameSession.cs:389/395), discarding up to 0.975 s at EVERY cycle end, and the
        ///    division below truncates once more. The tracker keeps milliseconds. Cumulative, so
        ///    over a long campaign this can sit most of a minute behind the on-screen readout.
        ///  - Grabbed time: while `hud.textPrompt.gameOverMode` is up, TimeTick routes the time
        ///    into `playerGrabbedTime` rather than `.time` (StoryGameSession.cs:295-301) while the
        ///    tracker keeps counting, so mid-cycle this reads low by exactly that much. It
        ///    reconverges at cycle end, where `playerGrabbedTime / 40` is folded into deathTime.
        ///
        /// An earlier version of this comment called MSC's SpeedRunTimer merely "seeded FROM these
        /// two fields ... the more robust authority for the same number". Half true, and
        /// misleading: that seeding (SlugcatSelectMenu.cs's LoadOldTimings) happens ONCE and only
        /// while the tracker is still empty -- `if (TotalFreeTime == 0.0 || TotalFixedTime ==
        /// 0.0)`, SlugcatSelectMenu.cs:697. After that the two accumulate independently in
        /// separate files and are never re-synced, so they are not "the same number".
        ///
        /// Returns 0 (never kill) rather than guessing if there is no story save state -- e.g. an
        /// arena session, where GetStorySession is null.</summary>
        private static int RunSeconds(RainWorldGame game)
        {
            StoryGameSession session = game.GetStorySession;
            SaveState saveState = session?.saveState;
            if (saveState == null)
            {
                return 0;
            }

            int seconds = saveState.totTime + (saveState.deathPersistentSaveData?.deathTime ?? 0);

            PlayerSessionRecord[] records = session.playerSessionRecords;
            if (records != null && records.Length > 0 && records[0] != null)
            {
                seconds += records[0].time / TicksPerSecond;
            }

            return seconds;
        }

        /// <summary>Whole seconds on MoreSlugcats' campaign timer -- the exact value the
        /// top-of-screen readout formats -- or null to mean "fall back to RunSeconds".
        ///
        /// `SpeedRunTimer.Update` displays
        /// `GetCampaignTimeTracker(game.GetStorySession.saveStateNumber).TotalFreeTimeSpan`
        /// (SpeedRunTimer.cs:129-132). This reads that same tracker's same TotalFreeTime (which is
        /// in MILLISECONDS) and floors it to seconds, so the two can never disagree by more than
        /// the sub-second the display is already showing.
        ///
        /// Gated on `ModManager.MMF` alone, deliberately NOT on `MMF.cfgSpeedrunTimer`: that
        /// option only controls whether the HUD part is constructed (HUD.cs:342-344), while the
        /// TRACKER is accumulated unconditionally by StoryGameSession.TimeTick
        /// (StoryGameSession.cs:309-312) and RainWorldGame.RawUpdate (RainWorldGame.cs:2151-2156).
        /// So hiding the readout does not change when the character dies -- which is the right
        /// behaviour; a display toggle should not alter a gimmick's rules.
        ///
        /// Preferred over RunSeconds because it is the SAME accumulator the player is watching
        /// rather than a parallel one: no per-cycle truncation and no stall during the
        /// grabbed/game-over window (see RunSeconds for both). The two share the identical outer
        /// gate -- `!GamePaused &amp;&amp; IsStorySession &amp;&amp; !RainWorld.lockGameTimer`, plus MSC's
        /// `!rainWorld.safariMode &amp;&amp; manager.artificerDreamNumber == -1` (RainWorldGame.cs:2148)
        /// -- and both exclude void-sea time (SpeedRunTimer.GetTimerTickIncrement, and
        /// TimeTick's own `!voidSeaMode` branch), so paused, void-sea, safari and
        /// Artificer-dream time counts toward neither clock.
        ///
        /// Worth knowing when the two readings are compared: the tracker lives in the PROGRESSION
        /// file's MISCPROG block (`progression.miscProgressionData.campaignTimers`, keyed by
        /// slugcat name), whereas totTime/deathTime live in the SAVE STATE. Different files,
        /// synced exactly once (see RunSeconds), so switching between the two sources mid-campaign
        /// can shift the deadline slightly. Calling GetCampaignTimeTracker creates the entry if
        /// it's missing, but that is not a new side effect: vanilla's own TimeTick already calls it
        /// unconditionally every frame of every story session.
        ///
        /// The try/catch is for null-dereference, not Gotcha #1 (accessibility is verified -- see
        /// this class's header): GetCampaignTimeTracker walks
        /// `Custom.rainWorld.progression.miscProgressionData` with no null guard of its own
        /// (SpeedRunTimer.cs:174). A failure latches _hudTimerUnavailable and logs once, so a bad
        /// environment degrades to the fallback clock instead of throwing every tick for the rest
        /// of the session.</summary>
        private static int? HudTimerSeconds(RainWorldGame game)
        {
            if (!ModManager.MMF || _hudTimerUnavailable)
            {
                return null;
            }

            StoryGameSession session = game.GetStorySession;
            if (session?.saveStateNumber == null)
            {
                return null;
            }

            try
            {
                SpeedRunTimer.CampaignTimeTracker tracker =
                    SpeedRunTimer.GetCampaignTimeTracker(session.saveStateNumber);
                if (tracker == null)
                {
                    return null;
                }

                return (int)(tracker.TotalFreeTime / 1000.0);
            }
            catch (Exception e)
            {
                _hudTimerUnavailable = true;
                Plugin.Log?.LogWarning($"[TimeLimit] MSC campaign timer unreadable -- using the save-state clock for the rest of this session, so the limit may land up to a few seconds after the on-screen timer: {e}");
                return null;
            }
        }
    }

    /// <summary>Per-character settings for TimeLimitGimmick: how many minutes, and whether that's
    /// measured against the current cycle or the whole run. See GimmickDef.cs for how
    /// BindSettings/BuildSettingsUI plug into PrimalOptions's drill-down menu.</summary>
    internal static class TimeLimitSettings
    {
        private const int DefaultMinutes = 60;
        private const int MinMinutes = 1;
        private const int MaxMinutes = 999;

        private static readonly Dictionary<string, Configurable<int>> _minutes = new Dictionary<string, Configurable<int>>();
        private static readonly Dictionary<string, Configurable<bool>> _perCycle = new Dictionary<string, Configurable<bool>>();

        // Built lazily, once per character, and reused on every later call -- see GimmickDef.cs's
        // BuildSettingsUI doc comment for why (Configurable<T> can only ever be bound to one
        // UIconfig element at a time; building fresh OpUpdown/OpCheckBox instances every time this
        // sub-view opened threw Menu.Remix.MultiuseConfigurableException the second time around).
        private static readonly Dictionary<string, List<UIelement>> _uiCache = new Dictionary<string, List<UIelement>>();

        public static void Bind(OptionInterface owner, string characterID)
        {
            _minutes[characterID] = owner.config.Bind(
                characterID + "_TimeLimit_minutes",
                DefaultMinutes,
                new ConfigurableInfo("Minutes of play before the character dies.", new ConfigAcceptableRange<int>(MinMinutes, MaxMinutes)));

            _perCycle[characterID] = owner.config.Bind(
                characterID + "_TimeLimit_perCycle",
                false,
                new ConfigurableInfo("If checked, the limit resets every cycle instead of counting the whole run."));
        }

        public static int GetMinutes(string characterID)
        {
            return _minutes.TryGetValue(characterID, out Configurable<int> c) ? c.Value : DefaultMinutes;
        }

        public static bool GetPerCycle(string characterID)
        {
            return _perCycle.TryGetValue(characterID, out Configurable<bool> c) && c.Value;
        }

        public static List<UIelement> BuildUI(string characterID, float topY)
        {
            if (_uiCache.TryGetValue(characterID, out List<UIelement> cached))
            {
                return cached;
            }

            var items = new List<UIelement>();
            if (!_minutes.TryGetValue(characterID, out Configurable<int> minutes) ||
                !_perCycle.TryGetValue(characterID, out Configurable<bool> perCycle))
            {
                // Not bound yet -- don't cache an incomplete/empty result, in case Bind() hasn't
                // run for this character yet and a later call could succeed.
                return items;
            }

            items.Add(new OpLabel(20f, topY, "Time limit, in minutes:", false));
            items.Add(new OpUpdown(minutes, new Vector2(220f, topY - 6f), 80f));

            items.Add(new OpCheckBox(perCycle, 20f, topY - 44f));
            items.Add(new OpLabel(56f, topY - 40f, "Measure per cycle instead of per run", false)
            {
                description = "Unchecked (default): the limit counts the whole continuous run. Checked: the limit resets every cycle."
            });

            _uiCache[characterID] = items;
            return items;
        }
    }
}
