export {};

interface Hunk { lines: string[] }
interface Patch { hunks: Hunk[] }

function normalize(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk): Hunk => ({
        ...hunk,
        lines: hunk.lines.map((line: string, index: number): string =>
            (hunk.lines[index + 1] = "edited", line))
    })) };
}

const result = normalize({ hunks: [{ lines: ["one", "two"] }] });
console.log(result.hunks[0].lines.length, result.hunks[0].lines.join("|"));
