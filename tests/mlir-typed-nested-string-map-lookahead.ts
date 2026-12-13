export {};

interface Hunk { start: number; lines: string[] }
interface Patch { hunks: Hunk[] }

function normalize(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk): Hunk => ({
        ...hunk,
        lines: hunk.lines.map((line: string, index: number): string =>
            line.startsWith("\\") || line.endsWith("\r") || hunk.lines[index + 1]?.startsWith("\\")
                ? line : line + "\r")
    })) };
}

const source: Patch = { hunks: [
    { start: 1, lines: ["old", "new", "\\ No newline at end of file", "tail"] },
    { start: 5, lines: [] },
    { start: 7, lines: ["already\r"] }
] };
const result = normalize(source);
console.log(result.hunks[0].start, result.hunks[0].lines[0].length, result.hunks[0].lines[1].length);
console.log(result.hunks[0].lines[2], result.hunks[0].lines[3].length);
console.log(result.hunks[1].lines.length, result.hunks[2].lines[0].length, source.hunks[0].lines[0].length);
