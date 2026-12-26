namespace Tests.Godot;

/// <summary>
/// A <see cref="GodotBinaryFactAttribute"/> that also needs the packed NuGet packages: it skips unless
/// <c>SKIAGAMERENDERING_GODOT_PACKAGES</c> names the folder <c>eng/setup-godot-export.sh</c> packed them into.
/// That script also installs the export template the test needs.
/// </summary>
public sealed class GodotExportFactAttribute : GodotBinaryFactAttribute
{
    public const string PackagesVariable = "SKIAGAMERENDERING_GODOT_PACKAGES";

    public GodotExportFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PackagesVariable)))
            Skip ??= $"{PackagesVariable} is not set - run eng/setup-godot-export.sh to export the sample against the packed NuGet.";
    }
}
