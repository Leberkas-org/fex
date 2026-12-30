using Fex.App.Updates;
using Fex.Core.Git;

namespace Fex.App.Git;

/// <summary>What windows need to show and change repositories.</summary>
/// <param name="Work">Counts the running commands.</param>
public sealed record GitFeature(RepositoryService Repositories, Clones Clones, Portraits Portraits, RunningWork Work);
