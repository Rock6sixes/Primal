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
    /// **Placement.** Directly below vanilla's BACK button, in BACK's own lane. BACK is built at
    /// a hardcoded `new Vector2(200f, 668f)` with size `(110f, 30f)` (SlugcatSelectMenu's
    /// constructor, confirmed against the real assembly), so this sits at y 668 - 40 = 628 -- the
    /// same "+/-40f, stack in an existing lane" offset CommunityChallengesButtonHook already uses
    /// on the cycle-end screen. Menu positions are bottom-left, and BACK applies no
    /// SafeScreenOffset of its own, so neither does this: matching BACK exactly is what keeps the
    /// two aligned on every screen size. The button is wider than BACK (180 vs 110) because
    /// "NORMAL CHARACTERS" does not fit in 110.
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

        /// <summary>BACK's own hardcoded position and height in SlugcatSelectMenu's constructor;
        /// this button hangs one 40px row below it.</summary>
        private const float BackButtonX = 200f;
        private const float BackButtonY = 668f;
        private const float RowOffset = 40f;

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
                new Vector2(BackButtonX, BackButtonY - RowOffset),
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
