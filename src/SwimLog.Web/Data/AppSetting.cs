namespace SwimLog.Web.Data;

/// <summary>One app-wide setting (single user), stored as JSON under a key, e.g. the weekly goal.</summary>
public sealed class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}
