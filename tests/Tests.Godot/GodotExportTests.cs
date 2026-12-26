using System.Diagnostics;
using Xunit;

namespace Tests.Godot;

/// <summary>
/// Exports <c>samples/Sample.Godot</c> as a release build with Godot's official template, referencing the packed
/// <c>SkiaGameRendering.Godot</c> NuGet the way a user's game does, then runs the exported game (no editor, no
/// repo) and checks its screenshot. This is what catches an assembly or native library that never reaches the
/// exported folder; <see cref="GodotSampleTests"/> runs from the build output, where they are always present.
/// </summary>
public class GodotExportTests(ExportedGodotGame game) : IClassFixture<ExportedGodotGame>
{
    [GodotExportFact(Driver = "vulkan")]
    public void Vulkan() => RunExport("vulkan");

    [GodotExportFact(Driver = "d3d12")]
    public void D3D12() => RunExport("d3d12");

    [GodotExportFact(Driver = "metal")]
    public void Metal() => RunExport("metal");

    [GodotExportFact(Driver = "opengl3")]
    public void OpenGl3() => RunExport("opengl3");

    void RunExport(string renderingDriver)
    {
        var executable = game.Executable;
        var screenshot = Path.Combine(game.Root, $"{renderingDriver}.png");
        var startInfo = new ProcessStartInfo(executable) { WorkingDirectory = Path.GetDirectoryName(executable)! };
        GodotSampleTests.AddRenderingDriver(startInfo, renderingDriver);
        // The sample quits itself at frame five. If it fails to start Skia it never would, so cap the frames.
        startInfo.ArgumentList.Add("--quit-after");
        startInfo.ArgumentList.Add("100");
        startInfo.ArgumentList.Add("--");
        startInfo.ArgumentList.Add("--screenshot");
        startInfo.ArgumentList.Add(screenshot);

        var (exitCode, output) = GodotSampleTests.Run(startInfo);
        Assert.True(exitCode == 0, $"The exported game exited with {exitCode}.\n{output}");
        Assert.True(File.Exists(screenshot), $"The exported game did not write {screenshot}.\n{output}");
        Assert.Contains($"SkiaGameRendering.Godot on {renderingDriver}", output);
        GodotSampleTests.AssertScene(screenshot);
    }
}

/// <summary>One export of the sample, shared by every driver's test. Exports on first use, so skipped tests cost nothing.</summary>
public sealed class ExportedGodotGame : IDisposable
{
    readonly Lazy<string> _executable;

    public ExportedGodotGame() => _executable = new Lazy<string>(Export);

    public string Root { get; } = Path.Combine(Path.GetTempPath(), $"skiagamerendering-godot-export-{Guid.NewGuid():N}");

    public string Executable => _executable.Value;

    string Export()
    {
        // Copied out of the repo, so nothing in it (Directory.Build.props, a ProjectReference) can reach the export.
        var sample = GodotSampleTests.FindSampleDirectory();
        var project = Path.Combine(Root, "samples", "Sample.Godot");
        CopyFiles(sample, project);
        CopyFiles(Path.Combine(sample, "..", "Shared"), Path.Combine(Root, "samples", "Shared"));

        var packages = Path.GetFullPath(Environment.GetEnvironmentVariable(GodotExportFactAttribute.PackagesVariable)!);
        const string packageId = "SkiaGameRendering.Godot";
        var version = Path.GetFileNameWithoutExtension(Assert.Single(Directory.GetFiles(packages, packageId + ".*.nupkg")))[(packageId.Length + 1)..];

        const string projectReference = """<ProjectReference Include="..\..\src\SkiaGameRendering.Godot\SkiaGameRendering.Godot.csproj" />""";
        var csproj = Path.Combine(project, "Sample.Godot.csproj");
        var csprojText = File.ReadAllText(csproj);
        Assert.Contains(projectReference, csprojText);
        File.WriteAllText(csproj, csprojText.Replace(projectReference, $"""<PackageReference Include="{packageId}" Version="{version}" />"""));
        File.WriteAllText(Path.Combine(project, "Sample.Godot.slnx"), """<Solution><Project Path="Sample.Godot.csproj" /></Solution>""");
        File.WriteAllText(Path.Combine(project, "nuget.config"), $"""
            <configuration>
              <packageSources>
                <clear />
                <add key="local" value="{packages}" />
                <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
              </packageSources>
            </configuration>
            """);

        // Godot exports a macOS app with the extension it is given; the others are a plain executable.
        // codesign=3 is Xcode codesign, the default on a Mac. Godot 4.7.2's built-in signer (1) writes entitlements
        // that make macOS kill the game at launch: https://github.com/godotengine/godot/issues/124317
        var (platform, fileName, options) =
            OperatingSystem.IsWindows() ? ("Windows Desktop", "Game.exe", "binary_format/architecture=\"x86_64\"\ndebug/export_console_wrapper=2") :
            OperatingSystem.IsMacOS() ? ("macOS", "Game.app", "binary_format/architecture=\"universal\"\napplication/bundle_identifier=\"com.example.game\"\ncodesign/codesign=3") :
            ("Linux", "Game.x86_64", "binary_format/architecture=\"x86_64\"");
        File.WriteAllText(Path.Combine(project, "export_presets.cfg"), $"""
            [preset.0]
            name="Release"
            platform="{platform}"
            runnable=true
            export_filter="all_resources"
            include_filter=""
            exclude_filter=""
            export_path=""

            [preset.0.options]
            {options}
            """);
        // Godot refuses a universal macOS export without this project setting.
        if (OperatingSystem.IsMacOS())
            File.AppendAllText(Path.Combine(project, "project.godot"), "\ntextures/vram_compression/import_etc2_astc=true\n");

        var exportDir = Path.Combine(Root, "export");
        Directory.CreateDirectory(exportDir);
        var exported = Path.Combine(exportDir, fileName);
        var startInfo = new ProcessStartInfo(Environment.GetEnvironmentVariable(GodotBinaryFactAttribute.EnvironmentVariable)!);
        foreach (var arg in new[] { "--headless", "--path", project, "--export-release", "Release", exported })
            startInfo.ArgumentList.Add(arg);
        // Build servers outlive Godot and can hold its output pipe open, which would hang the read.
        startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        startInfo.Environment["UseSharedCompilation"] = "false";
        // Set by `dotnet test` for this test's own build; they must not steer the game's.
        startInfo.Environment.Remove("MSBuildSDKsPath");
        startInfo.Environment.Remove("MSBuildExtensionsPath");
        startInfo.Environment.Remove("MSBUILD_EXE_PATH");
        var (exitCode, output) = GodotSampleTests.Run(startInfo);
        Assert.True(exitCode == 0, $"The export exited with {exitCode}.\n{output}");

        if (OperatingSystem.IsMacOS())
            exported = Directory.Exists(exported) ? Assert.Single(Directory.GetFiles(Path.Combine(exported, "Contents", "MacOS"))) : exported;
        else if (OperatingSystem.IsWindows())
            exported = Path.ChangeExtension(exported, ".console.exe"); // the wrapper forwards the game's output
        Assert.True(File.Exists(exported), $"The export did not produce {exported}.\n{output}");
        return exported;
    }

    static void CopyFiles(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
            Directory.Delete(Root, recursive: true);
    }
}
