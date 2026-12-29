namespace Fex.Core.Folders;

public enum UnavailableReason
{
    NotFound,
    AccessDenied,
    Unreachable,
}

/// <summary>A location could not be read. The message is meant for the user and names the location.</summary>
public sealed class FolderUnavailableException(UnavailableReason reason, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public UnavailableReason Reason { get; } = reason;
}
