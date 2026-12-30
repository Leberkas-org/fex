using Fex.Core.Programs;

namespace Fex.App.Programs;

/// <summary>What windows need to start other programs.</summary>
public sealed record ProgramsFeature(ProgramSearch Search, IExternalEditor Editor, ITerminal Terminal, IShellLauncher Launcher);
