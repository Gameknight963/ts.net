interface Edit {
    offset: number;
    length: number;
    content: string;
}

function countEdits(includeSecond: boolean): number {
    const edits: Edit[] = [];
    edits.push({ offset: 0, length: 1, content: "a" });
    if (includeSecond) {
        edits.push({ offset: 1, length: 1, content: "b" });
    }
    return edits.length;
}

console.log(countEdits(false), countEdits(true));
