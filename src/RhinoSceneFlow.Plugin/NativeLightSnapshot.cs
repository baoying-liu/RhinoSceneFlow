using Rhino;
using Rhino.Geometry;
using RhinoSceneFlow.Core;

namespace RhinoSceneFlow.Plugin;

/// <summary>Copies Rhino light settings on the UI thread, using the export camera for camera-space lights.</summary>
internal sealed record NativeLightSnapshot(bool HasDocumentLights, SceneLight[] Active)
{
    internal static NativeLightSnapshot Read(RhinoDoc doc, CameraProjection camera)
    {
        bool hasLights = false;
        var active = new List<SceneLight>();
        using var render = doc.RenderSettings;
        bool renderHidden = render.UseHiddenLights;
        foreach (var obj in doc.Lights)
        {
            if (obj.IsDeleted) continue;
            var light = obj.LightGeometry;
            var kind = light.LightStyle switch
            {
                LightStyle.CameraDirectional or LightStyle.WorldDirectional => SceneLightKind.Directional,
                LightStyle.CameraPoint or LightStyle.WorldPoint => SceneLightKind.Point,
                LightStyle.CameraSpot or LightStyle.WorldSpot => SceneLightKind.Spot,
                LightStyle.WorldLinear => SceneLightKind.Linear,
                LightStyle.WorldRectangular => SceneLightKind.Rectangular,
                _ => (SceneLightKind?)null
            };
            if (kind == null) continue;
            hasLights = true;
            if (!light.IsEnabled || !renderHidden && (obj.IsHidden || !obj.Attributes.Visible || !VisibleLayer(obj.Attributes.LayerIndex))) continue;
            bool relative = light.LightStyle is LightStyle.CameraDirectional or LightStyle.CameraPoint or LightStyle.CameraSpot;
            Vec3 Convert(double x, double y, double z) => relative ? camera.Right * x + camera.Up * y + camera.Back * z : new(x, y, z);
            var direction = Convert(light.Direction.X, light.Direction.Y, light.Direction.Z);
            if (kind is SceneLightKind.Directional or SceneLightKind.Spot or SceneLightKind.Rectangular && direction.Length <= 1e-12) continue;
            var position = Convert(light.Location.X, light.Location.Y, light.Location.Z);
            if (relative) position += camera.Origin;
            var length = Convert(light.Length.X, light.Length.Y, light.Length.Z);
            var width = Convert(light.Width.X, light.Width.Y, light.Width.Z);
            var attenuation = light.AttenuationVector;
            var color = light.Diffuse;
            if (!double.IsFinite(light.Intensity) || light.Intensity <= 0) continue;
            active.Add(new(kind.Value, position, direction.Length > 0 ? direction.Unit : default, length, width,
                new(color.R, color.G, color.B), Math.Min(64, light.Intensity), Math.Clamp(light.ShadowIntensity, 0, 1),
                new(attenuation.X, attenuation.Y, attenuation.Z), light.SpotAngleRadians, light.HotSpot));
        }
        return new(hasLights, active.ToArray());

        bool VisibleLayer(int index)
        {
            for (var layer = doc.Layers.FindIndex(index); layer != null; layer = doc.Layers.FindId(layer.ParentLayerId))
            {
                if (layer.IsDeleted || !layer.IsVisible) return false;
                if (layer.ParentLayerId == Guid.Empty) break;
            }
            return true;
        }
    }
}
