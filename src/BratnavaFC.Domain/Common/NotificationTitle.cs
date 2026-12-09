namespace BratnavaFC.Domain.Common;

public static class NotificationTitle
{
    public static string WithGroup(string title, string? groupName)
    {
        if (string.IsNullOrWhiteSpace(groupName)) return title;
        var prefix = $"{groupName.Trim()} · ";
        return title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? title : prefix + title;
    }
}
