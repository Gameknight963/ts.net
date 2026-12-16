import { unixToWin, winToUnix } from "../artifacts/applications/jsdiff-screen/upstream/src/patch/line-endings.js";
import type { StructuredPatch } from "../artifacts/applications/jsdiff-screen/upstream/src/types.js";

const patch: StructuredPatch = {
    oldFileName: "config.txt",
    newFileName: "config.txt",
    oldHeader: undefined,
    newHeader: undefined,
    hunks: [
        { oldStart: 1, oldLines: 2, newStart: 1, newLines: 2, lines: [" old", "+new", "\\ No newline at end of file", " tail"] },
        { oldStart: 8, oldLines: 0, newStart: 8, newLines: 0, lines: [] }
    ]
};
const windows = unixToWin(patch);
const restored = winToUnix(windows);
console.log(windows.hunks[0].lines[0].length, windows.hunks[0].lines[0].charCodeAt(4));
console.log(windows.hunks[0].lines[2].length, windows.hunks[0].lines[2].startsWith("\\"));
console.log(restored.hunks[0].lines[0].length, restored.hunks[0].lines[0].charCodeAt(3));
console.log(restored.hunks[0].lines[2].length, restored.hunks[0].lines[2].startsWith("\\"));
console.log(patch.hunks[0].lines[0].length, windows !== patch, windows.hunks[0] !== patch.hunks[0]);
