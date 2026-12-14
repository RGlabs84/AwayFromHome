// RealCursor: copied AS IT IS from Fatty's tools/fatty-autotest/src/RealCursor.cs (2026-12-13; Fatty's U13 passed with it on its
// shipping build), by the coordinator's ruling for AwayFromHome 1.0.19's U13. Only the namespace is changed; Fatty's PillLog
// class beside it is Fatty's own and is left out. Its original header follows.
// RealCursor (Fatty 1.4.1, 2026-12-13): moves and presses the REAL Windows cursor over the game window, so a click goes
// through the OS, Unity's input and IMGUI's own window dispatch exactly as a player's does. A posted UnityEngine.Event
// skips that dispatch, and the dispatch is where the 1.4.0 pill bug lived (a GUI.DragWindow over the whole pill Use()d
// the press before the click code saw it). Written for Fatty; no sibling rig had one (grep, 2026-12-13): copy it.
// Needs the game window in front: run only in a client autotest, which already takes over the screen.
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace AFHAutoTest
{
    internal static class RealCursor
    {
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);

        const uint LeftDown = 0x0002, LeftUp = 0x0004;

        /// <summary>The game window: the process's main window. GetActiveWindow alone answers NULL while the window is not
        /// active, which is exactly when Front() is needed, so it is only the fallback.</summary>
        static IntPtr Window
        {
            get
            {
                IntPtr w = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
                return w != IntPtr.Zero ? w : GetActiveWindow();
            }
        }

        /// <summary>Brings the game window to the front. Returns whether it is the foreground window afterwards.
        /// Windows refuses SetForegroundWindow to a process that did not get the last input (the foreground lock; the first
        /// 1.4.1 run, 2026-12-13: "window in front False", and the first real click only activated the window). A synthetic
        /// Alt press and release counts as input to this process, which lifts the lock: the documented, common workaround.
        /// Alt alone opens no menu in Valheim.</summary>
        internal static bool Front()
        {
            IntPtr w = Window;
            if (w == IntPtr.Zero) return false;
            for (int i = 0; i < 3 && GetForegroundWindow() != w; i++)
            {
                keybd_event(0x12, 0, 0, UIntPtr.Zero);          // VK_MENU down
                keybd_event(0x12, 0, 0x0002, UIntPtr.Zero);     // VK_MENU up (KEYEVENTF_KEYUP)
                ShowWindow(w, 9);                               // SW_RESTORE
                BringWindowToTop(w);
                SetForegroundWindow(w);
            }
            return GetForegroundWindow() == w;
        }

        /// <summary>Moves the cursor to a point in IMGUI space (top-left origin, client pixels).</summary>
        internal static bool MoveToGui(Vector2 gui)
        {
            var p = new POINT { X = Mathf.RoundToInt(gui.x), Y = Mathf.RoundToInt(gui.y) };
            if (!ClientToScreen(Window, ref p)) return false;
            return SetCursorPos(p.X, p.Y);
        }

        /// <summary>Where Unity reads the cursor now, in IMGUI space: the check that the move landed where it was asked
        /// (a DPI or window-origin error shows here first).</summary>
        internal static Vector2 UnityGui() => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);

        internal static void Down() => mouse_event(LeftDown, 0, 0, 0, UIntPtr.Zero);
        internal static void Up() => mouse_event(LeftUp, 0, 0, 0, UIntPtr.Zero);

        /// <summary>A real key down and up (a virtual-key code), to the window in front. Yield a few frames between the two:
        /// the game reads keys once a frame, so a press and release inside one frame can be missed.</summary>
        internal static void KeyDown(byte vk) => keybd_event(vk, 0, 0, UIntPtr.Zero);
        internal static void KeyUp(byte vk) => keybd_event(vk, 0, 0x0002, UIntPtr.Zero);
    }
}
