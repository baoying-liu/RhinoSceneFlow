"""Check layered PSDs produced by Test-CutoutsLightingRhino.py using psd-tools."""
import sys
from pathlib import Path

from psd_tools import PSDImage


def layer_alpha(scenario, name):
    paths = sorted((root / scenario).glob('*.psd'), key=lambda path: path.stat().st_mtime_ns)
    assert paths, 'No PSD found for ' + scenario
    document = PSDImage.open(paths[-1])
    matched = [layer for layer in document.descendants() if layer.name == name and not layer.is_group()]
    assert len(matched) <= 1, (scenario, name, len(matched))
    if not matched:
        return 0, None, document
    layer = matched[0]
    pixels = layer.topil()
    if pixels is None:
        return 0, layer, document
    alpha = pixels.convert('RGBA').getchannel('A')
    return sum(value * count for value, count in enumerate(alpha.histogram())), layer, document


root = Path(sys.argv[1])
on, light_layer, psd = layer_alpha('on', 'Rhino Lights')
unshadowed, _, _ = layer_alpha('without-shadow', 'Rhino Lights')
off, _, _ = layer_alpha('off', 'Rhino Lights')
assert 0 < on < unshadowed and not off, (on, unshadowed, off)
assert not light_layer.visible, 'Rhino Lights should be hidden in the saved PSD.'
with_shadow, _, _ = layer_alpha('on', 'Shadow')
without_shadow, _, _ = layer_alpha('without-shadow', 'Shadow')
off_shadow, _, _ = layer_alpha('off', 'Shadow')
assert with_shadow > without_shadow == off_shadow == 0, (with_shadow, without_shadow, off_shadow)
names = [layer.name for layer in psd.descendants()]
assert any('people' in name.lower() for name in names), names
assert any('other' in name.lower() for name in names), names
print('Verified Rhino light on/off, cast shadow strength, hidden lighting guide and cutout PSD layers.')
