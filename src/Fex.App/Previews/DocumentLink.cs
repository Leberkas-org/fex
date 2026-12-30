using System.Diagnostics.CodeAnalysis;

namespace Fex.App.Previews;

/// <summary>What the addresses in documents mean.</summary>
internal static class DocumentLink
{
    public static bool IsWeb(string address, [NotNullWhen(true)] out Uri? web) =>
        Uri.TryCreate(address.Trim(), UriKind.Absolute, out web) && (web.Scheme == Uri.UriSchemeHttp || web.Scheme == Uri.UriSchemeHttps)
        && web.Host.Length > 0;

    /// <summary>
    /// The address for people. Foreign letters that look like others are written out in web addresses, as browsers do.
    /// </summary>
    public static string Describe(string address)
    {
        if (IsWeb(address, out var web))
            address = $"{web.Scheme}://{(web.UserInfo.Length > 0 ? web.UserInfo + "@" : "")}{web.IdnHost}{(web.IsDefaultPort ? "" : ":" + web.Port)}{web.PathAndQuery}{web.Fragment}";
        address = string.Concat(address.Where(c => !char.IsControl(c)));
        return address.Length > 300 ? address[..300] + "..." : address;
    }
}
