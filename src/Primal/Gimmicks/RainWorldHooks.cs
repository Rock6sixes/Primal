using System;
using HarmonyLib;
using Menu.Remix.MixedUI;

namespace Primal.Gimmicks
{
    /// <summary>
    /// Runs the mod's own setup that has to wait until the game itself is further along than
    /// BepInEx's plugin-load stage (Plugin.OnEnable) allows:
    ///
    ///  - GimmickDefaults.Apply() and RequirementDefaults.Apply() (added 2026-09-18, same reasoning
    ///    and same ordering requirement as GimmickDefaults.Apply() -- see that class's own doc
    ///    comment), which read MoreSlugcatsEnums.SlugcatStatsName.Gourmand/Spear
    ///    (and, via PrimalOptions below, WatcherEnums.SlugcatStatsName.Watcher) directly.
    ///    Those aren't plain compiled-in constants -- they're ExtEnum values the game registers
    ///    itself (RegisterValues()) during its own startup, and calling Plugin.OnEnable's timing
    ///    (BepInEx's Chainloader stage, well before the game has created so much as a RainWorld
    ///    instance) is too early: the fields read back null there, and dereferencing .value on a
    ///    null SlugcatStats.Name throws -- silently, from BepInEx's point of view, since an
    ///    uncaught exception this early in Plugin.OnEnable used to abort that whole method before
    ///    it ever reached _harmony.PatchAll(), which looked exactly like the mod doing nothing at
    ///    all (BepInEx's own log showed "Loading [Primal]" and then nothing further -- no
    ///    error, no "loaded" line, and every single Harmony patch in the mod silently missing,
    ///    including the PRIMAL SLOT button and every gimmick).
    ///
    ///  - Registering this mod's Remix config screen (PrimalOptions).
    ///    MachineConnector.SetRegisteredOI only succeeds once the game has already
    ///    auto-registered a placeholder OptionInterface for every installed mod ID
    ///    (MachineConnector._RefreshOIs, keyed off ModManager.InstalledMods) -- calling it any
    ///    earlier silently fails and returns false.
    ///
    ///  - Immediately calling EnsureConfigBound() on that same instance -- see its own doc comment
    ///    on PrimalOptions for the full trace, but in short: without this, every
    ///    (character, gimmick) assignment silently reverted to its hardcoded default on every game
    ///    launch, because the real game's own automatic config-load pass
    ///    (RainWorld.PostModsInit -> MachineConnector._LoadAllConfigs()) skips any OptionInterface
    ///    that hasn't had config.Bind() called for it yet -- which, before this fix, only ever
    ///    happened once the player opened this mod's Remix page. Calling it here, in OnModsInit
    ///    (guaranteed to run before PostModsInit), makes the automatic load pass actually find and
    ///    load this mod's saved assignments, with no dependency on the player ever opening Remix.
    ///
    /// RainWorld.OnModsInit is the standard, documented point after all of the above has already
    /// happened -- SlugBase-adjacent mods (e.g. Pupify) register their own options screens from
    /// the exact same hook.
    /// </summary>
    [HarmonyPatch(typeof(RainWorld), nameof(RainWorld.OnModsInit))]
    internal static class RainWorldHooks
    {
        private static void Postfix(RainWorld __instance)
        {
            try
            {
                GimmickDefaults.Apply();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"GimmickDefaults.Apply() threw -- default gimmick assignments may be missing (still fully assignable by hand in Remix): {ex}");
            }

            try
            {
                // Same reasoning as GimmickDefaults.Apply() just above -- must run before
                // EnsureConfigBound() below, which reads these as each Configurable's bound
                // default, same ordering requirement GimmickDefaults.Apply() already has.
                RequirementDefaults.Apply();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"RequirementDefaults.Apply() threw -- default requirement assignments may be missing (still fully assignable by hand in Remix): {ex}");
            }

            var options = new PrimalOptions();
            MachineConnector.SetRegisteredOI(Primal.PluginInfo.GUID, options);

            try
            {
                // Fixes a real persistence bug -- see EnsureConfigBound()'s own doc comment for
                // the full trace. Must run after GimmickDefaults.Apply() above (it reads those
                // defaults as each Configurable's bound default) and after SetRegisteredOI (not
                // load-bearing for this call itself, but keeps the two related setup steps in
                // their natural order).
                options.EnsureConfigBound();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"PrimalOptions.EnsureConfigBound() threw -- gimmick assignments may not persist across game restarts this session (still fully assignable by hand in Remix): {ex}");
            }

            try
            {
                // Plain C# event subscriptions, not Harmony patches -- PatchAll (Plugin.cs) has no
                // reason to ever touch these types, so unlike an ordinary [HarmonyPatch] class they
                // need an explicit call site somewhere that's guaranteed to run once at mod setup.
                // See SurvivorRegionMarkers.Init()'s own doc comment.
                SurvivorRegionMarkers.Init();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"SurvivorRegionMarkers.Init() threw -- Survivor community-challenge tracking may be incomplete this session: {ex}");
            }

            try
            {
                // Same reasoning as SurvivorRegionMarkers.Init() just above -- each Requirement
                // subscribes to SurvivorEvents/mechanism callbacks from its own Register(), a plain
                // method call PatchAll has no way to discover on its own.
                RequirementRegistry.RegisterAll();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"RequirementRegistry.RegisterAll() threw -- one or more requirements may not be active this session: {ex}");
            }

            try
            {
                // Same reasoning again -- records each successful sleep via
                // SurvivorEvents.OnSuccessfulHibernation, a plain event subscription.
                PermanentShelterFailureGimmick.Register();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"PermanentShelterFailureGimmick.Register() threw -- used shelters may not stay broken this session: {ex}");
            }

            try
            {
                // Same reasoning again -- a plain event subscription (RequirementCompletion.OnSatisfied),
                // not a Harmony patch, needs its own explicit one-shot call site.
                CommunityChallengesNotifications.Init();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"CommunityChallengesNotifications.Init() threw -- the live challenge-complete popup may not fire this session: {ex}");
            }

            try
            {
                // Same reasoning again -- another plain RequirementCompletion.OnSatisfied
                // subscription, needed so the Primal-mode character-select portrait override
                // (PrimalPortraitOverride.cs) has an up-to-date "has this character completed
                // everything assigned to it" marker to read at menu time.
                RequirementCompletionSummary.Init();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"RequirementCompletionSummary.Init() threw -- the Primal-mode character-select portrait override may not reflect real completion state this session: {ex}");
            }

            try
            {
                // Same reasoning again -- another plain RequirementCompletion.OnSatisfied
                // subscription, this one driving the "Inv has become King" banner and its
                // karma thump (InvKingAnnouncement.cs).
                InvKingAnnouncement.Init();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"InvKingAnnouncement.Init() threw -- the King completion banner and sound may not fire this session: {ex}");
            }
        }
    }
}
