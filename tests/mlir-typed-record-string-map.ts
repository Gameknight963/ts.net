export {};

interface Hunk { lines: string[] }

function normalize(hunk: Hunk): string[] {
    const result = hunk.lines.map(line => line.endsWith("\r") ? line.substring(0, line.length - 1) : line);
    console.log(hunk.lines.length, result.length);
    return result;
}

console.log(normalize({ lines: ["one\r", "two", "\r"] }).join("|"));
console.log(normalize({ lines: ["three", "four\r"] }).join("|"));
console.log(normalize({ lines: [] }).join("|"));
