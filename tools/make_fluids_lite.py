# Makes "Fluids Lite" from the Fluids wallpaper folder: same look, much less GPU work.
#  1. Final drawing at a fraction of screen resolution (default 50%), stretched by CSS.
#  2. Sleep when idle: once nothing has been splatted for long enough that the dye has faded, skip simulation and drawing.
#  3. 12 pressure iterations instead of 20.
# Usage: python -I make_fluids_lite.py <Fluids dir> <new dir>
import io, json, os, shutil, sys

src, dst = sys.argv[1], sys.argv[2]
if os.path.exists(dst):
    sys.exit(f"exists: {dst}")
shutil.copytree(src, dst, ignore=shutil.ignore_patterns(".livli-origin"))


def patch(text, old, new, count=1):
    n = text.count(old)
    if n != count:
        sys.exit(f"patch target found {n}x (expected {count}): {old[:70]!r}")
    return text.replace(old, new)


path = os.path.join(dst, "js", "script.js")
js = io.open(path, encoding="utf-8").read()

js = patch(js, '"use strict";\n',
    '"use strict";\n\n'
    '// Fluids Lite (Livli): render scale + idle sleep. See LivelyProperties "renderScale" and "sleepIdle".\n'
    'let RENDER_SCALE = 0.5;\n'
    'let SLEEP_WHEN_IDLE = true;\n'
    'let lastActivity = Date.now();\n'
    'let forceRender = true;\n')

js = patch(js, "  PRESSURE_ITERATIONS: 20,", "  PRESSURE_ITERATIONS: 12,")

# Every splat (mouse, random, audio, keyboard) passes through splat(): that is the activity signal.
js = patch(js, "function splat(x, y, dx, dy, color) {", "function splat(x, y, dx, dy, color) {\n  lastActivity = Date.now();")

js = patch(js,
    "function update() {\n"
    "  const dt = calcDeltaTime();\n"
    "  if (resizeCanvas()) initFramebuffers();\n"
    "  updateColors(dt);\n"
    "  applyInputs();\n"
    "  if (!config.PAUSED) step(dt);\n"
    "  render(null);\n"
    "  requestAnimationFrame(update);\n"
    "}",
    "function update() {\n"
    "  const dt = calcDeltaTime();\n"
    "  if (resizeCanvas()) { initFramebuffers(); forceRender = true; }\n"
    "  updateColors(dt);\n"
    "  applyInputs();\n"
    "  // Dye fades roughly as e^(-dissipation * t); after ~6/dissipation seconds it is invisible, so the last frame\n"
    "  // (kept on screen by the browser) is already what the simulation would draw. Very slow fades never sleep.\n"
    "  const quietFor = (Date.now() - lastActivity) / 1000;\n"
    "  const asleep = SLEEP_WHEN_IDLE && config.DENSITY_DISSIPATION >= 0.2 && quietFor > 6 / config.DENSITY_DISSIPATION;\n"
    "  if (!asleep || forceRender) {\n"
    "    if (!config.PAUSED) step(dt);\n"
    "    render(null);\n"
    "    forceRender = false;\n"
    "  }\n"
    "  requestAnimationFrame(update);\n"
    "}")

js = patch(js,
    "function scaleByPixelRatio(input) {\n  let pixelRatio = window.devicePixelRatio || 1;\n  return Math.floor(input * pixelRatio);\n}",
    "function scaleByPixelRatio(input) {\n  let pixelRatio = window.devicePixelRatio || 1;\n"
    "  // Canvas size and pointer positions both go through here, so they stay consistent at any render scale.\n"
    "  return Math.floor(input * pixelRatio * RENDER_SCALE);\n}")

# Settings changes must redraw even while asleep (e.g. a new background colour).
js = patch(js, "function livelyPropertyListener(name, val) {\n  switch (name) {",
    "function livelyPropertyListener(name, val) {\n  forceRender = true;\n  switch (name) {\n"
    "    case \"renderScale\":\n      RENDER_SCALE = [1, 0.75, 0.5][val] ?? 0.5;\n      break;\n"
    "    case \"sleepIdle\":\n      SLEEP_WHEN_IDLE = val;\n      lastActivity = Date.now();\n      break;")
io.open(path, "w", encoding="utf-8", newline="").write(js)

pp = os.path.join(dst, "LivelyProperties.json")
props = json.load(io.open(pp, encoding="utf-8-sig"))
lite = {"label6": {"type": "label", "value": "Optimization"},
        "renderScale": {"type": "dropdown", "value": 2, "text": "Render Scale", "items": ["100%", "75%", "50%"]},
        "sleepIdle": {"type": "checkbox", "value": True, "text": "Sleep When Idle"}}
io.open(pp, "w", encoding="utf-8").write(json.dumps({**lite, **props}, ensure_ascii=False, indent=2))

ip = os.path.join(dst, "LivelyInfo.json")
info = json.load(io.open(ip, encoding="utf-8-sig"))
info["Title"] = "Fluids Lite"
info["Desc"] = "Optimized Fluids: half-resolution rendering and sleep when idle. " + info.get("Desc", "")
io.open(ip, "w", encoding="utf-8").write(json.dumps(info, ensure_ascii=False, indent=2))
print("ok:", dst)
