using HarmonyLib;
using System;
using UnityEngine;

namespace AwayFromHome
{
    // Same fix as TortalPortal's InputFocusPatch, for the same reason: our menu is IMGUI, which the game
    // knows nothing about, so clicking into the name field would type into chat/walk the player around
    // unless we report focus through the gate the game already checks everywhere (Chat.HasFocus), and
    // free the mouse the same way Valheim's own windows do.
    [HarmonyPatch]
    public static class InputFocusPatch
    {
        [HarmonyPatch(typeof(Chat), nameof(Chat.HasFocus))]
        [HarmonyPostfix]
        public static void Chat_HasFocus_Postfix(ref bool __result)
        {
            try
            {
                // BlocksGameInput, not IsTextInputActive. Chat.HasFocus is the gate Player.TakeInput and
                // PlayerController.TakeInput both open with, so this is the switch that stops the player
                // walking and swinging while an IMGUI window of ours is up - which is a different claim
                // from "somebody is typing". See the note above KeeperUIManager.BlocksGameInput.
                if (KeeperUIManager.BlocksGameInput() || KeeperUIManager.IsTextInputActive()) __result = true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: {nameof(Chat_HasFocus_Postfix)} failed (non-fatal, keyboard may leak into gameplay while typing). Reason: {ex}");
            }
        }

        // Menus schema v2 rule 8b: one Esc does one thing. Vanilla's Menu.Update reads the same Esc and its gate checks
        // Chat.m_wasFocused (the chat input field's own focus, Chat.cs:224), not Chat.HasFocus, so without this the Esc that
        // closes our window ALSO opens the pause menu on top (decompile 1.0.32 Menu.cs:388-391). Refused while a window of
        // ours is open and on the frame Esc closed one (Update order between us and Menu is not fixed).
        [HarmonyPatch(typeof(Menu), nameof(Menu.Show))]
        [HarmonyPrefix]
        public static bool Menu_Show_Prefix()
        {
            try { return !KeeperUIManager.SwallowsEscape(); }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: {nameof(Menu_Show_Prefix)} failed (non-fatal, the pause menu opens as normal). Reason: {ex}");
                return true;
            }
        }

        [HarmonyPatch(typeof(GameCamera), nameof(GameCamera.UpdateMouseCapture))]
        [HarmonyPrefix]
        public static bool GameCamera_UpdateMouseCapture_Prefix()
        {
            try
            {
                if (!KeeperUIManager.WantsCursor()) return true;

                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return false;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: {nameof(GameCamera_UpdateMouseCapture_Prefix)} failed (non-fatal, falling back to vanilla cursor handling). Reason: {ex}");
                return true;
            }
        }
    }
}
