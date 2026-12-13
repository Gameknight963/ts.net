export {};

interface Hunk { lines: string[] }
interface Patch { hunks: Hunk[] }

function normalize(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk): Hunk => ({
        ...hunk, lines: hunk.lines.map((line: string): string => line + "!")
    })) };
}

const result = normalize({ hunks: [{ lines: ["one", , "three"] as string[] }] });
console.log(result.hunks[0].lines.length, result.hunks[0].lines[1] === undefined, result.hunks[0].lines.join("|"));
