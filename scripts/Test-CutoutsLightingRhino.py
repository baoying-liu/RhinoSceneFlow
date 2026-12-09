"""Exercise the combined PSD workflow in a fresh Windows sandbox B document."""
import json
import os

import Rhino
import System
import clr

clr.AddReference('RhinoSceneFlow.Plugin')
from RhinoSceneFlow.Plugin import McpApi
from System.Drawing import Bitmap, Color
from System.Drawing.Imaging import ImageFormat

assert System.Diagnostics.Process.GetCurrentProcess().Id == EXPECTED_PID
doc = Rhino.RhinoDoc.ActiveDoc
assert not list(doc.Objects) and not doc.Modified, 'Start on a clean sandbox B document.'
doc.ModelUnitSystem = Rhino.UnitSystem.Meters
folder = os.path.join(OUTPUT_DIR, 'cutouts-lighting')
if not os.path.isdir(folder):
    os.makedirs(folder)


def api(operation, **values):
    result = json.loads(McpApi.Execute(json.dumps(dict(
        apiVersion=1, operation=operation, document=int(doc.RuntimeSerialNumber), **values))))
    assert result['ok'], result
    return result['result']


g = Rhino.Geometry
point = g.Point3d
doc.Lights.Sun.Enabled = False
for low, high in [((-6, -6, -.25), (6, 6, 0)), ((-.8, -.5, 0), (.8, .5, 2.5))]:
    doc.Objects.AddBrep(g.BoundingBox(point(*low), point(*high)).ToBrep())

light = g.Light()
light.LightStyle = g.LightStyle.WorldPoint
light.Location = point(-2.5, -2, 4)
light.Diffuse = Color.FromArgb(255, 135, 60)
light.Intensity = 1.5
light.ShadowIntensity = 1
light.IsEnabled = True
light_index = doc.Lights.Add(light)
assert light_index >= 0

original_library = api('material_library')['directory']
cutouts = []
try:
    api('material_configure', directory=os.path.join(folder, 'fixture-library'))
    for index, kind in enumerate(('people', 'other')):
        png = os.path.join(folder, kind + '.png')
        bitmap = Bitmap(26, 52)
        try:
            for y in range(2, 51):
                for x in range(8 if y < 15 else 4, 18 if y < 15 else 22):
                    bitmap.SetPixel(x, y, Color.FromArgb(255, 40, 145, 210))
            bitmap.Save(png, ImageFormat.Png)
        finally:
            bitmap.Dispose()
        asset = api('cutout_import', asset=dict(name='Fixture ' + kind, heightMeters=1.75,
                    cutout=dict(kind=kind)), path=png)
        cutouts.append(api('cutout_place', assetId=asset['id'], points=[[2 + index, 0, 0]], scale=1, mirror=False))
    instances = api('cutout_instances')
finally:
    api('material_configure', directory=original_library)

viewport = doc.Views.ActiveView.ActiveViewport
viewport.SetCameraLocations(point(0, 0, 0.8), point(8, -12, 9))
viewport.ZoomBoundingBox(doc.Objects.BoundingBoxVisible)
view = api('workbench_create_view', name='Cutouts and Rhino lights')['viewId']
api('configure_view', viewId=view, settings=dict(width=512, height=384, layers=[
    dict(kind='plants'), dict(kind='lighting', visible=False), dict(kind='shadow'),
    dict(kind='color', textureGrouping='all')]))

def update_light(enabled, shadow):
    update = g.Light()
    update.LightStyle = light.LightStyle
    update.Location = light.Location
    update.Diffuse = light.Diffuse
    update.Intensity = light.Intensity
    update.IsEnabled = enabled
    update.ShadowIntensity = shadow
    assert doc.Lights.Modify(light_index, update)


exports = {}
for scenario, enabled, strength in [('on', True, 1), ('without-shadow', True, 0), ('off', False, 0)]:
    update_light(enabled, strength)
    before = (doc.Modified, str(viewport.CameraLocation), str(viewport.CameraDirection),
              [(str(obj.Id), int(obj.Geometry.DataCRC(0))) for obj in doc.Objects])
    exports[scenario] = api('export_workbench', views=[view], directory=os.path.join(folder, scenario), collision='number')
    assert before == (doc.Modified, str(viewport.CameraLocation), str(viewport.CameraDirection),
                      [(str(obj.Id), int(obj.Geometry.DataCRC(0))) for obj in doc.Objects]), 'Export changed the model.'

receipt = dict(pid=EXPECTED_PID, view=view, cutouts=cutouts, instances=instances, exports=exports)
with open(os.path.join(folder, 'receipt.json'), 'w') as stream:
    json.dump(receipt, stream, indent=2)
print('CHECK:' + json.dumps(receipt))
