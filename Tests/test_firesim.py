import pathlib
import sys
import unittest

import numpy as np

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / 'Tools'))
import firesim


class FireSimulation(unittest.TestCase):
    def test_texture_layout(self):
        for level, expected in enumerate((263122944, 500 * 1024**2, 2 * 1024**3), 1):
            families = {}
            total = 0
            for name in firesim.VARIANTS:
                p = firesim.make_params(name, original=level == 1)
                family = 'nuke' if name.startswith('nuke') else 'ground' if p.ground else 'air'
                layout = (p.nx, p.ny, p.nz, p.frames, p.half, p.height)
                self.assertEqual(families.setdefault(family, layout), layout, name)
                count = firesim.sample_count(name) if level == 3 else p.frames
                columns = firesim.COLUMNS if level == 3 else 1
                self.assertEqual(count % columns, 0)
                self.assertLessEqual(max(p.nx * columns, p.ny, p.nz * (count // columns)), 2048)
                total += p.nx * p.ny * p.nz * count * 4
            self.assertEqual(total, expected)

    def test_original(self):
        p = firesim.make_params('ground', original=True, res=16)
        other = firesim.make_params('ground', original=True, res=16, seed=17)
        a, b = firesim.Sim(p), firesim.Sim(other)
        self.assertEqual(p.secondary, 0)
        self.assertTrue(np.all(a.dye == 1))
        np.testing.assert_array_equal(a.G, b.G)
        np.testing.assert_array_equal(a.noise_force, b.noise_force)

    def test_dense_anchors(self):
        # Exercise real integration and byte packing on smaller grids, including a nuclear run.
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            for name in ('ground', 'nuke'):
                p = firesim.make_params(name, res=12, tmax=0.8)
                path = pathlib.Path(folder) / ('fire_' + name + '.bin')
                bounds = firesim.bake_stack(name, folder, p)
                base = np.fromfile(path, np.uint8).reshape(p.frames, p.nz, p.ny, p.nx, 4)
                last = firesim.last_whole(bounds, p.height)
                firesim.bake_dense(name, folder, p, last)
                count = firesim.sample_count(name)
                columns = firesim.COLUMNS
                atlas = np.fromfile(path, np.uint8).reshape(count // columns, p.nz, p.ny, columns, p.nx, 4)
                frames = atlas.transpose(0, 3, 1, 2, 4, 5).reshape(count, p.nz, p.ny, p.nx, 4)
                slots = firesim.sample_indices(name, last)
                self.assertEqual((slots[0], slots[-1]), (0, count - 1))
                self.assertTrue(np.all(np.diff(slots) >= 4))
                np.testing.assert_array_equal(frames[slots], base[:last+1])
                self.assertFalse(np.array_equal(frames[slots[10]], frames[slots[10]+1]))

    def test_cutoff(self):
        self.assertEqual(firesim.last_whole([[0, 0, 0, v] for v in (2, 4, 7, 9.5, 9.8)], 10), 2)
        self.assertEqual(firesim.last_whole([[0, 0, 0, 1]] * 32, 10), 31)

    def test_dye_tracks_flow(self):
        p = firesim.make_params('ground', res=16, tmax=0.7, frames=4)
        times, frames = firesim.Sim(p).run(log=False)
        self.assertEqual(frames.shape, (p.frames, p.nx, p.ny, p.nz, 4))
        self.assertTrue(np.isfinite(frames).all())
        self.assertTrue(np.all(np.diff(times) > 0))
        dye = frames[..., 3]
        self.assertGreaterEqual(dye.min(), 0)
        self.assertLessEqual(dye.max(), 1)
        self.assertGreater(np.std(dye[-1][frames[-1, ..., 0] > 0.3]), 0.03)
        self.assertGreater(np.max(np.abs(dye[-1] - dye[0])), 0.05)
        self.assertTrue(all(b[6] > 0 for b in firesim.frame_bounds(frames, p)))

    def test_seeded_variation(self):
        p = firesim.make_params('ground', res=16)
        first = firesim.Sim(p)
        repeat = firesim.Sim(p)
        np.testing.assert_array_equal(first.dye, repeat.dye)
        np.testing.assert_array_equal(first.pocket, repeat.pocket)
        different = firesim.Sim(firesim.make_params('ground', res=16, seed=p.seed + 1))
        self.assertFalse(np.array_equal(first.G, different.G))
