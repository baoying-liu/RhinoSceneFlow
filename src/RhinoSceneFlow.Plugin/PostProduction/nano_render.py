"""Nano Banana worker. The Studio process owns and can cancel this child."""
from pathlib import Path
import hashlib
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))

from PIL import Image
from project import read_json, write_json
from render_provider import MAPS, gemini_key, generate


def render(folder):
    request = read_json(folder / 'nano-request.json')
    images, receipt = generate(request['prompt'], [Path(p) for p in request['images']],
                               request['size'], request['thinking'])
    target = folder / 'generated.png'
    images[0].save(target)
    with target.open('rb') as file:
        receipt['sha256'] = hashlib.file_digest(file, 'sha256').hexdigest()
    write_json(folder / 'image-job' / 'receipt.json', receipt)


def layered_psd(source, target, size, thinking, api_key):
    from psd_tools import PSDImage
    from psd_tools.api.layers import Group, PixelLayer

    images, receipt = generate(
        'Decompose this architectural image into four registered full-canvas layers. '
        'Return separate images in this order: inpainted background and ground, architecture, '
        'vegetation, people and foreground objects. Preserve every element position and size. '
        'Return transparent foreground layers, with no labels or contact sheets.',
        [source], size, thinking, max_images=6, lossless=True, api_key=api_key)
    if len(images) < 3 or any(image.getchannel('A').getextrema()[0] == 255 for image in images[1:]):
        raise ValueError('Nano Banana did not return usable transparent PSD layers')
    with Image.open(source) as original:
        psd = PSDImage.new('RGBA', original.size)
        group = Group.new(name='Nano Banana decomposition', parent=psd)
        for index, image in enumerate(images):
            layer = image.resize(original.size, Image.Resampling.LANCZOS)
            group.append(PixelLayer.frompil(layer, psd, 'Background' if index == 0 else f'Foreground {index}'))
        # Open to the exact render. Enable the group and hide the render to edit the layers.
        group.visible = False
        psd.append(PixelLayer.frompil(original.convert('RGBA'), psd, 'Final render'))
        psd.save(target)
    return receipt


def passes(folder):
    request = read_json(folder / 'nano-request.json')
    requested = request['passes']
    if not requested:
        return
    source = folder / 'result.png'
    size, thinking = request['size'], request['thinking']
    outputs, receipts, errors = {}, {}, {}
    result = folder / 'nano-passes.json'
    try:
        api_key = gemini_key()
    except (ValueError, OSError) as error:
        write_json(result, {'outputs': outputs, 'receipts': receipts,
                            'errors': dict.fromkeys(requested, str(error))})
        return
    for key in requested:
        try:
            if key == 'psd':
                name = 'psd.psd'
                receipts[key] = layered_psd(source, folder / name, size, thinking, api_key)
            else:
                name = f'{key}.png'
                _, prompt = MAPS[key]
                images, receipts[key] = generate(prompt, [source], size, thinking, lossless=True, api_key=api_key)
                with Image.open(source) as original:
                    sampler = Image.Resampling.NEAREST if key == 'segmentation' else Image.Resampling.BILINEAR
                    images[0].convert('RGB').resize(original.size, sampler).save(folder / name)
            outputs[key] = name
        except (ValueError, OSError) as error:
            errors[key] = str(error)
        write_json(result, {'outputs': outputs, 'receipts': receipts, 'errors': errors})


if __name__ == '__main__':
    {'render': render, 'passes': passes}[sys.argv[1]](Path(sys.argv[2]))
