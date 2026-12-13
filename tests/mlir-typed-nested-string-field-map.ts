export {};

interface Hunk { start: number; lines: string[] }
interface Patch { label: string; hunks: Hunk[] }

function normalize(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk): Hunk => ({
        ...hunk,
        lines: hunk.lines.map((line: string): string =>
            line.endsWith("\r") ? line.substring(0, line.length - 1) : line)
    })) };
}

const source: Patch = { label: "update", hunks: [
    { start: 1, lines: ["one\r", "two", "\r"] },
    { start: 5, lines: [] },
    { start: 7, lines: ["three"] }
] };
const result = normalize(source);
console.log(result.label, result.hunks.length, result.hunks[0].start, result.hunks[0].lines.join("|"));
console.log(result.hunks[1].lines.length, result.hunks[2].lines[0]);
console.log(source.hunks[0].lines[0].length, result.hunks[0].lines[0].length);
console.log(source === result, source.hunks[0] === result.hunks[0]);
