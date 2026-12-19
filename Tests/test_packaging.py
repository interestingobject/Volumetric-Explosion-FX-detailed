import json
import pathlib
import sys
import tempfile
import unittest
import zipfile
from types import SimpleNamespace
from unittest.mock import patch

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / 'Tools'))
import project


class DistributionShaders(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.build = pathlib.Path(self.temp.name)
        self.scope = patch.object(project, 'BUILD', self.build)
        self.scope.start()
        self.digest = patch.object(project, 'sources_digest', return_value='current')
        self.digest.start()

    def tearDown(self):
        self.digest.stop()
        self.scope.stop()
        self.temp.cleanup()

    def bundle(self, platform='windows', **changes):
        directory = self.build / 'shader-bundles' / platform
        directory.mkdir(parents=True)
        checksums = {}
        for suffix in ('', '-ground', '-air', '-nuke'):
            name = 'vefx-' + platform + suffix + '.unity3d'
            content = b'UnityFS' + name.encode()
            (directory / name).write_bytes(content)
            checksums[name] = project.hashlib.sha256(content).hexdigest()
        receipt = dict(source_sha256='current', unity='2019.4.18f1',
                       target=platform, bundle_built=True, host_render_probe=True,
                       graphics_api='Direct3D11' if platform == 'windows' else 'OpenGLCore',
                       bundle_sha256=checksums,
                       sha256=checksums['vefx-' + platform + '.unity3d'])
        receipt.update(changes)
        (directory / 'receipt.json').write_text(json.dumps(receipt))
        return directory

    def test_multiblock_bundle_checksum(self):
        directory = self.bundle()
        name = 'vefx-windows-ground.unity3d'
        content = b'UnityFS' + bytes(2 * 1024 * 1024) + b'end'
        (directory / name).write_bytes(content)
        with patch.object(pathlib.Path, 'read_bytes', side_effect=AssertionError('whole file read')):
            checksums = project.bundle_checksums(directory, 'windows')
        self.assertEqual(checksums[name], project.hashlib.sha256(content).hexdigest())

    def test_missing_volume_is_rejected(self):
        directory = self.bundle()
        (directory / 'vefx-windows-air.unity3d').rename(directory / 'missing')
        with self.assertRaisesRegex(RuntimeError, 'Missing shader bundle'):
            project.require_distribution_bundle('windows', require_host_probe=False)

    def test_modified_volume_is_rejected(self):
        directory = self.bundle()
        (directory / 'vefx-windows-ground.unity3d').write_bytes(b'UnityFSchanged')
        with self.assertRaisesRegex(RuntimeError, 'checksum'):
            project.require_distribution_bundle('windows')

    def test_invalid_volume_header_is_rejected(self):
        directory = self.bundle()
        (directory / 'vefx-windows-nuke.unity3d').write_bytes(b'invalid')
        with self.assertRaisesRegex(RuntimeError, 'format failed: vefx-windows-nuke'):
            project.require_distribution_bundle('windows')

    def test_missing_checksums_are_rejected(self):
        self.bundle(bundle_sha256={})
        with self.assertRaisesRegex(RuntimeError, 'checksum'):
            project.require_distribution_bundle('windows')

    def test_package_contains_verified_bundles(self):
        directory = self.bundle()
        folder = self.build / 'GameData' / project.NAME
        assets = folder / 'Assets'
        assets.mkdir(parents=True)
        for path in directory.glob('*.unity3d'):
            project.shutil.copy2(path, assets / path.name)
        for name in ('Settings.cfg', 'README.md', 'LICENSE', 'CREDITS.md'):
            (folder / name).write_text('fixture')
        (folder / 'Plugins').mkdir()
        (folder / 'Plugins' / (project.NAME + '.dll')).write_bytes(b'MZ' + bytes(10000))
        for kind, key in [('build', 'actual_ksp_assembly_build'), ('tests', 'core_tests_passed')]:
            receipt = {key: True, 'source_sha256': 'current', 'shader_bundles': ['windows']}
            (self.build / (kind + '-receipt.json')).write_text(json.dumps(receipt))
        with patch.object(project, 'ROOT', self.build), patch.object(project, 'audit'), patch.object(project, 'digest', return_value='current'):
            project.package(SimpleNamespace(platform='windows'))
            archive = next((self.build / 'dist').glob('*.zip'))
            with zipfile.ZipFile(archive) as package:
                for path in assets.iterdir():
                    self.assertEqual(package.read(path.relative_to(self.build).as_posix()), path.read_bytes())
            validation = json.loads((archive.parent / 'package-validation.json').read_text())
            self.assertEqual(validation['sha256'], project.hashlib.sha256(archive.read_bytes()).hexdigest())
            (assets / 'vefx-windows-air.unity3d').write_bytes(b'UnityFStampered')
            with self.assertRaisesRegex(RuntimeError, 'does not match'):
                project.validate_tree(folder)

    def test_missing_bundle_is_rejected(self):
        with self.assertRaisesRegex(RuntimeError, 'Missing windows shaders'):
            project.require_distribution_bundle('windows')

    def test_stale_shader_source_is_rejected(self):
        self.bundle(source_sha256='old')
        with self.assertRaisesRegex(RuntimeError, 'Rebuild current'):
            project.require_distribution_bundle('windows')

    def test_modified_bundle_is_rejected(self):
        self.bundle(sha256='wrong')
        with self.assertRaisesRegex(RuntimeError, 'checksum'):
            project.require_distribution_bundle('windows')

    def test_cross_build_without_host_probe_is_rejected(self):
        self.bundle(host_render_probe=False)
        with self.assertRaisesRegex(RuntimeError, 'Direct3D11 host'):
            project.require_distribution_bundle('windows')

    def test_candidate_accepts_current_cross_build(self):
        self.bundle(host_render_probe=False, graphics_api='OpenGLCore')
        project.require_distribution_bundle('windows', require_host_probe=False)

    def test_candidate_still_requires_bundle(self):
        with self.assertRaisesRegex(RuntimeError, 'Missing windows shaders'):
            project.require_distribution_bundle('windows', require_host_probe=False)

    def test_candidate_rejects_stale_bundle(self):
        self.bundle(source_sha256='old', host_render_probe=False)
        with self.assertRaisesRegex(RuntimeError, 'Rebuild current'):
            project.require_distribution_bundle('windows', require_host_probe=False)

    def test_wrong_windows_api_is_rejected(self):
        self.bundle(graphics_api='OpenGLCore')
        with self.assertRaisesRegex(RuntimeError, 'Direct3D11 host'):
            project.require_distribution_bundle('windows')

    def test_valid_windows_bundle_is_accepted(self):
        self.bundle()
        project.require_distribution_bundle('windows')

    def test_mac_must_match_ksp_opengl(self):
        self.bundle('mac', graphics_api='Metal')
        with self.assertRaisesRegex(RuntimeError, 'OpenGLCore host'):
            project.require_distribution_bundle('mac')

    def test_valid_mac_bundle_is_accepted(self):
        self.bundle('mac')
        project.require_distribution_bundle('mac')


if __name__ == '__main__':
    unittest.main()
