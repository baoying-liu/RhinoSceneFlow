namespace RhinoSceneFlow.Core;

public sealed class CutoutIdentity
{
    public string Kind { get; set; } = "other";
    public double AnchorU { get; set; } = .5;

    public void Validate()
    {
        if (Kind is not ("people" or "other") || !double.IsFinite(AnchorU) || AnchorU < 0 || AnchorU > 1)
            throw new ArgumentException("Invalid cutout category or anchor.");
    }
}
