using System.Text.Json;

namespace RhinoSceneFlow.Plugin;

internal static class RenderProviderPreference
{
    private static string Pathname => Path.Combine(InstallationContext.ProductData, "render-provider.json");

    internal static string Read()
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Pathname));
            return document.RootElement.GetProperty("provider").GetString() == "nano" ? "nano" : "gpt";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return "gpt";
        }
    }

    internal static void Write(string provider)
    {
        Directory.CreateDirectory(InstallationContext.ProductData);
        var temporary = Pathname + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new { provider }));
            File.Move(temporary, Pathname, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
