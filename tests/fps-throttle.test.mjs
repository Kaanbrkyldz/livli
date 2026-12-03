// Checks the requestAnimationFrame cap embedded in Program.cs (FpsScript). Run: node tests/fps-throttle.test.mjs
import { readFileSync } from "node:fs";
import assert from "node:assert/strict";

const src = readFileSync(new URL("../Program.cs", import.meta.url), "utf8");
const body = src.split('$$"""')[1].split('""";')[0].replace("{{fps}}", "30");

// Fake 60 Hz display: each frame runs the queued rAF callbacks with the same timestamp.
let queue = [], nextId = 0, now = 0;
const window = {
  requestAnimationFrame: cb => { queue.push({ id: ++nextId, cb }); return nextId; },
  cancelAnimationFrame: id => { queue = queue.filter(q => q.id !== id); },
};
new Function("window", body)(window);
const frame = () => { now += 1000 / 60; const q = queue; queue = []; q.forEach(x => x.cb(now)); };

let a = 0, b = 0;
const loopA = () => { a++; window.requestAnimationFrame(loopA); };
const loopB = () => { b++; window.requestAnimationFrame(loopB); };
window.requestAnimationFrame(loopA);
window.requestAnimationFrame(loopB);
for (let i = 0; i < 60; i++) frame();
assert.ok(a >= 29 && a <= 31, `loop A ran ${a} times in 1s, expected ~30`);
assert.equal(a, b, "two loops in the same page must run on the same frames");

const id = window.requestAnimationFrame(() => assert.fail("cancelled callback ran"));
window.cancelAnimationFrame(id);
for (let i = 0; i < 4; i++) frame();
console.log(`ok: ${a} frames/s at 30 fps cap`);
