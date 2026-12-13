export {};

interface Hunk { label: string; lines: string[] }
interface Patch { hunks: Hunk[] }

function normalize(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk): Hunk => ({
        ...hunk,
        lines: hunk.lines.map((line: string): string => hunk.label + line)
    })) };
}

const result = normalize({ hunks: [{ label: "patch: ", lines: ["one"] }] });
console.log(result.hunks[0].lines[0]);
