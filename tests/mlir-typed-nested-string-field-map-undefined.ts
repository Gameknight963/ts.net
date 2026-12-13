export {};

interface Hunk { lines: string[] }
interface Patch { hunks: Hunk[] }

function normalize(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk): Hunk => ({
        ...hunk, lines: hunk.lines.map((line: string): string => line[99])
    })) };
}

const result = normalize({ hunks: [{ lines: ["one"] }] });
console.log(result.hunks[0].lines.length, result.hunks[0].lines[0] === undefined);
