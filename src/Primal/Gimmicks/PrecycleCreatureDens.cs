using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Primal.Gimmicks
{
    /// <summary>
    /// Second half of the 2026-11-21 "creatures vanish during Rivulet's precycle" fix, added after
    /// the first half shipped and the user reported creatures still missing (live play: UW_D06's
    /// two grapple worms -- `(X-Red,Artificer,Spear,Inv)UW_D06 : 3-Tube-2` in
    /// `mergedmods/world/uw/world_uw.txt`, so Rivulet should get two TubeWorms out of den 3 --
    /// never showed up during the precycle).
    ///
    /// **Why the first half wasn't enough.** `RainTimerPrecycleCreatureHook` (RainTimerGimmick.cs)
    /// raises the value `RainCycle.TimeUntilRain` REPORTS during a precycle, because every vanilla
    /// "rain is coming, go home" threshold reads that getter. But keeping a creature in its den is
    /// a one-way latch, and the latch is thrown by the callers of
    /// `AbstractCreature.WantToStayInDenUntilEndOfCycle`, not by the getter:
    ///
    /// - `AbstractCreature.InDenUpdate` (`reference/GameSource/AbstractCreature.cs:346-356`) is the
    ///   only thing that ever lets a den-spawned creature out. Its first line is
    ///   `if (!(remainInDenCounter > -1 && ...)) return;` and its second is
    ///   `if (WantToStayInDenUntilEndOfCycle()) { remainInDenCounter = -1; }`. So the first tick on
    ///   which that method answers "yes" sets the counter to -1, and from then on the method
    ///   returns at its own first line forever: that creature is in its den for the rest of the
    ///   cycle no matter what `TimeUntilRain` says afterwards. Den spawns start at
    ///   `Random.Range(100, 1000)` (`AbstractCreature.cs:300`), a few seconds, so that first answer
    ///   lands almost immediately after a world load.
    /// - `WantToStayInDenUntilEndOfCycle` itself (`AbstractCreature.cs:1023-1078`) reads
    ///   `world.rainCycle.TimeUntilRain` (`&lt; 60 * 40` in story) before it ever reaches vanilla's
    ///   own precycle-aware branch -- the branch that, during a real precycle
    ///   (`PrecycleModule &amp;&amp; maxPreTimer &gt; 0`), deliberately ignores the abstract AI's
    ///   opinion and returns injury-only. That is vanilla stating outright that creatures belong
    ///   OUTSIDE during a precycle; with Rain Timer at 0% the earlier `TimeUntilRain` line just
    ///   never let it get there.
    ///
    /// So this file patches the two latch points directly instead of the number they read:
    ///
    /// 1. `PrecycleDensWantToStayHook` turns a "yes, stay in" into "no" while a Primal precycle is
    ///    running -- keeping vanilla's own two exceptions (dead, or hurt below the 0.6 health line
    ///    it uses itself) and leaving `preCycle`-tagged spawns alone, since those are vanilla's own
    ///    precycle creatures and they already behave.
    /// 2. `PrecycleDensLatchHook` releases a latch that was already thrown, so creatures come out
    ///    in the cycle running right now rather than only in cycles started after this build.
    ///
    /// Known, accepted edge case: `GhostCreatureSedater` (`:61`) parks creatures in the dens of an
    /// Echo's own room by setting the same -1, and restores them to 0 itself (`:129`). Releasing
    /// that latch during a precycle lets those creatures out early in that one room. It only
    /// happens on the Primal slot, for a character with Rain Timer, inside a precycle, in an Echo
    /// room -- not worth a second mechanism to special-case.
    ///
    /// `Verbose` leaves diagnostics in: the gate line prints the whole cycle state plus how many
    /// times the getter Postfix has actually run (so "the getter patch never fires" and "the getter
    /// patch fires but the latch was already thrown" are distinguishable in the log), and the
    /// report hook prints the player's room's den contents once a second during a precycle. Flip it
    /// to false once this is confirmed in-game.
    /// </summary>
    internal static class PrecycleDens
    {
        /// <summary>Not a const: as a const the compiler folds every `if (!Verbose)` away and
        /// warns about the unreachable return. Flip to false to silence the diagnostics.</summary>
        internal static bool Verbose = true;

        private static RainCycle _gateCycle;
        private static bool _gateActive;

        /// <summary>True while a precycle is running on the Primal slot for a character that has
        /// Rain Timer assigned -- the only situation that produces the 0%-cycle-length conflict
        /// this file exists for. Cached per RainCycle instance, like the getter hook's own gate,
        /// because this is called from creature hot paths.</summary>
        internal static bool ActiveFor(RainCycle cycle)
        {
            if (cycle == null || cycle.preTimer <= 0)
            {
                return false;
            }
            if (!ReferenceEquals(cycle, _gateCycle))
            {
                _gateCycle = cycle;
                _gateActive = Evaluate(cycle);
                if (Verbose)
                {
                    Plugin.Log?.LogInfo($"[PrecycleDens] new RainCycle: active={_gateActive}, preTimer={cycle.preTimer}, maxPreTimer={cycle.maxPreTimer}, cycleLength={cycle.cycleLength}, timer={cycle.timer}, TimeUntilRain={cycle.TimeUntilRain} (unpatched this would be {cycle.cycleLength - cycle.timer}), PrecycleModule={ModManager.PrecycleModule}, getter postfix calls so far={RainTimerPrecycleCreatureHook.Calls} (raised {RainTimerPrecycleCreatureHook.Raised})");
                }
            }
            return _gateActive;
        }

        private static bool Evaluate(RainCycle cycle)
        {
            try
            {
                RainWorldGame game = cycle.world?.game;
                return game != null
                    && game.IsStorySession
                    && PrimalSlot.IsActive(game.rainWorld)
                    && GimmickAssignments.IsEnabled(game.StoryCharacter?.value, RainTimerGimmick.ID);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Vanilla's own reasons a creature stays in its den whatever the cycle says, plus
        /// `preCycle` spawns, which are vanilla's precycle-only creatures and not ours to move.</summary>
        internal static bool StaysPutAnyway(AbstractCreature creature)
        {
            if (creature == null || creature.state == null || !creature.state.alive)
            {
                return true;
            }
            if (creature.state is HealthState health && health.health < 0.6f)
            {
                return true;
            }
            if (creature.preCycle)
            {
                return true;
            }
            return creature.creatureTemplate != null && creature.creatureTemplate.doesNotUseDens;
        }

        private static readonly Dictionary<string, int> _lastLogFrame = new Dictionary<string, int>();

        /// <summary>Keeps the diagnostics to one line per key per `everyFrames`.</summary>
        internal static bool Throttle(string key, int everyFrames)
        {
            int frame = Time.frameCount;
            if (_lastLogFrame.TryGetValue(key, out int last) && frame - last < everyFrames)
            {
                return false;
            }
            _lastLogFrame[key] = frame;
            return true;
        }
    }

    /// <summary>Latch point 1: stop vanilla deciding a creature stays in its den for the rest of
    /// the cycle while a Primal precycle is running. See PrecycleDens.</summary>
    [HarmonyPatch(typeof(AbstractCreature), nameof(AbstractCreature.WantToStayInDenUntilEndOfCycle))]
    internal static class PrecycleDensWantToStayHook
    {
        private static void Postfix(AbstractCreature __instance, ref bool __result)
        {
            if (!__result)
            {
                return;
            }
            if (!PrecycleDens.ActiveFor(__instance.world?.rainCycle) || PrecycleDens.StaysPutAnyway(__instance))
            {
                return;
            }
            __result = false;
            if (PrecycleDens.Verbose)
            {
                string type = __instance.creatureTemplate?.type.ToString() ?? "?";
                if (PrecycleDens.Throttle("stay:" + type, 200))
                {
                    RainCycle cycle = __instance.world.rainCycle;
                    Plugin.Log?.LogInfo($"[PrecycleDens] {type} wanted to stay in its den -> released (preTimer={cycle.preTimer}, TimeUntilRain={cycle.TimeUntilRain}, counter={__instance.remainInDenCounter}, room={__instance.Room?.name})");
                }
            }
        }
    }

    /// <summary>Latch point 2: release a `remainInDenCounter = -1` that was already thrown, so the
    /// running cycle recovers instead of only later ones. See PrecycleDens.</summary>
    [HarmonyPatch(typeof(AbstractCreature), nameof(AbstractCreature.InDenUpdate))]
    internal static class PrecycleDensLatchHook
    {
        private static void Prefix(AbstractCreature __instance)
        {
            if (__instance.remainInDenCounter > -1)
            {
                return;
            }
            if (!PrecycleDens.ActiveFor(__instance.world?.rainCycle) || PrecycleDens.StaysPutAnyway(__instance))
            {
                return;
            }
            __instance.remainInDenCounter = UnityEngine.Random.Range(40, 400);
            if (PrecycleDens.Verbose)
            {
                string type = __instance.creatureTemplate?.type.ToString() ?? "?";
                if (PrecycleDens.Throttle("latch:" + type, 200))
                {
                    Plugin.Log?.LogInfo($"[PrecycleDens] {type} was latched in its den for the cycle -> counter reset to {__instance.remainInDenCounter} (room={__instance.Room?.name}, preTimer={__instance.world.rainCycle.preTimer})");
                }
            }
        }
    }

    /// <summary>Diagnostics only: once a second during a Primal precycle, print what is in the
    /// player's own room and its dens. This is what tells us whether UW_D06's two grapple worms
    /// exist at all, and if so what their den counter is doing.</summary>
    [HarmonyPatch(typeof(RainWorldGame), nameof(RainWorldGame.Update))]
    internal static class PrecycleDensReportHook
    {
        private static void Postfix(RainWorldGame __instance)
        {
            if (!PrecycleDens.Verbose)
            {
                return;
            }
            try
            {
                World world = __instance.world;
                RainCycle cycle = world?.rainCycle;
                if (!PrecycleDens.ActiveFor(cycle) || !PrecycleDens.Throttle("report", 40))
                {
                    return;
                }
                AbstractCreature player = __instance.Players != null && __instance.Players.Count > 0 ? __instance.Players[0] : null;
                AbstractRoom room = player?.Room;
                if (room == null)
                {
                    return;
                }

                var inDens = new List<string>();
                if (room.entitiesInDens != null)
                {
                    foreach (AbstractWorldEntity entity in room.entitiesInDens)
                    {
                        if (entity is AbstractCreature creature)
                        {
                            inDens.Add($"{creature.creatureTemplate?.type} (node {creature.pos.abstractNode}, counter {creature.remainInDenCounter}, alive {creature.state?.alive}, preCycle {creature.preCycle}, night {creature.nightCreature})");
                        }
                    }
                }

                var inRoom = new List<string>();
                if (room.creatures != null)
                {
                    foreach (AbstractCreature creature in room.creatures)
                    {
                        if (creature?.creatureTemplate == null || creature.creatureTemplate.type == CreatureTemplate.Type.Slugcat)
                        {
                            continue;
                        }
                        inRoom.Add($"{creature.creatureTemplate.type} (realized {creature.realizedCreature != null}, inDen {creature.InDen}, counter {creature.remainInDenCounter})");
                    }
                }

                Plugin.Log?.LogInfo($"[PrecycleDens] {room.name}: preTimer={cycle.preTimer}, TimeUntilRain={cycle.TimeUntilRain}, getter calls={RainTimerPrecycleCreatureHook.Calls}/raised={RainTimerPrecycleCreatureHook.Raised} | in dens: {(inDens.Count > 0 ? string.Join("; ", inDens.ToArray()) : "none")} | in room: {(inRoom.Count > 0 ? string.Join("; ", inRoom.ToArray()) : "none")}");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[PrecycleDens] report failed: {ex}");
            }
        }
    }
}
