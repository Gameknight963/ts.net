export {};

interface Hunk { start: number; lines: string[] }
interface Patch { hunks: Hunk[] }

function scan(text: string): boolean {
    const patches: Patch[] = [];
    const patch: Patch = { hunks: [] };
    patch.hunks.push({ start: 1, lines: text.split("\n") });
    patches.push(patch);
    return patches.every((item: Patch): boolean =>
        item.hunks.every((hunk: Hunk): boolean =>
            hunk.lines.every((line: string, i: number) =>
                line.endsWith("\r") || line.startsWith("\\") || hunk.lines[i + 1]?.startsWith("\\"))));
}

console.log(scan("one\r\ntwo\r"), scan("one\r\ntwo\n\\ marker"), scan("one\r\ntwo"));
