export {};

interface Hunk { lines: string[] }

function normalize(hunk: Hunk): string {
    hunk.lines[3] = "tail";
    return hunk.lines.map((line, i) => (console.log(i), line + "!")).join("|");
}

console.log(normalize({ lines: ["head"] }));
