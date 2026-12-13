export {};

interface Hunk { start: number; lines: string[] }
interface Patch { label: string; hunks: Hunk[] }

function normalize(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk): Hunk => ({
        ...hunk,
        lines: hunk.lines.map((line: string): string => line.trim())
    })) };
}

function hasStop(patch: Patch): boolean {
    return patch.hunks.some((hunk: Hunk): boolean =>
        hunk.lines.some((line: string): boolean => line === "stop"));
}

const patch: Patch = { label: "change", hunks: [
    { start: 1, lines: [] }, { start: 2, lines: [" first ", " stop ", " tail "] }
] };
const mapped = normalize(patch);
console.log(hasStop(patch), hasStop(mapped), patch.hunks[1].lines[1], mapped.hunks[1].lines[1]);
