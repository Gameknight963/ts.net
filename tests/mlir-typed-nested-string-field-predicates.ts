export {};

interface Hunk { start: number; lines: string[] }
interface Patch { hunks: Hunk[] }

function scan(text: string): void {
    const patch: Patch = { hunks: [] };
    patch.hunks.push({ start: 1, lines: text.split("\n") });
    const hunk: Hunk = patch.hunks[0];
    console.log(hunk.lines.some((line: string): boolean => line.endsWith("\r")),
        hunk.lines.every((line: string): boolean => line.length > 0));
}

scan("-old\r\n+new\r");
scan("-old\n+new");
