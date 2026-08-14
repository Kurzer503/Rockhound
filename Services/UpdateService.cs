using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Rockhound.Services;

public class UpdateInfo
{
    public required string Version { get; init; }
    public required string DownloadUrl { get; init; }
}

/// <summary>
/// Fully automatic self-update against Dirk's public GitHub repo
/// (github.com/Kurzer503/Rockhound). Each release published there should
/// be tagged with the new version (e.g. "v1.1.0" - leading "v" optional,
/// stripped either way) and have the built single-file exe attached as a
/// release asset named EXACTLY "Rockhound.exe".
///
/// v1.1.0 IS THE REAL RENAME - this is the first version that's actually
/// Rockhound: new repo, new asset name, new namespace, throughout. It
/// exists because of a one-time transition from the old Rock Hopper app/
/// repo (github.com/Kurzer503/RockHopper): a "bridge" release (v1.0.2) was
/// published to that OLD repo, still built as RockHopper.exe, whose only
/// job was to redirect itself to check THIS repo instead and start looking
/// for an asset named Rockhound.exe. Anyone still on the old app updates
/// through that bridge first, then lands here. See the DownloadAndPrepare
/// UpdateAsync doc comment below for the exe-rename handling that made
/// that transition safe (auto-deletes the old differently-named exe
/// instead of leaving it orphaned) - that logic stays in place permanently
/// in case of any future rename, even though this specific transition is
/// now behind us.
/// </summary>
public static class UpdateService
{
    private const string ReleasesApiUrl =
        "https://api.github.com/repos/Kurzer503/Rockhound/releases/latest";

    private const string AssetName = "Rockhound.exe";

    private static readonly HttpClient Http = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    static UpdateService()
    {
        // GitHub's API rejects requests with no User-Agent header (403) -
        // HttpClient doesn't send one by default.
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("Rockhound-UpdateChecker");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    // Returns null if no update is available, the check failed, the
    // release's tag isn't a parseable version, or it doesn't have a
    // matching asset - a failed check just means "try again next time".
    public static async Task<UpdateInfo?> CheckForUpdateAsync(string currentVersion)
    {
        try
        {
            var json = await Http.GetStringAsync(ReleasesApiUrl);
            var release = JsonSerializer.Deserialize<GitHubRelease>(json);

            if (release?.TagName == null || release.Assets == null)
                return null;

            var tag = release.TagName.TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var latest))
                return null;
            if (!Version.TryParse(currentVersion, out var current))
                return null;
            if (latest <= current)
                return null;

            var asset = release.Assets.FirstOrDefault(a =>
                string.Equals(a.Name, AssetName, StringComparison.OrdinalIgnoreCase));
            if (asset?.BrowserDownloadUrl == null)
                return null;

            return new UpdateInfo { Version = tag, DownloadUrl = asset.BrowserDownloadUrl };
        }
        catch (Exception ex)
        {
            LogService.Warn($"UpdateService: check failed: {ex.Message}");
            return null;
        }
    }

    // Downloads the new exe next to the current one, then writes and
    // launches a tiny batch helper that waits for this process to exit,
    // swaps the new exe into place, relaunches it, and deletes itself.
    // The caller must shut the app down right after this returns true, so
    // the file lock actually releases.
    //
    // v1.0.2 NOTE (kept for context - this logic stays permanent, not a
    // one-off): this used to assume the running exe's filename and
    // AssetName were always the same thing - true for every update before
    // the Rock Hopper -> Rockhound rename, since the app never changed
    // names before that. That assumption broke for the bridge release: it
    // ran as the old RockHopper.exe while its own AssetName already
    // pointed at the new Rockhound.exe, so it could find and download the
    // real rename correctly. Two things had to change to handle that
    // correctly instead of by accident, and both stay in place permanently
    // in case of any future rename:
    //   1. The "wait for the old process to exit" tasklist check has to
    //      watch the ACTUAL running exe's name (via
    //      Process.GetCurrentProcess().MainModule.FileName), not AssetName
    //      - otherwise it'd watch for a process called "Rockhound.exe"
    //      that was never running in the first place and wouldn't wait at
    //      all.
    //   2. When the filename is actually changing, the old exe is left
    //      behind as a dead file after the move (a plain `move` only
    //      creates the new file, it never touches anything else) - so this
    //      now explicitly deletes the old running exe's path once the swap
    //      is done, but ONLY when the name actually changed, so every
    //      normal same-name update keeps behaving exactly as before.
    public static async Task<bool> DownloadAndPrepareUpdateAsync(string downloadUrl)
    {
        try
        {
            var exeDir = AppContext.BaseDirectory;
            var currentExePath = Path.Combine(exeDir, AssetName);
            var newExePath = Path.Combine(exeDir, "update.new.exe");
            var helperScriptPath = Path.Combine(exeDir, "update_helper.bat");

            var runningExePath = Process.GetCurrentProcess().MainModule?.FileName;
            var runningExeName = string.IsNullOrEmpty(runningExePath)
                ? AssetName
                : Path.GetFileName(runningExePath);
            bool filenameChanging = !string.Equals(runningExeName, AssetName, StringComparison.OrdinalIgnoreCase);

            var bytes = await Http.GetByteArrayAsync(downloadUrl);
            await File.WriteAllBytesAsync(newExePath, bytes);

            // Only non-empty when this update is changing the exe's
            // filename (a one-time thing today, but written generically in
            // case a future rename ever needs the same handling again).
            var deleteOldExeLine = filenameChanging
                ? $"del /f /q \"{runningExePath}\" >nul 2>&1\r\n"
                : "";

            var script =
                "@echo off\r\n" +
                ":wait\r\n" +
                $"tasklist /fi \"imagename eq {runningExeName}\" | find /i \"{runningExeName}\" >nul\r\n" +
                "if not errorlevel 1 (\r\n" +
                "  timeout /t 1 /nobreak >nul\r\n" +
                "  goto wait\r\n" +
                ")\r\n" +
                $"move /y \"{newExePath}\" \"{currentExePath}\" >nul\r\n" +
                deleteOldExeLine +
                $"start \"\" \"{currentExePath}\"\r\n" +
                "del \"%~f0\"\r\n";

            await File.WriteAllTextAsync(helperScriptPath, script);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{helperScriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });

            return true;
        }
        catch (Exception ex)
        {
            LogService.Error("UpdateService: failed to download/prepare update", ex);
            return false;
        }
    }

    private class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("assets")]
        public List<GitHubAsset>? Assets { get; set; }
    }

    private class GitHubAsset
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }
    }
}
