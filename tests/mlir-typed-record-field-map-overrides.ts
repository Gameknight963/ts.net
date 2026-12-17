type Hunk = { start: number; end: number };
type Patch = {
    oldFileName: string;
    newFileName: string;
    oldHeader: string;
    newHeader: string;
    hunks: Hunk[];
};

function markString(value: string, name: string): string {
    console.log(name);
    return value;
}

function markNumber(value: number, index: number): number {
    console.log("hunk", index);
    return value + index + 1;
}

function reverse(patch: Patch): Patch {
    return {
        ...patch,
        oldFileName: markString(patch.newFileName, "oldFileName"),
        oldHeader: markString(patch.newHeader, "oldHeader"),
        newFileName: markString(patch.oldFileName, "newFileName"),
        newHeader: markString(patch.oldHeader, "newHeader"),
        hunks: patch.hunks.map((hunk: Hunk, index: number): Hunk => ({
            ...hunk,
            start: markNumber(hunk.end, index),
        }))
    };
}

const source: Patch = {
    oldFileName: "old.txt", newFileName: "new.txt", oldHeader: "old header", newHeader: "new header",
    hunks: [{ start: 1, end: 3 }, { start: 5, end: 8 }]
};
const result = reverse(source);
console.log(result.oldFileName, result.newFileName, result.oldHeader, result.newHeader);
console.log(result.hunks.length, result.hunks[0].start, result.hunks[1].start, result.hunks[1].end);
console.log(source.oldFileName, source.newFileName, source.hunks[0].start, source.hunks[1].start);
