namespace Ahnenbaum.Web.Services;

/// <summary>The version of the app, e.g. "0.0.67". The build sets its last part to the number of commits.</summary>
public static class AppVersion
{
    public static string Current { get; } =
        typeof(AppVersion).Assembly.GetName().Version?.ToString(3) ?? "";
}
