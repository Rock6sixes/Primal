using HarmonyLib;
using UnityEngine;

namespace Primal.Gimmicks
{
    /// <summary>
    /// An on-screen button on the character-select screen that switches between a real save slot
    /// and its Primal counterpart -- added 2026-12-01 by explicit request. Until now the only way
    /// to reach the Primal slots was the configurable key (Tab by default, see
    /// PrimalSlotTabSwitchHook.cs), which is invisible: nothing on the screen said the Primal
    /// slots existed or how to get to them.
    ///
    /// The button reads "PRIMAL CHARACTERS" on a normal slot and "NORMAL CHARACTERS" on a Primal
    /// one, so its label always names where it takes you rather than where you are -- the same
    /// convention vanilla's own BACK uses. It is the exact same action as the key, routed through
    /// PrimalSlotSwitcher.TryBeginToggle so the two cannot drift apart (that method was factored
    /// out of the key handler when this was written, rather than copied).
    ///
    /// **Placement: top right** (2026-12-01, explicit request), mirroring vanilla's BACK across
    /// the screen so the two read as a matched pair on the same line.
    ///
    /// BACK is built at a hardcoded `new Vector2(200f, 668f)` size `(110f, 30f)` in
    /// SlugcatSelectMenu's constructor (confirmed against the real assembly), i.e. a 200px margin
    /// from the LEFT edge. This button takes the same 200px margin from the RIGHT edge and the
    /// same y, so on the default 1366-wide canvas its right edge lands at 1166 -- exactly 200
    /// from the right, the mirror of BACK's 200 from the left.
    ///
    /// The x is computed from `options.ScreenSize.x` rather than a hardcoded 986, because a
    /// right-anchored element has to follow the real screen width; this menu's own
    /// custom-colour interface does the same thing for the same reason (it sits at
    /// `1000f - (1366f - ScreenSize.x) / 2f`). BACK can get away with a bare 200 only because
    /// left-anchored constants are width-independent. SafeScreenOffset.x is subtracted as well --
    /// the right edge is where overscan actually bites, and it is what this mod's own
    /// CommunityChallengesButtonHook already does for its right-side button; BACK omitting it is
    /// not a precedent worth copying onto the opposite edge.
    ///
    /// Menu positions are bottom-left. Checked that BACK is the only vanilla element on page 0
    /// anywhere in the y 580-720 band, so nothing is overlapped on either side. The button is
    /// wider than BACK (180 vs 110) because "NORMAL CHARACTERS" does not fit in 110.
    ///
    /// **Why a constructor Postfix and not AddSubObjects.** SlugcatSelectMenu builds its buttons
    /// inline in its constructor and has no AddSubObjects override to hook, unlike
    /// SleepAndDeathScreen. The menu is fully rebuilt on every slot switch (that rebuild is how
    /// the switch works at all -- see PrimalSlotTabSwitchHook.cs), so a constructor hook
    /// re-creates this button with the correct label each time, with no refresh logic needed.
    /// PrimalSlotTabSwitchMenuRebuiltHook already Postfixes this same constructor; a second
    /// Postfix on it is independent and order-insensitive, since neither reads the other's work.
    /// </summary>
    [HarmonyPatch(typeof(Menu.SlugcatSelectMenu), MethodType.Constructor, typeof(ProcessManager))]
    internal static class PrimalSlotSelectButtonHook
    {
        internal const string SignalText = "PRIMAL_SLOT_TOGGLE";

        /// <summary>BACK's own hardcoded y in SlugcatSelectMenu's constructor -- shared so this
        /// button sits on exactly the same line as BACK, at the opposite edge.</summary>
        private const float BackButtonY = 668f;

        /// <summary>BACK's margin from the left edge, reused here as the margin from the right.</summary>
        private const float EdgeMargin = 200f;

        private const float ButtonWidth = 180f;
        private const float ButtonHeight = 30f;

        private static void Postfix(Menu.SlugcatSelectMenu __instance)
        {
            RainWorld rainWorld = __instance?.manager?.rainWorld;
            if (rainWorld?.options == null || __instance.pages == null || __instance.pages.Count == 0)
            {
                return;
            }

            // Names the destination, not the current state -- see this class's header comment.
            string label = PrimalSlot.IsActive(rainWorld) ? "NORMAL CHARACTERS" : "PRIMAL CHARACTERS";

            var button = new Menu.SimpleButton(
                __instance,
                __instance.pages[0],
                label,
                SignalText,
                new Vector2(
                    rainWorld.options.ScreenSize.x - EdgeMargin - ButtonWidth - rainWorld.options.SafeScreenOffset.x,
                    BackButtonY),
                new Vector2(ButtonWidth, ButtonHeight));
            __instance.pages[0].subObjects.Add(button);
        }
    }

    /// <summary>Handles the button's signal. A Postfix rather than a Prefix so vanilla's own
    /// signal handling for every other button runs first and untouched -- our message is one no
    /// vanilla case matches, so reaching the default branch first costs nothing. Same shape as
    /// CommunityChallengesSignalHook on the cycle-end screen.</summary>
    [HarmonyPatch(typeof(Menu.SlugcatSelectMenu), nameof(Menu.SlugcatSelectMenu.Singal))]
    internal static class PrimalSlotSelectButtonSignalHook
    {
        private static void Postfix(Menu.SlugcatSelectMenu __instance, Menu.MenuObject sender, string message)
        {
            if (message != PrimalSlotSelectButtonHook.SignalText)
            {
                return;
            }

            RainWorld rainWorld = __instance?.manager?.rainWorld;
            if (rainWorld == null)
            {
                return;
            }

            PrimalSlotSwitcher.State state = PrimalSlotSwitcher.GetState(rainWorld);
            if (!PrimalSlotSwitcher.CanBeginToggle(state))
            {
                // A switch is already animating or waiting on its progression load. Ignoring the
                // click matches what the key press does in the same situation rather than
                // queueing a second switch on top of the first.
                return;
            }

            PrimalSlotSwitcher.TryBeginToggle(rainWorld, state, __instance);
        }
    }
}
