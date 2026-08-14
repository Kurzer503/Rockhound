using System;
using Microsoft.Win32;

namespace Rockhound.Services;

/// <summary>
/// Adds/removes Rockhound from the per-user "Run" registry key so it can
/// optionally launch automatically when Windows starts. No installer/MSI
/// (portable single exe, same as the rest of the family) so this is the
/// standard, admin-rights-free way to do it - HKEY_CURRENT_USER, not a
/// Startup-folder shortcut or a scheduled task.
///
/// Deliberately reads the registry directly on every check rather than
/// trusting a cached bool in config.json, so the right-click menu's
/// checkbox always reflects what Windows will actually do on next boot -
/// even if the value was removed by hand outside the app.
/// </summary>
public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Rockhound";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string existing && !string.IsNullOrWhiteSpace(existing);
        }
        catch (Exception ex)
        {
            LogService.Warn($"StartupService: failed to read Run key: {ex.Message}");
            return false;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);

            if (enabled)
            {
                var exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                if (string.IsNullOrEmpty(exePath))
                {
                    LogService.Warn("StartupService: couldn't resolve the running exe's path - not enabling start-with-Windows.");
                    return;
                }
                key.SetValue(ValueName, $"\"{exePath}\"");
                LogService.Info($"StartupService: start-with-Windows enabled ({exePath}).");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                LogService.Info("StartupService: start-with-Windows disabled.");
            }
        }
        catch (Exception ex)
        {
            LogService.Error("StartupService: failed to update the Run key", ex);
        }
    }

    // Re-writes the Run key's stored path to match the CURRENTLY running
    // exe, but ONLY if start-with-Windows is already enabled - never turns
    // it on by itself. Meant to be called once on every app launch (see
    // App.xaml.cs OnStartup) so the registered path can't go stale.
    //
    // Before this existed, SetEnabled(true) only ever ran at the moment
    // someone ticked the checkbox, capturing whatever the exe's path was
    // AT THAT INSTANT and never touching it again. That's fine as long as
    // the exe never moves or changes name - but the v1.0.2 auto-update
    // bridge (UpdateService) swapped the old RockHopper.exe out for a
    // differently-named Rockhound.exe on disk during the rename. Without
    // this refresh, anyone who had start-with-Windows on before that
    // update would have kept launching the old, dead exe on every boot
    // instead of following the app to its new name - and the same
    // protection applies automatically to any future rename too.
    public static void RefreshIfEnabled()
    {
        if (IsEnabled())
        {
            SetEnabled(true);
        }
    }
}
