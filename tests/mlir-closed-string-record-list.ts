type Hunk = { lines: string[] };

function marked(value: string): string {
    console.log("argument", value);
    return value;
}

function buildHunks(first: string, second: string): Hunk[] {
    const hunks: Hunk[] = [];
    const hunk: Hunk = { lines: [] };
    console.log("push length", hunk.lines.push(marked(first), marked(second)));
    console.log("empty push", hunk.lines.push());
    hunks.push(hunk);
    return hunks;
}

function populated(): Hunk {
    const hunk: Hunk = { lines: ["initial"] };
    hunk.lines.push("later");
    return hunk;
}

const hunk: Hunk = buildHunks("-old", "+new")[0];
const other: Hunk = populated();
console.log(hunk.lines.length, hunk.lines[0], hunk.lines[1], hunk.lines[2]);
console.log(other.lines.length, other.lines[0], other.lines[1]);
