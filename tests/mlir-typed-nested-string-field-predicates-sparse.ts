export {};

interface Hunk { start: number; lines: string[] }
interface Patch { hunks: Hunk[] }

function scan(): void {
    const patch: Patch = { hunks: [] };
    patch.hunks.push({ start: 1, lines: ["dense"] });
    patch.hunks = [{ start: 2, lines: ["first", , "last"] as string[] }];
    const hunk: Hunk = patch.hunks[0];
    console.log(hunk.lines.some((line: string, i: number): boolean =>
        (console.log(i), line === "last")));
}

scan();
