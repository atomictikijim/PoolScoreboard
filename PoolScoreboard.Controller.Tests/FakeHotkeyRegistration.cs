using System;
using PoolScoreboard.Controller.Hotkeys;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// Takes nothing from the machine. A window built in a test registers its global chords as soon as a match starts, and a
/// real registration would take Ctrl+Shift+Q and the rest from whoever is using the computer while the tests run.
/// </summary>
internal sealed class FakeHotkeyRegistration : IHotkeyRegistration
{
    public int Registered { get; private set; }

    public bool TryRegister(IntPtr window, GlobalHotkey hotkey)
    {
        Registered++;
        return true;
    }

    public void Unregister(IntPtr window, GlobalHotkey hotkey) => Registered--;
}
