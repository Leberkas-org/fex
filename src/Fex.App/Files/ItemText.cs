using System.Globalization;
using Fex.Core.Folders;

namespace Fex.App.Files;

/// <summary>Sizes and dates written the way Explorer does.</summary>
public static class ItemText
{
    private static readonly string[] Units = ["KB", "MB", "GB", "TB", "PB"];

    /// <summary>For the size column: always in KB, rounded up.</summary>
    public static string SizeInKilobytes(FolderItem item) =>
        item.IsFolder ? "" : $"{(item.Size + 1023) / 1024:N0} KB";

    /// <summary>Three significant digits, such as "1.23 MB".</summary>
    public static string Size(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} bytes";

        var value = bytes / 1024.0;
        var unit = 0;
        while (value >= 1000 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        // Explorer cuts off instead of rounding.
        var decimals = value >= 100 ? 0 : value >= 10 ? 1 : 2;
        var factor = Math.Pow(10, decimals);
        return $"{(Math.Floor(value * factor) / factor).ToString("F" + decimals, CultureInfo.CurrentCulture)} {Units[unit]}";
    }

    public static string Date(DateTime date) => date == default ? "" : date.ToString("g", CultureInfo.CurrentCulture);

    /// <summary>Label and letter, such as "Data (D:)".</summary>
    public static string Drive(DriveItem drive, string typeName) =>
        $"{(drive.Label.Length > 0 ? drive.Label : typeName)} ({drive.Name})";

    public static string Name(FolderItem item, bool showExtensions, Func<FolderItem, string> typeName) =>
        item is DriveItem drive ? Drive(drive, typeName(item)) : item.DisplayName(showExtensions);
}
