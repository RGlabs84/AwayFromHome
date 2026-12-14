// AwayFromHome 1.0.19, the tooltip checks after the coordinator's ruling (2026-12-13).
//
// U14, a closed window's tip is not drawn by the next window, by a SENTINEL rather than a hover: the bug was that GUI.tooltip is
// IMGUI's one global string and nothing cleared it, so a tip left in it by a window that closed was drawn by the next window
// (UI/KeeperUIManager.cs DrawFloatingTooltip). Here the driver puts the leftover there itself: a Priority.First prefix on
// KeeperUIManager's OnGUI writes the sentinel into GUI.tooltip in the same pass, just before the mod's windows draw, while
// nothing is hovered. With the fix (BeginWindowTip empties GUI.tooltip first in every window) it is never drawn.
// U14b shows U14 can fail: a second prefix skips BeginWindowTip (the pre-fix path, as 1.0.18 drew), and then the sentinel IS
// drawn. No pointer of any kind is involved.
// U13 (a control's tip is drawn under the pointer) needs a real hover: RealCursor (copied from Fatty), in PhaseU.
using HarmonyLib;
using UnityEngine;

namespace AFHAutoTest
{
    public partial class AutoTest
    {
        internal const string TipSentinel = "AFH-TIP-SENTINEL-7f3a";
        static string sTipSentinel;         // non-null: put this into GUI.tooltip before KeeperUIManager's windows draw
        static bool sSkipBeginWindowTip;    // true: the pre-fix path (BeginWindowTip does nothing)
        static bool sTipSeams;

        static void TipSentinelPrefix()
        {
            if (sTipSentinel != null) GUI.tooltip = sTipSentinel;
        }
        static bool BeginWindowTipPrefix() => !sSkipBeginWindowTip;

        static void InstallTipSeams()
        {
            if (sTipSeams) return;
            sTipSeams = true;
            var h = new Harmony("wubarrk.afhautotest.tips");
            h.Patch(AccessTools.Method(typeof(AwayFromHome.KeeperUIManager), "OnGUI"),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(TipSentinelPrefix)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(AwayFromHome.KeeperUIManager), "BeginWindowTip"),
                prefix: new HarmonyMethod(typeof(AutoTest), nameof(BeginWindowTipPrefix)) { priority = Priority.First });
        }
    }
}
