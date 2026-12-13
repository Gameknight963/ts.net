export {};

interface Hunk { lines: string[]; alternatives: string[] }
interface Patch { hunks: Hunk[] }

function scan(text: string): boolean {
    const patches: Patch[] = [];
    const patch: Patch = { hunks: [] };
    patch.hunks.push({ lines: text.split("\n"), alternatives: ["first", "\\ marker"] });
    patches.push(patch);
    return patches.every((item: Patch): boolean =>
        item.hunks.every((hunk: Hunk): boolean =>
            hunk.lines.every((line: string, i: number) =>
                line.endsWith("\r") || hunk.alternatives[i]?.startsWith("\\"))));
}

console.log(scan("one\r\ntwo"), scan("missing"));
