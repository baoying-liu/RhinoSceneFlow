"""Server-side render preferences and Nano Banana 3 requests."""
import base64
import ctypes
from ctypes import wintypes
import io
import json
import math
import os
from pathlib import Path
import subprocess
import sys
import urllib.error
import urllib.request

from project import read_json, write_json

MODEL = 'gemini-nano-banana-3'
PROVIDERS = ('gpt', 'nano')
KEYCHAIN_TIMEOUT = 60
# The security CLI returns the low byte of the Keychain OSStatus as its exit code.
KEYCHAIN_ITEM_NOT_FOUND = -25300 & 0xff
KEYCHAIN_ACCESS_DENIED = {-128 & 0xff, -25293 & 0xff}
MAPS = {
    'depth': ('Depth', 'Return only a pixel-aligned relative depth map. Use equal red, green and blue values, with nearer visible surfaces brighter, distant surfaces darker and sky black. Preserve the exact frame and object boundaries. No legend or labels.'),
    'normals': ('Surface normals', 'Return only a pixel-aligned camera-space surface normal map, with +X right, +Y up and +Z toward the viewer. Encode R=(1-X)*127.5, G=(1+Y)*127.5, B=(1+Z)*127.5. Exclude lighting and textures. Preserve the exact frame. No legend or labels.'),
    'segmentation': ('Segmentation', 'Return only a pixel-aligned instance segmentation map. Use distinct solid colors for buildings, vegetation, people, ground and background. No gradients, legend or labels.'),
}
# Keep perspective and layout by choosing the supported aspect closest to the input.
RATIOS = ('1:1','1:4','1:8','2:3','3:2','3:4','4:1','4:3','4:5','5:4','8:1','9:16','16:9','21:9')


def product_path():
    if sys.platform == 'win32':
        return Path(os.environ['LOCALAPPDATA']) / 'RhinoSceneFlow'
    return Path.home() / 'Library' / 'Application Support' / 'RhinoSceneFlow'


def preferred_provider(value=None):
    path = product_path() / 'render-provider.json'
    if value is not None:
        if value not in PROVIDERS:
            raise ValueError('Unknown render provider')
        path.parent.mkdir(parents=True, exist_ok=True)
        write_json(path, {'provider': value})
    try:
        provider = read_json(path).get('provider') if path.is_file() else None
    except (ValueError, OSError):
        provider = None
    return provider if provider in PROVIDERS else 'gpt'


def mac_gemini_key():
    try:
        result = subprocess.run(
            ['/usr/bin/security', 'find-generic-password', '-s', 'RhinoSceneFlow Gemini API', '-w'],
            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=KEYCHAIN_TIMEOUT)
    except subprocess.TimeoutExpired:
        raise ValueError(f'macOS Keychain authorization timed out after {KEYCHAIN_TIMEOUT} seconds. '
                         'Retry generation and choose Allow in the Keychain prompt.') from None
    except OSError:
        raise ValueError('Could not open macOS Keychain to read the Gemini API key. Retry generation.') from None
    if result.returncode == KEYCHAIN_ITEM_NOT_FOUND:
        raise ValueError('Save a Gemini API key in Rhino Settings → Connections and updates before using Nano Banana 3.')
    if result.returncode in KEYCHAIN_ACCESS_DENIED:
        raise ValueError('macOS Keychain access to the Gemini API key was denied. '
                         'Retry generation and choose Allow in the Keychain prompt.')
    if result.returncode:
        raise ValueError('macOS Keychain could not unlock the saved Gemini API key. '
                         'Unlock your login Keychain, then retry generation and choose Allow if prompted.')
    try:
        key = result.stdout.decode('utf-8').strip()
    except UnicodeDecodeError:
        key = ''
    if not key:
        raise ValueError('The Gemini API key in macOS Keychain is unreadable. '
                         'Save it again in Rhino Settings → Connections and updates.')
    return key


def gemini_key():
    key = os.environ.get('GEMINI_API_KEY')
    if key:
        return key
    if sys.platform == 'darwin':
        return mac_gemini_key()
    if sys.platform == 'win32':
        path = product_path() / 'credentials' / 'gemini-api-key.dpapi'
        if path.is_file():
            class Blob(ctypes.Structure):
                _fields_ = [('size', wintypes.DWORD), ('data', ctypes.c_void_p)]

            raw = bytes.fromhex(path.read_text(encoding='ascii').strip())
            buf = ctypes.create_string_buffer(raw)
            source = Blob(len(raw), ctypes.addressof(buf))
            output = Blob()
            decrypt = ctypes.windll.crypt32.CryptUnprotectData
            decrypt.argtypes = [ctypes.POINTER(Blob), ctypes.c_void_p, ctypes.c_void_p,
                                ctypes.c_void_p, ctypes.c_void_p, wintypes.DWORD, ctypes.POINTER(Blob)]
            free = ctypes.windll.kernel32.LocalFree
            free.argtypes = [ctypes.c_void_p]
            free.restype = ctypes.c_void_p
            if not decrypt(ctypes.byref(source), None, None, None, None, 1, ctypes.byref(output)):
                raise ValueError('Windows could not unlock the saved Gemini API key')
            try:
                return ctypes.string_at(output.data, output.size).decode('utf-16-le').strip()
            finally:
                ctypes.memset(output.data, 0, output.size)
                free(output.data)
    raise ValueError('Set up a Gemini API key for this computer before using Nano Banana 3')


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def generate(prompt, paths, size, thinking, max_images=1, lossless=False, *, api_key=None):
    from PIL import Image

    parts = [{'type': 'text', 'text': prompt}] if lossless else [{'text': prompt}]
    with Image.open(paths[0]) as first:
        width, height = first.size
    # Preserve arbitrary source crops by fitting and removing deterministic padding.
    ratio_text = min(RATIOS, key=lambda ratio: abs(math.log((width / height) /
                     (int(ratio.split(':')[0]) / int(ratio.split(':')[1])))))
    a, b = map(int, ratio_text.split(':'))
    framing = abs((width / height) / (a / b)-1) > .015
    for index, path in enumerate(paths):
        with Image.open(path) as source:
            photo = source.convert('RGBA')
            if framing and (index in (0, 2)):
                scale = max(photo.width / a, photo.height / b)
                padded = Image.new('RGBA', (round(scale*a), round(scale*b)), '#e6e6e6' if index == 0 else 'black')
                padded.paste(photo, ((padded.width-photo.width)//2, (padded.height-photo.height)//2))
                photo = padded
            if not lossless:
                photo.thumbnail((2048, 2048), Image.Resampling.LANCZOS)
            buffer = io.BytesIO()
            photo.save(buffer, 'PNG')
            encoded = base64.b64encode(buffer.getvalue()).decode('ascii')
            parts.append({'type': 'image', 'mime_type': 'image/png', 'data': encoded} if lossless
                         else {'inlineData': {'mimeType': 'image/png', 'data': encoded}})
    if framing:
        parts[0]['text'] += '\nKeep the padding outside the source crop at the same width on the same sides. SceneFlow will remove it.'
    payload = {'contents': [{'role': 'user', 'parts': parts}],
               'generationConfig': {'responseModalities': ['IMAGE'], 'thinkingConfig': {'thinkingLevel': thinking},
                                    'imageConfig': {'imageSize': size, 'aspectRatio': ratio_text}}}
    route = f'models/{MODEL}:generateContent'
    headers = {'Content-Type': 'application/json', 'x-goog-api-key': gemini_key() if api_key is None else api_key}
    if lossless:
        route = 'interactions'
        headers['Api-Revision'] = '2026-05-20'
        payload = {'model': MODEL, 'input': parts, 'generation_config': {'thinking_level': thinking},
                   'response_format': {'type': 'image', 'image_size': size, 'aspect_ratio': ratio_text,
                                       'mime_type': 'image/png'}}
    request = urllib.request.Request(
        f'https://generativelanguage.googleapis.com/v1beta/{route}',
        data=json.dumps(payload).encode('utf-8'), headers=headers)
    try:
        with urllib.request.build_opener(NoRedirect).open(request, timeout=300) as response:
            data = json.load(response)
    except urllib.error.HTTPError as error:
        suffix = {400: 'Check the image settings and Gemini API key.', 401: 'Check the Gemini API key.',
                  403: 'Check the Google Cloud project permissions.', 402: 'Check the Google billing balance.',
                  429: 'Check the Gemini quota and billing balance.'}.get(error.code, 'Try again later.')
        raise ValueError(f'Nano Banana 3 returned HTTP {error.code}. {suffix}') from None
    except (OSError, ValueError):
        raise ValueError('Could not read a response from Nano Banana 3') from None
    candidates = data.get('candidates') or []
    if lossless:
        returned = [piece for step in data.get('steps', []) if step.get('type') == 'model_output'
                    for piece in step.get('content', []) if piece.get('type') == 'image']
    else:
        returned = [part.get('inlineData', {}) for part in
                    (candidates[0].get('content', {}).get('parts', []) if candidates else [])]
    images = []
    for inline in returned:
        mime = inline.get('mime_type' if lossless else 'mimeType', '')
        if not mime.startswith('image/') or (lossless and mime != 'image/png'):
            continue
        with Image.open(io.BytesIO(base64.b64decode(inline['data'], validate=True))) as image:
            if image.width * image.height > 16_777_216 or abs(image.width / image.height / (a / b) - 1) > .025:
                raise ValueError('Nano Banana returned an unexpected output canvas')
            image = image.convert('RGBA')
            if framing:
                crop_width = min(image.width, round(image.height * width / height))
                crop_height = min(image.height, round(image.width * height / width))
                left, top = (image.width-crop_width)//2, (image.height-crop_height)//2
                image = image.crop((left, top, left+crop_width, top+crop_height))
            images.append(image)
            if len(images) >= max_images:
                break
    if not images:
        raise ValueError('Nano Banana 3 returned no image')
    return images, {'model': data.get('modelVersion', MODEL), 'usage': data.get('usageMetadata', data.get('usage', {}))}
