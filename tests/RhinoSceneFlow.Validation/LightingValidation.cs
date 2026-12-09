using RhinoSceneFlow.Core;

internal static class LightingValidation
{
    internal static void Run()
    {
        const int size = 48;
        var camera = new CameraProjection(new(0, 0, 10), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), -3, 3, -3, 3, 1, 30, true);
        WorldTriangle[] ground = [new(new(-3, -3, 0), new(3, -3, 0), new(3, 3, 0)), new(new(-3, -3, 0), new(3, 3, 0), new(-3, 3, 0))];
        var blocker = new WorldTriangle(new(0, -2, 0), new(0, 2, 0), new(0, 0, 4));
        var light = new SceneLight(SceneLightKind.Point, new(-2, 0, 4), default, default, default,
            new(255, 120, 60), 1, 1, new(1, 0, 0), 0, 0);
        var blocked = Render(light);
        var noShadow = Render(light with { ShadowIntensity = 0 });
        var noCaster = Render(light, blocker with { CastsShadows = false });
        int right = 24 * size + 31, left = 24 * size + 16;
        Require(blocked.Shadows[right] > 120 && blocked.Shadows[left] == 0, "Point light casts a bounded mesh shadow.");
        Require(blocked.Lighting[right * 4 + 3] == 0 && blocked.Lighting[left * 4 + 3] > 100, "Direct lighting respects occlusion.");
        Require(noShadow.Shadows.All(a => a == 0) && noShadow.Lighting[right * 4 + 3] > 100, "Zero intensity disables shadow, not illumination.");
        Require(noCaster.Shadows.All(a => a == 0) && noCaster.Lighting.SequenceEqual(noShadow.Lighting), "Caster flag excludes geometry only from light rays.");
        Require(blocked.Lighting[left * 4] == 255 && blocked.Lighting[left * 4 + 1] == 120, "Guide preserves light color.");
        var cone = Render(light with { Kind = SceneLightKind.Spot, Direction = new(0, 0, -1), SpotAngle = .35, HotSpot = .7 });
        Require(cone.Lighting[right * 4 + 3] == 0 && cone.Lighting[left * 4 + 3] > 0, "Spotlight respects its cone.");
        var directional = Render(light with { Kind = SceneLightKind.Directional, Direction = new Vec3(1, 0, -1).Unit });
        Require(directional.Shadows[right] > 120 && directional.Shadows[left] == 0, "Directional shadows trace an infinite segment.");
        var beyond = blocker with { A = new(-3, -2, 6), B = new(-3, 2, 6), C = new(-3, 0, 9) };
        Require(Render(light, beyond).Shadows.All(a => a == 0), "Geometry beyond a point light cannot cast its shadow.");
        var union = new ShadowMaskTile(1, 1, null, [128], [128]);
        Require(union.LayerAlpha(0, 0, 0) == 192, "Independent alpha masks composite without summing to black.");
        Console.WriteLine("PASS: directional, point and spot Rhino light passes, shadow control, bounded rays and PSD alpha union.");

        (byte[] Lighting, byte[] Shadows, byte[] PlantShadows) Render(SceneLight source, WorldTriangle? occluder = null)
        {
            var renderer = new SceneLighting.Renderer([source], [.. ground, occluder ?? blocker], camera.Origin, 1e-7, default);
            return renderer.Render(size, size, camera, [], new BillboardSettings(), true, default);
        }
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
