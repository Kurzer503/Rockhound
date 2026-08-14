using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Rockhound.Models;

namespace Rockhound.Services;

/// <summary>
/// Global low-level keyboard hook (WH_KEYBOARD_LL), ported from ZERO's
/// Services/HotkeyService.cs. Supports two independently configurable
/// keybinds - one to show/hide the Controller panel, one to show/hide the
/// RockHound widget itself. Deliberately NOT built on Win32's
/// RegisterHotKey: that API can silently fail to register a combination
/// another app (or Windows itself, e.g. Win+L) already owns, and the
/// keybind-capture UX promises "press anything and it'll work" - a
/// low-level hook can see and act on any combination without needing
/// exclusive ownership of it.
///
/// NOTE on the default Tab keybind: this hook never suppresses/eats a
/// keystroke (CallNextHookEx always runs), so Tab still does whatever it
/// would normally do wherever focus currently is - including RockHound's
/// own search box. Dirk was told about this collision explicitly (Tab
/// toggling the Controller while typing a scan number in the search box)
/// and chose to keep Tab as the default anyway - not an oversight.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYUP = 0x0105;

    private delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public nint dwExtraInfo;
    }

    private nint _hookHandle;
    private readonly LowLevelKeyboardProc _proc;

    private bool _ctrl, _alt, _shift, _win;

    public KeybindDefinition ControllerKeybind { get; set; }
    public KeybindDefinition WidgetKeybind { get; set; }

    /// <summary>Raised on the hook thread - handlers must Dispatcher.Invoke back to the UI thread.</summary>
    public event Action? ControllerToggleRequested;
    public event Action? WidgetToggleRequested;

    public HotkeyService(KeybindDefinition controllerKeybind, KeybindDefinition widgetKeybind)
    {
        ControllerKeybind = controllerKeybind;
        WidgetKeybind = widgetKeybind;
        _proc = HookCallback; // keep a reference alive - SetWindowsHookEx does not root the delegate
    }

    public void Start()
    {
        if (_hookHandle != nint.Zero) return;
        // hMod = NULL (not Marshal.GetHINSTANCE(...)): per the Win32 docs this
        // is correct - and required here - whenever the hook procedure lives
        // in the calling process's own code. GetHINSTANCE is also flagged
        // (IL3002) as unreliable in single-file-published apps like this one,
        // where it can return -1 instead of a real module handle.
        _hookHandle = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, nint.Zero, 0);
        if (_hookHandle == nint.Zero)
        {
            LogService.Error($"HotkeyService: SetWindowsHookEx failed (Win32 error {Marshal.GetLastWin32Error()}).");
        }
        else
        {
            LogService.Info("HotkeyService: keyboard hook installed.");
        }
    }

    private nint HookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            var key = (Keys)data.vkCode;
            bool isDown = wParam == WM_KEYDOWN || wParam == WM_SYSKEYDOWN;
            bool isUp = wParam == WM_KEYUP || wParam == WM_SYSKEYUP;

            if (isDown || isUp)
            {
                UpdateModifierState(key, isDown);

                if (isDown && !IsModifierKey(key))
                {
                    if (ControllerKeybind.Matches(key, _ctrl, _alt, _shift, _win))
                        ControllerToggleRequested?.Invoke();
                    else if (WidgetKeybind.Matches(key, _ctrl, _alt, _shift, _win))
                        WidgetToggleRequested?.Invoke();
                }
            }
        }
        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private void UpdateModifierState(Keys key, bool isDown)
    {
        switch (key)
        {
            case Keys.LControlKey or Keys.RControlKey or Keys.ControlKey: _ctrl = isDown; break;
            case Keys.LMenu or Keys.RMenu or Keys.Menu: _alt = isDown; break;
            case Keys.LShiftKey or Keys.RShiftKey or Keys.ShiftKey: _shift = isDown; break;
            case Keys.LWin or Keys.RWin: _win = isDown; break;
        }
    }

    private static bool IsModifierKey(Keys key) => key is
        Keys.LControlKey or Keys.RControlKey or Keys.ControlKey or
        Keys.LMenu or Keys.RMenu or Keys.Menu or
        Keys.LShiftKey or Keys.RShiftKey or Keys.ShiftKey or
        Keys.LWin or Keys.RWin;

    public void Dispose()
    {
        if (_hookHandle != nint.Zero)
        {
            UnhookWindowsHookEx(_hookHandle);
            _hookHandle = nint.Zero;
        }
    }
}
