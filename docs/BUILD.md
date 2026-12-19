# Building VEFX

Requires Python 3 with NumPy, .NET 8, KSP 1.12.5 and Unity 2019.4.18f1 with Windows Build Support.

Copy `config.example.json` to `config.local.json` and set `kspRoot` and `unityEditor`.
The local configuration is ignored by Git.

## Explosion detail

Set `detailLevel` in `GameData/VolumetricExplosionFX/Settings.cfg` and restart KSP.
The toolbar leaves this setting alone. The default is 3, including for an absent or invalid value.
The quality preset, screen resolution and choice of explosion variant remain independent.

| Level | Cells across | Snapshots per run | All nine runs | Video memory saver |
| --- | ---: | --- | ---: | ---: |
| 1. Original | 56 | 24 | 251 MiB | 115 MiB |
| 2. High resolution | 64 | 32 | 500 MiB | 230 MiB |
| 3. High resolution with smoother motion | 64 | 128 for ground and air, 136 for nuclear | 2 GiB | 952 MiB |

Sizes are rounded raw RGBA8 texture totals. The existing memory saver loads one ground,
one air, one surface nuclear and one air nuclear run. Only the selected set loads in a
complete installation. Missing or incompatible textures trigger a warning and a retry at
the next lower level. If all sets fail, the existing analytic fallback remains available.

The offline bake writes 27 volumes to `work/firesim/` and regenerates
`Source/Core/FireSimTable.cs`. The original and high-resolution simulations have separate
bounds. Both high-resolution levels share the same clock, bounds, shading and duration.
An advected tracer in the fourth channel guides fine detail in the flame and smoke.

Level 3 retains the level 2 snapshots up to the last intact frame of each run. The solver
advances a copy of the gas state for each extra sampling time, leaving the original
trajectory unchanged. Each 3D texture holds eight snapshots per row along X, with rows
stacked along Z. The fireball and its shadow use the same mapping in `FireSimAtlas.cginc`.
The simulation still runs entirely offline.

## Building and testing

For a manual bake, run `python3 Tools/firesim.py --bake` from the repository root.
The nine runs use separate processes. On OpenBLAS builds, setting
`OPENBLAS_NUM_THREADS=1` limits each process to a single BLAS thread.
`--bake --quick` writes small test volumes and a separate table under `work/firesim/quick/`.
Set `VEFX_PREVIEW_DETAIL` to 1, 2 or 3 to select a bake for an editor preview.
Build shaders before running the tests so the test receipt covers the generated table.

```sh
python3 Tools/shaders.py --target windows
python3 Tools/project.py test
python3 Tools/project.py build
python3 Tools/project.py package
```

Build output: `build/`. Package: `dist/VolumetricExplosionFX-1.1.1.zip`.
Use `python` if that is the Python 3 command on your system.

The main `vefx-<platform>.unity3d` bundle contains the shaders and levels 1 and 2.
Level 3 uses three more bundles with `-ground`, `-air` and `-nuke` before the extension.
Keep the generated table and all four bundles from the same build together.
Distribution requires matching checksums for the four files and a successful host
render probe (Direct3D 11 on Windows).
For a complete cross-built private candidate awaiting target-host and KSP checks,
use `package --candidate --platform windows`. Its archive is named
`VolumetricExplosionFX-1.1.1-windows-candidate.zip`; shaders remain mandatory.

For a local fallback test only, use `package --test-package`; its ZIP is marked
`private-test` and is not a release package.

Mac support remains experimental. Its build uses OpenGLCore to match KSP Mac:

```sh
python3 Tools/shaders.py --target mac
python3 Tools/project.py build
python3 Tools/project.py package --platform mac
```

A complete package still needs visual and performance checks in KSP before release.
