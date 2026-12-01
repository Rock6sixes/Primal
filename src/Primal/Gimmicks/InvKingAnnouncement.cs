using System;
using HarmonyLib;
using RWCustom;
using UnityEngine;

namespace Primal.Gimmicks
{
    /// <summary>
    /// The on-screen confirmation for InvHighestPointRequirement ("King"), added 2026-12-01 by
    /// explicit request: when Inv completes it, play the karma-increase thump and fade
    /// "Inv has become King" in at the bottom of the screen for ten seconds.
    ///
    /// **Why this needed building at all.** Until now a Requirement completing was silent unless
    /// it happened to be one of the fifty curated Community Challenges:
    /// CommunityChallengesNotifications is the only subscriber that shows anything live, and it
    /// filters on `CommunityChallengesRoster.Contains(requirementID)` first, so every
    /// character-specific requirement (King, Food Quest, Sleep In Every Shelter, ...) completed
    /// with no feedback whatsoever. The only observable effect was the character-select portrait
    /// flipping later, via RequirementCompletionSummary. This class is the same shape as
    /// CommunityChallengesNotifications -- a plain RequirementCompletion.OnSatisfied consumer --
    /// just for one specific requirement ID instead of a roster.
    ///
    /// Deliberately scoped to King alone rather than made generic over "any non-challenge
    /// requirement": the text is a specific sentence about a specific character, and the other
    /// requirements have no agreed wording yet. See this file's own OnSatisfied handler for the
    /// one line that would need to change to generalize it.
    ///
    /// Firing exactly once is RequirementCompletion's own guarantee, not something this class
    /// re-implements: Report()/ReportForSave() both route through RecordCompletion, which is
    /// idempotent and raises OnSatisfied only the first time ever on a given save (see
    /// Requirement.cs). So the announcement cannot replay on later ticks, later cycles, or a
    /// later re-entry into the room.
    /// </summary>
    internal static class InvKingAnnouncement
    {
        /// <summary>Set by the OnSatisfied handler, consumed by the next InvKingHud.Update. A
        /// plain static rather than a direct call into the HudPart because the event fires from
        /// the requirement's own detection tick, which has no reference to the HUD -- and the
        /// HudPart is rebuilt on every room change, so holding an instance here would go stale.
        /// Worst case (no HUD exists at that instant, e.g. a cutscene) the flag simply stays set
        /// and the announcement plays on the next HUD that asks, which is the desired behaviour
        /// for a once-ever event.</summary>
        internal static bool Pending;

        private static bool _initialized;

        /// <summary>Idempotent, matching this mod's other one-shot Init() methods (see
        /// RainWorldHooks.Postfix, which calls this alongside CommunityChallengesNotifications
        /// and RequirementCompletionSummary).</summary>
        internal static void Init()
        {
            if (_initialized)
            {
                return;
            }
            _initialized = true;
            RequirementCompletion.OnSatisfied += OnRequirementSatisfied;
        }

        private static void OnRequirementSatisfied(Player player, string characterID, string requirementID, bool isLive, DeathPersistentSaveData saveData)
        {
            // isLive gates this the same way it gates Community Challenges' own popup: a
            // completion only confirmable at cycle-end (ReportForSave, null Player) has no
            // screen to announce itself on. King is always detected live, but the guard keeps
            // this correct if that ever changes.
            if (!isLive || requirementID != InvHighestPointRequirement.RequirementID)
            {
                return;
            }

            Pending = true;
        }
    }

    /// <summary>
    /// The announcement itself: a bottom-of-screen label that fades in over one second, holds for
    /// ten, then fades out over one, and plays SoundID.HUD_Karma_Reinforce_Bump as it starts.
    ///
    /// That sound is specifically the "thump" of a karma increase and nothing else -- vanilla's
    /// own karma-reinforce animation layers four cues (HUD/KarmaMeter.cs plays
    /// HUD_Karma_Reinforce_Flicker, _Small_Circle and _Contract alongside it); only _Bump is the
    /// percussive hit, so only that one is played here.
    ///
    /// Modelled on ShelterCounterHud in ShelterCounter.cs -- same FLabel-in-fContainers[1]
    /// construction, same `_lastAlpha`/`_alpha` pair lerped by `timeStacker` in Draw so the fade
    /// is smooth at render rate rather than stepping at the 40/s tick rate, and the same
    /// SafeScreenOffset handling. The difference is that this one is a one-shot timeline rather
    /// than a condition-tracking fade, so it runs off a tick counter instead of a live predicate.
    /// </summary>
    internal sealed class InvKingHud : HUD.HudPart
    {
        private const string Message = "Inv has become King";

        // 40 ticks = 1 real second (RainWorldGame's fixed simulation rate; see
        // TimeLimitGimmick.TicksPerSecond for the same constant and why it never exceeds 40).
        private const int FadeInTicks = 40;    // 1 s fade in, per request
        private const int HoldTicks = 400;     // 10 s hold, per request
        private const int FadeOutTicks = 40;   // fade out duration wasn't specified -- mirrors the fade in

        private const int FadeOutStart = FadeInTicks + HoldTicks;
        private const int TotalTicks = FadeOutStart + FadeOutTicks;

        /// <summary>Distance from the bottom edge. Clears the bottom-centre strip vanilla uses
        /// for its own text prompts (HUD.TextPrompt sits at `y = 50f + ...`), so a prompt landing
        /// in the same moment doesn't overprint this.</summary>
        private const float BottomInset = 90f;

        private readonly FLabel _label;
        private int _ticks = -1;
        private float _alpha;
        private float _lastAlpha;

        public InvKingHud(HUD.HUD hud) : base(hud)
        {
            _label = new FLabel(Custom.GetDisplayFont(), Message)
            {
                alpha = 0f,
                color = Menu.Menu.MenuRGB(Menu.Menu.MenuColors.White),
                alignment = FLabelAlignment.Center,
            };
            hud.fContainers[1].AddChild(_label);
        }

        public override void Update()
        {
            base.Update();
            _lastAlpha = _alpha;

            if (_ticks < 0)
            {
                if (!InvKingAnnouncement.Pending)
                {
                    return;
                }

                // Consume the flag before playing anything, so a second HudPart built in the
                // same frame (split-screen, a camera rebuild) can't double-trigger the sound.
                InvKingAnnouncement.Pending = false;
                _ticks = 0;
                hud.PlaySound(SoundID.HUD_Karma_Reinforce_Bump);
            }

            if (_ticks >= TotalTicks)
            {
                _alpha = 0f;
                return;
            }

            _ticks++;

            if (_ticks <= FadeInTicks)
            {
                _alpha = (float)_ticks / FadeInTicks;
            }
            else if (_ticks <= FadeOutStart)
            {
                _alpha = 1f;
            }
            else
            {
                _alpha = 1f - (float)(_ticks - FadeOutStart) / FadeOutTicks;
            }

            _alpha = Mathf.Clamp01(_alpha);
        }

        public override void Draw(float timeStacker)
        {
            base.Draw(timeStacker);
            _label.x = hud.rainWorld.screenSize.x / 2f + 0.01f;
            _label.y = BottomInset + hud.rainWorld.options.SafeScreenOffset.y + 0.01f;
            _label.alpha = Mathf.Lerp(_lastAlpha, _alpha, timeStacker);
        }

        public override void ClearSprites()
        {
            base.ClearSprites();
            _label.RemoveFromContainer();
        }
    }

    /// <summary>Adds InvKingHud to a single-player story HUD on the Primal slot, mirroring
    /// ShelterCounterHudHook exactly. Not gated on the character being Inv or on the requirement
    /// being assigned: the part is inert until InvKingAnnouncement.Pending is set, and that can
    /// only ever happen for Inv with King enabled, so gating here would only add a way for the
    /// announcement to be missed if the player somehow changed mid-session.</summary>
    [HarmonyPatch(typeof(HUD.HUD), nameof(HUD.HUD.InitSinglePlayerHud))]
    internal static class InvKingHudHook
    {
        private static void Postfix(HUD.HUD __instance)
        {
            if (__instance.owner is Player player
                && player.abstractCreature?.world?.game is RainWorldGame game
                && game.IsStorySession
                && PrimalSlot.IsActive(game.rainWorld))
            {
                __instance.AddPart(new InvKingHud(__instance));
            }
        }
    }
}
