using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Fex.Windows.Programs;

internal static partial class UserEnvironment
{
    private const uint TokenQuery = 0x8, TokenDuplicate = 0x2;

    /// <summary>
    /// The variables Windows gives a newly started program of the user. Those of this app can be out of date, or come from a
    /// session it was started from.
    /// </summary>
    public static unsafe Dictionary<string, string> Read()
    {
        if (OpenProcessToken(GetCurrentProcess(), TokenQuery | TokenDuplicate, out var token) == 0)
            throw new Win32Exception();
        try
        {
            if (CreateEnvironmentBlock(out var block, token, 0) == 0)
                throw new Win32Exception();
            try
            {
                var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                // Lines of "name=value", each with a zero at its end, and an empty one after the last.
                for (var line = (char*)block; *line != 0;)
                {
                    var text = new string(line);
                    line += text.Length + 1;

                    // Names such as "=C:" are internal to the Command Prompt.
                    if (text.IndexOf('=', 1) is > 0 and var end && text[0] != '=')
                        variables[text[..end]] = text[(end + 1)..];
                }

                return variables;
            }
            finally
            {
                _ = DestroyEnvironmentBlock(block);
            }
        }
        finally
        {
            _ = CloseHandle(token);
        }
    }

    [LibraryImport("kernel32")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32")]
    private static partial int CloseHandle(nint handle);

    [LibraryImport("advapi32", SetLastError = true)]
    private static partial int OpenProcessToken(nint process, uint access, out nint token);

    [LibraryImport("userenv", SetLastError = true)]
    private static partial int CreateEnvironmentBlock(out nint block, nint token, int inherit);

    [LibraryImport("userenv")]
    private static partial int DestroyEnvironmentBlock(nint block);
}
