# Level visual QA

Run from the project root. The capture player must be built with
`LevelSceneBuilder.BuildCapturePlayer`, `BuildOptions.None`, and frame timing
stats enabled. Both QA modes reject Development players.

## Two phone sizes and 12-frame contact sheet

```sh
python3 Tools/capture-levels-linux.py \
  --player Builds/LevelCapture/RostokLevels \
  --output-root Builds/Captures/levels
```

The driver starts a separate Sway compositor for each requested size. It creates
its own runtime/config/cache directories, uses headless output with pixman and
Mesa software rendering, and leaves the user's display unchanged. Requires
Sway, Xwayland, Python 3, and Pillow. Add `--sizes 2400x1080` for one preview.

Each size has 20 staged screenshots and a manifest. Teleports set the positions;
anchor, watering, pause, final commands, and completion use the real simulation.
These frames are visual QA, not evidence of a complete player playthrough.

Verification also runs automatically; it can be repeated separately:

```sh
python3 Tools/verify-levels-captures.py \
  Builds/Captures/levels/2400x1080 \
  Builds/Captures/levels/2532x1170 \
  --sheet Builds/Captures/levels/_sheet.png
```

The verifier checks exact PNG dimensions, manifests, Release builds, missing
references, 8–12 seeds, anchored GripPoint error ≤ 0.01 m, pause/results state,
and the completed eight-command Heart bloom. The 12-frame sheet contains four
views per room: start, mechanic, hook, and finish (Heart uses its full bloom).
Review every full-size frame as well as the sheet.

## Hardware performance

Run separately with the editor closed on a hardware-backed display:

```sh
python3 Tools/measure-levels-linux.py \
  --player Builds/LevelCapture/RostokLevels \
  --output Builds/Captures/levels/performance-hardware
```

This opens the new player on the existing display, floats/resizes only that
player's own Sway window, and changes no output mode. Six independent windows
cover the mechanics and finish of all rooms. Each uses a 2 s warmup and 6 s
sampling without screenshot I/O. The fully opened final plant is staged through
the real command sequence. Software GPUs, absent draw-call counters, and maxima
over 300 draw calls fail validation. FPS from the private screenshot compositor
is not a hardware performance result.

## Text contrast

The 3 start frames and room-selection frame also write `contrast/` sidecars.
The simulation and camera stop while capturing normal text, the same background
with glyph ink/shadows hidden (Label backings stay visible), an opaque white
scene behind the HUD, and a white glyph mask. None of this runs without the
explicit QA command-line option.

```sh
python3 Tools/measure-levels-contrast.py \
  --before Builds/Captures/levels/baseline/2400x1080 \
  --after Builds/Captures/levels/2400x1080 \
  --output Builds/Captures/levels/contrast
```

This checks WCAG sRGB contrast at glyph cores (mask >=245/255), excluding
antialias fringes and shadows. Both the real-background contrast and white-scene
bound must be >=4.5:1 for every essential Label. The white bound verifies HUD
backings even against the brightest possible scene. The baseline lacks paired reference
frames, so its nearby-background estimates are labelled approximate in the JSON
and comparison sheet. Repeat with the `2532x1170` directories for that size.
