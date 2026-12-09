namespace RhinoSceneFlow.Core;

public enum SceneLightKind { Directional, Point, Spot, Linear, Rectangular }

/// <summary>One enabled light in world coordinates. No Rhino SDK state is used during tracing.</summary>
public sealed record SceneLight(SceneLightKind Kind, Vec3 Location, Vec3 Direction, Vec3 Length, Vec3 Width,
    Rgb Color, double Intensity, double ShadowIntensity, Vec3 Attenuation, double SpotAngle, double HotSpot);

public static class SceneLighting
{
    private static readonly double[] AreaOffsets = [0.2113248654, 0.7886751346];

    public sealed class Renderer
    {
        private readonly SceneLight[] lights;
        private readonly PlantOccluders receivers;
        private readonly PlantOccluders casters;
        private readonly double bias;

        public Renderer(IReadOnlyList<SceneLight> lights, IReadOnlyList<WorldTriangle> triangles, Vec3 origin, double bias, CancellationToken token)
        {
            this.lights = lights.ToArray();
            this.bias = bias;
            receivers = new(triangles, origin, token, retainSurfaces: true);
            casters = triangles.All(t => t.CastsShadows) ? receivers : new(triangles.Where(t => t.CastsShadows), origin, token);
        }

        public (byte[] Lighting, byte[] Shadows, byte[] PlantShadows) Render(int width, int height, CameraProjection camera,
            IReadOnlyList<PlantBillboard> plants, BillboardSettings settings, bool shadows, CancellationToken token)
        {
            var lighting = new byte[checked(width * height * 4)];
            var shadow = new byte[shadows ? checked(width * height) : 0];
            var plantShadow = new byte[shadows && plants.Count > 0 ? checked(width * height) : 0];
            var foliage = plants.Select(p =>
            {
                var axes = p.Axes(camera, settings);
                return (Plant: p, axes.Right, axes.Up, Normal: axes.Right.Cross(axes.Up).Unit);
            }).ToArray();
            if (lights.Length == 0) return (lighting, shadow, plantShadow);
            Parallel.For(0, height, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = 8 }, y =>
            {
                for (int x = 0; x < width; x++)
                {
                    if ((x & 63) == 0) token.ThrowIfCancellationRequested();
                    Vec3 rgb = default;
                    double darkness = 0, cutoutDarkness = 0;
                    for (int sample = 0; sample < 4; sample++)
                    {
                        double u = (x + (sample % 2 + .5) / 2) / width;
                        double v = 1 - (y + (sample / 2 + .5) / 2) / height;
                        var near = camera.At(u, v, camera.Near);
                        var delta = camera.At(u, v, camera.Far) - near;
                        var viewRay = delta.Unit;
                        if (!receivers.TryHit(near, viewRay, delta.Length, out double d, out var normal, out bool receives)) continue;
                        var point = near + viewRay * d;
                        if (normal.Dot(viewRay) > 0) normal *= -1;
                        double available = 0, lost = 0, cutoutLost = 0;
                        foreach (var light in lights)
                        {
                            int count = light.Kind == SceneLightKind.Rectangular ? 4 : light.Kind == SceneLightKind.Linear ? 2 : 1;
                            for (int source = 0; source < count; source++)
                            {
                                var emitter = light.Location;
                                if (count > 1) emitter += light.Length * AreaOffsets[source % 2];
                                if (count == 4) emitter += light.Width * AreaOffsets[source / 2];
                                var displacement = emitter - point;
                                double distance = light.Kind == SceneLightKind.Directional ? double.PositiveInfinity : displacement.Length;
                                if (distance <= bias * 2) continue;
                                var direction = light.Kind == SceneLightKind.Directional ? light.Direction * -1 : displacement / distance;
                                double intensity = Incident(light, direction, distance) * Math.Max(0, normal.Dot(direction)) / count;
                                if (intensity <= 1.0 / 4096) continue;
                                double transmitted = 1, open = 1;
                                if (receives && light.ShadowIntensity > 0)
                                {
                                    var start = point + direction * bias;
                                    double range = distance - 2 * bias;
                                    if (double.IsFinite(casters.Distance(start, direction, range))) transmitted = 0;
                                    open = transmitted;
                                    if (transmitted > 0) foreach (var card in foliage)
                                    {
                                        double denominator = direction.Dot(card.Normal);
                                        if (Math.Abs(denominator) < 1e-12) continue;
                                        double hit = (card.Plant.Anchor - start).Dot(card.Normal) / denominator;
                                        if (hit <= bias || hit >= range) continue;
                                        var offset = start + direction * hit - card.Plant.Anchor;
                                        double texU = offset.Dot(card.Right) / card.Plant.Width + card.Plant.PivotU;
                                        double texV = offset.Dot(card.Up) / card.Plant.Height + card.Plant.AnchorV;
                                        if (texU is < 0 or > 1 || texV is < 0 or > 1) continue;
                                        transmitted *= 1 - card.Plant.Image.Sample(card.Plant.Mirror ? 1 - texU : texU, texV).A;
                                    }
                                }
                                double obscured = intensity * (1 - transmitted) * light.ShadowIntensity;
                                available += intensity;
                                lost += intensity * (1 - open) * light.ShadowIntensity;
                                cutoutLost += intensity * (open - transmitted) * light.ShadowIntensity;
                                rgb += new Vec3(light.Color.R, light.Color.G, light.Color.B) * ((intensity - obscured) / (4 * 255));
                            }
                        }
                        darkness += lost / Math.Max(1, available) / 4;
                        cutoutDarkness += cutoutLost / Math.Max(1, available) / 4;
                    }
                    int pixel = y * width + x, rgba = pixel * 4;
                    double level = Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z));
                    if (level > 0)
                    {
                        lighting[rgba] = ToByte(rgb.X / level);
                        lighting[rgba + 1] = ToByte(rgb.Y / level);
                        lighting[rgba + 2] = ToByte(rgb.Z / level);
                        lighting[rgba + 3] = ToByte(level);
                    }
                    if (shadows) shadow[pixel] = ToByte(darkness);
                    if (plantShadow.Length > 0) plantShadow[pixel] = darkness < 1 ? ToByte(cutoutDarkness / (1 - darkness)) : (byte)0;
                }
            });
            return (lighting, shadow, plantShadow);
        }

        private static double Incident(SceneLight light, Vec3 direction, double distance)
        {
            if (light.Kind == SceneLightKind.Directional) return light.Intensity;
            var coefficients = light.Attenuation;
            double denominator = coefficients.X + distance * (coefficients.Y + distance * coefficients.Z);
            if (denominator <= 0) return 0;
            double intensity = Math.Min(64, light.Intensity / denominator);
            if (light.Kind == SceneLightKind.Rectangular) return intensity * Math.Max(0, -light.Direction.Dot(direction));
            if (light.Kind != SceneLightKind.Spot) return intensity;
            double cosine = -light.Direction.Dot(direction);
            double edge = Math.Cos(light.SpotAngle);
            double center = Math.Cos(light.SpotAngle * Math.Clamp(light.HotSpot, 0, 1));
            return cosine <= edge ? 0 : intensity * Math.Clamp((cosine - edge) / Math.Max(1e-12, center - edge), 0, 1);
        }

        private static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value * 255), 0, 255);
    }
}
