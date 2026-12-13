export {};

interface Hunk { start: number; lines: string[] }
interface Patch { hunks: Hunk[] }

function scan(text: string): boolean {
    const patches: Patch[] = [];
    const patch: Patch = { hunks: [] };
    patch.hunks.push({ start: 1, lines: text.split("\n") });
    patches.push(patch);
    return patches.some((patch: Patch, i: number): boolean =>
        patch.hunks.some((hunk: Hunk): boolean =>
            hunk.lines.some((line: string): boolean => i === 0 && line === "stop")));
}

console.log(scan("start\nstop"), scan("start"));
