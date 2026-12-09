# SceneFlow cutouts and Rhino lights implementation plan

Use the existing chat and asset placement workflow. Adding a separate chat would duplicate reference upload and job tracking. Put People and Other in an explicit selector within the existing workflow and share the billboard geometry with plants.

- [x] Route People and Other through the existing image job. Preserve the selected category and accept image references. Save transparent images and place sized billboards facing the current camera. Verify the shared calculations and the ChatKit protocol with fixtures.
- [x] Read enabled Rhino lights in the shared plug-in, keeping ray tests and raster math in the portable Core. Keep the shadow mask and lighting contribution as distinct layers. Verify On/Off, shadow intensity, and occlusion with analytic geometry.
- [x] Connect the lights contribution to Studio as an optional aligned reference. Verify PSD decoding, visibility and AI participation independently, and record the inputs to a test generation request.
- [ ] Build and run affected tests. Deploy only to Windows sandbox B through management MCP and validate via the original Platform. Keep Mac portability in shared source and report runtime verification by platform.
