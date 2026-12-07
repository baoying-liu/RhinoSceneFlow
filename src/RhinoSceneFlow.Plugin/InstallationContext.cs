using System.Diagnostics;
using System.Text.Json;

namespace RhinoSceneFlow.Plugin;

internal static class InstallationContext
{
    internal static string DirectoryPath => Path.GetDirectoryName(typeof(InstallationContext).Assembly.Location)!;
    internal static bool Sandbox { get; } = DetectSandbox();
    internal static bool Managed => !Sandbox && File.Exists(Path.Combine(DirectoryPath, "installation.json"));
    internal static string ProductData => OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "RhinoSceneFlow")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RhinoSceneFlow");
    // Keep existing development boards intact; a formal install gets its own backend and runtime.
    internal static string StudioData => Path.Combine(ProductData, Managed ? "production/postproduction" : "postproduction");
    internal static string ReleaseData => Path.Combine(ProductData, Sandbox ? "sandbox-release" : "production/release");
    internal static string Python => OperatingSystem.IsMacOS()
        ? Environment.GetEnvironmentVariable("RHINOSCENEFLOW_CHATKIT_PYTHON") ?? Path.Combine(ProductData, "chatkit-runtime", "bin", "python")
        : Managed
            ? Path.Combine(DirectoryPath, "Runtime", "Scripts", "python.exe")
            : Environment.GetEnvironmentVariable("RHINOSCENEFLOW_CHATKIT_PYTHON") ?? Path.Combine(ProductData, "chatkit-runtime", "Scripts", "python.exe");
    internal static async Task OpenBrowserAsync(string url)
    {
        if (!OperatingSystem.IsMacOS())
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
            return;
        }
        var info = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false, RedirectStandardError = true };
        info.ArgumentList.Add(url);
        using var process = Process.Start(info) ?? throw new IOException("Could not start the default browser.");
        // The URL contains a session token. Do not expose Launch Services diagnostics.
        await Task.WhenAll(process.StandardError.ReadToEndAsync(), process.WaitForExitAsync());
        if (process.ExitCode != 0) throw new IOException("Could not open the default browser.");
    }
    private static bool DetectSandbox()
    {
        var path = Path.GetFullPath(typeof(InstallationContext).Assembly.Location);
        if (path.StartsWith(Path.Combine(Path.GetDirectoryName(ProductData)!, "RhinoDevSandbox") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return true;
        if (!OperatingSystem.IsWindows()) return false;
        try { return Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Any(m => m.ModuleName.Equals("RhinoDevSandbox.Registry64.dll", StringComparison.OrdinalIgnoreCase)); }
        catch (System.ComponentModel.Win32Exception) { return true; } // fail closed: never start production maintenance in an unidentified host
    }
    internal static string PublisherThumbprint
    {
        get
        {
            if (!Managed) return "";
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(DirectoryPath, "installation.json")));
            return json.RootElement.TryGetProperty("publisherThumbprint", out var pin) ? pin.GetString() ?? "" : "";
        }
    }
}
