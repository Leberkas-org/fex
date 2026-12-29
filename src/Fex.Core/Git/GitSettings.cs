namespace Fex.Core.Git;

/// <param name="IsFromRepository">Written in the repository, or in a file that it includes.</param>
/// <param name="Value">Null for a name without a value, which git reads as "true".</param>
internal sealed record GitSetting(bool IsFromRepository, string Key, string? Value)
{
    /// <summary>Everything between the first and the last dot, such as "origin" in "remote.origin.url".</summary>
    public string? Subsection { get; } =
        Key.IndexOf('.') is var first && Key.LastIndexOf('.') is var last && last > first ? Key[(first + 1)..last] : null;

    public string Section { get; } = Key[..Math.Max(0, Key.IndexOf('.'))];

    public string Name { get; } = Key[(Key.LastIndexOf('.') + 1)..];
}

/// <summary>
/// The configuration git would use, and what has to be overridden so that a repository cannot name programs to run.
/// Programs named by the user or the system stay in use.
/// </summary>
internal sealed class GitSettings
{
    /// <summary>Does nothing and succeeds. The space makes git start its own shell for it.</summary>
    private const string Nothing = ": ";

    private readonly IReadOnlyList<GitSetting> _all;

    private GitSettings(IReadOnlyList<GitSetting> all) => _all = all;

    public IReadOnlyList<GitSetting> All => _all;

    /// <param name="output">Of "git config --list --show-scope -z".</param>
    public static GitSettings Parse(string output)
    {
        var parts = output.Split('\0');
        var settings = new List<GitSetting>();
        for (var i = 0; i + 1 < parts.Length; i += 2)
        {
            var line = parts[i + 1].IndexOf('\n');
            var (key, value) = line < 0 ? (parts[i + 1], null) : (parts[i + 1][..line], parts[i + 1][(line + 1)..]);
            settings.Add(new GitSetting(parts[i] is not ("system" or "global"), key, value));
        }

        return new GitSettings(settings);
    }

    /// <summary>The value git would use.</summary>
    public GitSetting? Last(string key) => _all.LastOrDefault(s => s.Key == key);

    private string? OfUser(params ReadOnlySpan<string> keys)
    {
        for (var i = _all.Count - 1; i >= 0; i--)
        {
            if (!_all[i].IsFromRepository && keys.Contains(_all[i].Key))
                return _all[i].Value ?? "true";
        }

        return null;
    }

    private IEnumerable<GitSetting> OfRepository(string section) =>
        _all.Where(s => s.IsFromRepository && s.Section == section);

    /// <summary>
    /// Filters without which files would be stored or written with wrong content, and which only the repository defines.
    /// </summary>
    public IReadOnlyList<string> MissingFilters =>
    [
        .. OfRepository("filter")
            .Select(s => s.Subsection)
            .OfType<string>()
            .Distinct()
            .Where(IsMissing),
    ];

    private bool IsMissing(string filter)
    {
        var names = OfRepository("filter").Where(s => s.Subsection == filter).ToList();
        return OfUser($"filter.{filter}.clean", $"filter.{filter}.smudge", $"filter.{filter}.process") is null
            ? names.Any(s => s.Name == "required" && IsTrue(s.Value))

            // With a process, even an empty one, git ignores the user's other two programs.
            : names.Any(s => s.Name == "process") && OfUser($"filter.{filter}.process") is null;
    }

    /// <summary>Settings that have to be passed to every call, in this order. Later ones win.</summary>
    /// <param name="environment">Variables of this program, which name some of the user's programs.</param>
    public IReadOnlyList<(string Key, string Value)> Overrides(Func<string, string?> environment)
    {
        var overrides = new List<(string, string)>
        {
            // Also inherited by git in submodules, whose own settings have not been looked at.
            ("core.fsmonitor", "false"),
            ("core.pager", "cat"),
            ("core.alternateRefsCommand", OfUser("core.alternaterefscommand") ?? Nothing),
            ("protocol.ext.allow", "never"),
            ("submodule.recurse", "false"),
            ("fetch.recurseSubmodules", "false"),
            ("push.recurseSubmodules", "no"),
            ("diff.ignoreSubmodules", "dirty"),
            ("status.submoduleSummary", "false"),
            ("log.showSignature", "false"),
            ("color.ui", "false"),

            // Cleaning up would go on after the command, with files of the repository open.
            ("gc.auto", "0"),
            ("maintenance.auto", "false"),
        };

        foreach (var setting in OfRepository("core"))
        {
            if (setting.Name == "sshcommand")
                Add(setting, environment("GIT_SSH") is { Length: > 0 } ssh ? $"'{ssh.Replace("'", "'\\''")}'" : "ssh");
            else if (setting.Name == "askpass")
                Add(setting, environment("SSH_ASKPASS") ?? "");
            else if (setting.Name == "virtualfilesystem")
                Add(setting, "");
            else if (setting.Name == "gitproxy")
                overrides.Add(("protocol.git.allow", "never"));
        }

        foreach (var setting in OfRepository("filter").Where(s => s.Subsection is not null))
        {
            if (setting.Name is "clean" or "smudge" or "process")
                Add(setting, "");
            overrides.Add(($"filter.{setting.Subsection}.required",
                IsMissing(setting.Subsection!) ? "false" : OfUser($"filter.{setting.Subsection}.required") ?? "false"));
        }

        foreach (var setting in OfRepository("gpg"))
        {
            switch (setting.Name)
            {
                // Two names of the same setting.
                case "program" when setting.Subsection is null or "openpgp":
                    overrides.Add((setting.Key, OfUser("gpg.program", "gpg.openpgp.program") ?? "gpg"));
                    break;
                case "program":
                    Add(setting, setting.Subsection == "ssh" ? "ssh-keygen" : "gpgsm");
                    break;
                case "defaultkeycommand":
                    Add(setting, "false");
                    break;
            }
        }

        // An unknown merge program counts as a conflict. Anything else would silently drop one of the two sides.
        foreach (var setting in OfRepository("merge").Where(s => s is { Name: "driver", Subsection: not null }))
            Add(setting, "exit 1");
        foreach (var setting in OfRepository("diff").Where(s => s.Name is "external" or "command" or "textconv"))
            Add(setting, "");

        foreach (var setting in OfRepository("remote").Where(s => s.Name == "mirror"))
            overrides.Add((setting.Key, "false"));

        foreach (var setting in OfRepository("submodule").Where(s => s is { Name: "ignore", Subsection: not null }))
            overrides.Add((setting.Key, "dirty"));

        AddCredentialHelpers(overrides);
        return overrides;

        void Add(GitSetting setting, string otherwise) => overrides.Add((setting.Key, OfUser(setting.Key) ?? otherwise));
    }

    private void AddCredentialHelpers(List<(string, string)> overrides)
    {
        var ofRepository = OfRepository("credential").Where(s => s.Name.EndsWith("helper", StringComparison.Ordinal)).ToList();
        foreach (var setting in ofRepository.Where(s => s.Name != "helper"))
            overrides.Add((setting.Key, OfUser(setting.Key) ?? ""));
        if (ofRepository.All(s => s.Name != "helper"))
            return;

        // An empty value forgets all helpers named so far, also those for single servers.
        overrides.Add(("credential.helper", ""));
        foreach (var setting in _all.Where(s => s is { IsFromRepository: false, Section: "credential", Name: "helper" }))
            overrides.Add((setting.Key, setting.Value ?? ""));
    }

    /// <summary>Hooks that newer versions of git take from the settings, with the names of what triggers them.</summary>
    public IEnumerable<(string Name, bool IsFromRepository, IReadOnlyList<string> Events)> ConfiguredHooks =>
        _all.Where(s => s is { Section: "hook", Subsection: not null }).GroupBy(s => s.Subsection!)
            .Select(g => (g.Key, g.Any(s => s.IsFromRepository),
                (IReadOnlyList<string>)[.. g.Where(s => s.Name == "event").Select(s => s.Value).OfType<string>()]));

    /// <summary>
    /// Programs for a connection. Overriding them has no effect, because git takes the first value and not the last one.
    /// </summary>
    private IEnumerable<GitSetting> ConnectionPrograms => OfRepository("remote").Where(s =>
        s.Name == "vcs" || s.Name == "uploadpack" && s.Value != "git-upload-pack" || s.Name == "receivepack" && s.Value != "git-receive-pack");

    /// <summary>
    /// Why no command can be used, or null if there is no reason. In a partial clone, git connects to a server whenever it
    /// needs a file.
    /// </summary>
    public string? RefuseAll() =>
        _all.Any(s => s.Name is "promisor" or "partialclone") && ConnectionPrograms.FirstOrDefault() is { } program
            ? Reason(program.Key)
            : null;

    /// <summary>Why a remote cannot be used, or null if it can.</summary>
    public string? Refuse(string remote, IEnumerable<string> addresses)
    {
        if (ConnectionPrograms.FirstOrDefault(s => s.Subsection == remote) is { } program)
            return Reason(program.Key);
        if (OfRepository("core").Any(s => s.Name == "gitproxy")
            && addresses.Any(a => a.StartsWith("git://", StringComparison.OrdinalIgnoreCase)))
            return Reason("core.gitProxy");
        return null;
    }

    public static string Reason(string key) =>
        $"The repository's own setting '{key}' names a program that is needed for this. fex does not run programs chosen by a repository.";

    internal static bool IsTrue(string? value) =>
        value is null || value.ToLowerInvariant() is not ("" or "false" or "no" or "off" or "0");
}
