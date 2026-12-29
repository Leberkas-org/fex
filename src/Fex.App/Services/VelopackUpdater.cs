using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace Fex.App.Services;

/// <summary>Finds and installs new versions. Everything here may use the disk or the network.</summary>
public interface IUpdater
{
    /// <summary>The version an earlier run has downloaded but not installed, or null.</summary>
    string? FindDownloaded();

    /// <summary>Looks for a newer version and downloads it. Returns null if there is none.</summary>
    Task<string?> Download(CancellationToken cancellation);

    /// <summary>Installs the latest version found by the other methods as soon as this program has ended.</summary>
    void InstallAfterExit(bool restart);
}

/// <summary>Uses the public releases on GitHub.</summary>
public sealed class VelopackUpdater : IUpdater
{
    private const string Repository = "https://github.com/Leberkas-org/fex";

    private readonly UpdateManager _manager;
    private VelopackAsset? _ready;

    private VelopackUpdater(IVelopackLocator locator, IUpdateSource source) => _manager = new UpdateManager(source, locator: locator);

    /// <summary>Null for a copy that setup did not install, and for test profiles.</summary>
    /// <param name="source">Replaces GitHub. For tests.</param>
    public static VelopackUpdater? For(AppProfile profile, IVelopackLocator locator, IUpdateSource? source = null) =>
        profile.IsTest || locator.CurrentlyInstalledVersion is null
            ? null
            : new VelopackUpdater(locator, source ?? new GithubSource(Repository, accessToken: null, prerelease: false));

    public string? FindDownloaded() => (_ready = _manager.UpdatePendingRestart)?.Version.ToString();

    public async Task<string?> Download(CancellationToken cancellation)
    {
        if (await _manager.CheckForUpdatesAsync().ConfigureAwait(false) is not { } update)
            return null;
        await _manager.DownloadUpdatesAsync(update, cancelToken: cancellation).ConfigureAwait(false);
        _ready = update.TargetFullRelease;
        return _ready.Version.ToString();
    }

    public void InstallAfterExit(bool restart) => _manager.WaitExitThenApplyUpdates(_ready, silent: !restart, restart);
}
