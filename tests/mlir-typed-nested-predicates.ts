export {};

interface Hunk { start: number; lines: string[] }
interface Patch { hunks: Hunk[] }

function scan(text: string): void {
    const patches: Patch[] = [];
    const first: Patch = { hunks: [] };
    first.hunks.push({ start: 1, lines: text.split("\n") });
    patches.push(first);
    const empty: Patch = { hunks: [] };
    patches.push(empty);
    console.log(patches.some((patch: Patch): boolean =>
        patch.hunks.some((hunk: Hunk): boolean =>
            hunk.lines.some((line: string): boolean =>
                (console.log("line", line), line === "stop")))));
    console.log(patches.every((patch: Patch): boolean =>
        patch.hunks.every((hunk: Hunk): boolean =>
            hunk.lines.every((line: string): boolean => line.length !== 0))));
}

scan("one\nstop\nthree");
scan("");
