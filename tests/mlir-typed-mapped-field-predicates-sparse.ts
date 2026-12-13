export {};

interface Hunk { lines: string[] }
interface Patch { hunks: Hunk[] }

function normalize(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk): Hunk => ({
        ...hunk,
        lines: hunk.lines.map((line: string): string => line.trim())
    })) };
}

function hasStop(patch: Patch): boolean {
    return patch.hunks.some((hunk: Hunk): boolean =>
        hunk.lines.some((line: string, index: number): boolean =>
            (console.log(index), line === "stop")));
}

const patch: Patch = { hunks: [{ lines: [" first ", , " stop "] as string[] }] };
console.log(hasStop(normalize(patch)));
