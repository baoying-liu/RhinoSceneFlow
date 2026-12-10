"""Mock Keychain and Gemini at the worker boundary. Uses only synthetic keys and images."""
from pathlib import Path
import os
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'src/RhinoSceneFlow.Plugin/PostProduction'))
import nano_render
import render_provider
from project import read_json, write_json

SECURITY = ['/usr/bin/security', 'find-generic-password', '-s', 'RhinoSceneFlow Gemini API', '-w']
FAKE_KEY = 'fixture-key-never-sent'


class GeminiCredentialTest(unittest.TestCase):
    def test_environment_precedes_platform_credentials(self):
        for platform in ('darwin', 'win32'):
            with self.subTest(platform=platform), patch.object(sys, 'platform', platform), \
                    patch.dict(os.environ, GEMINI_API_KEY=FAKE_KEY), \
                    patch.object(subprocess, 'run') as security, \
                    patch.object(render_provider, 'product_path') as product_path:
                self.assertEqual(render_provider.gemini_key(), FAKE_KEY)
                security.assert_not_called()
                product_path.assert_not_called()

    def test_first_use_can_wait_and_retry_after_timeout(self):
        delayed = subprocess.TimeoutExpired(SECURITY, 60, output=FAKE_KEY.encode())
        allowed = subprocess.CompletedProcess(SECURITY, 0, (FAKE_KEY + '\n').encode())
        with patch.object(sys, 'platform', 'darwin'), patch.dict(os.environ, GEMINI_API_KEY=''), \
                patch.object(subprocess, 'run', side_effect=[delayed, allowed]) as security:
            with self.assertRaisesRegex(ValueError, 'timed out.*Retry generation.*Allow') as failure:
                render_provider.gemini_key()
            self.assertNotIn(FAKE_KEY, str(failure.exception))
            self.assertEqual(render_provider.gemini_key(), FAKE_KEY)
            self.assertEqual(security.call_count, 2)
            security.assert_called_with(SECURITY, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=60)

    def test_mac_lookup_failure_messages(self):
        scenarios = (
            (44, FAKE_KEY.encode(), 'Save a Gemini API key in Rhino Settings'),
            (51, FAKE_KEY.encode(), 'denied.*Retry generation.*Allow'),
            (128, FAKE_KEY.encode(), 'denied.*Retry generation.*Allow'),
            (36, FAKE_KEY.encode(), 'Unlock your login Keychain.*retry generation'),
            (0, b'\n', 'unreadable.*Save it again'),
            (0, b'\xff', 'unreadable.*Save it again'),
        )
        for code, output, message in scenarios:
            result = subprocess.CompletedProcess(SECURITY, code, output)
            with self.subTest(code=code, message=message), patch.object(sys, 'platform', 'darwin'), \
                    patch.dict(os.environ, GEMINI_API_KEY=''), patch.object(subprocess, 'run', return_value=result):
                with self.assertRaisesRegex(ValueError, message) as failure:
                    render_provider.gemini_key()
                self.assertNotIn(FAKE_KEY, str(failure.exception))

    def test_keychain_failure_stops_before_http(self):
        with tempfile.TemporaryDirectory() as temp:
            source = Path(temp) / 'input.png'
            Image.new('RGBA', (4, 3)).save(source)
            with patch.object(render_provider, 'gemini_key', side_effect=ValueError('Authorization denied')), \
                    patch.object(render_provider.urllib.request, 'build_opener') as http:
                with self.assertRaisesRegex(ValueError, 'Authorization denied'):
                    render_provider.generate('Fixture', [source], '1K', 'minimal')
                http.assert_not_called()

    def test_optional_outputs_authorize_once_and_retry(self):
        with tempfile.TemporaryDirectory() as temp:
            folder = Path(temp)
            request = {'size': '4K', 'thinking': 'minimal', 'passes': []}
            write_json(folder / 'nano-request.json', request)
            with patch.object(nano_render, 'gemini_key', side_effect=[ValueError('Retry generation'), FAKE_KEY]) as key, \
                    patch.object(nano_render, 'layered_psd', return_value={'model': 'fixture'}) as psd, \
                    patch.object(nano_render, 'generate', return_value=([Image.new('RGB', (2, 2))], {})) as generate:
                Image.new('RGBA', (4, 3)).save(folder / 'result.png')
                nano_render.passes(folder)
                key.assert_not_called()
                request['passes'] = ['psd', 'depth', 'normals', 'segmentation']
                write_json(folder / 'nano-request.json', request)
                nano_render.passes(folder)
                status = read_json(folder / 'nano-passes.json')
                self.assertEqual(status['errors'], dict.fromkeys(request['passes'], 'Retry generation'))
                self.assertFalse(status['outputs'])
                psd.assert_not_called()
                generate.assert_not_called()
                nano_render.passes(folder)
                self.assertEqual(key.call_count, 2)
                self.assertEqual(psd.call_args.args[-1], FAKE_KEY)
                self.assertEqual(generate.call_count, 3)
                self.assertTrue(all(call.kwargs['api_key'] == FAKE_KEY for call in generate.call_args_list))
                status = read_json(folder / 'nano-passes.json')
                self.assertEqual(set(status['outputs']), set(request['passes']))
                self.assertFalse(status['errors'])
                self.assertNotIn(FAKE_KEY, (folder / 'nano-passes.json').read_text(encoding='utf-8'))


if __name__ == '__main__':
    unittest.main()
