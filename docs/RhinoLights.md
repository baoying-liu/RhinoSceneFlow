# Rhino lights in SceneFlow

In Rhino's **Lights** panel or the selected light's **Properties**, use the light
on/off switch and **Shadow intensity** slider. Set shadow intensity to 0 to keep
the lighting contribution while suppressing its SceneFlow projection. Geometry
also has its own **Casts shadows** and **Receives shadows** properties. The PSD
artificial-light calculation uses both properties on model geometry. See the
[Rhino light properties](https://docs.mcneel.com/rhino/8/help/en-us/commands/lights.htm).

In **PSD · View export**, add the **Rhino Lights** channel to a view. It captures
the color and strength of the direct artificial illumination on visible model
surfaces. The default layer is hidden with Screen blend and gets its own eye,
export, blend, and opacity controls. The separate **Shadow** pass adds native
artificial-light occlusion to its solar mask. With no supported light objects in
the document, the existing fallback sun remains available for old workflows.

AI Studio can use **Rhino Lights** as a separate color and placement reference.
Enable participation on the right side of the PSD controls if the pass was
hidden on import. The PSD eye controls the composite; guide participation
controls whether the direct-light information accompanies generation.

World and camera-space directional, point and spot lights are evaluated on the
mesh. Linear and rectangular emitters are sampled with two and four rays per
surface sample. The guide approximates direct light, omits global illumination,
reflections, emissive-material light transport, and custom renderer light
objects, and cannot reproduce a renderer's photometric result. SceneFlow
billboard cutouts can cast alpha shadows, but the direct light guide is evaluated
on model surfaces. Standalone legacy shadow commands remain directional.
