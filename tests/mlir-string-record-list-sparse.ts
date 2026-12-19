type Hunk = { lines: string[] };

function buildHunk(): Hunk {
    const hunk: Hunk = { lines: [] };
    hunk.lines[2] = "far";
    return hunk;
}

const hunk: Hunk = buildHunk();
console.log(hunk.lines.length, hunk.lines[0], hunk.lines[2]);
