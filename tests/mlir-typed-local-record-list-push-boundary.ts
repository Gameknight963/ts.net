interface Edit {
    offset: number;
    length: number;
    content: string;
}

const edits: Edit[] = [];
edits.push({ offset: 0, length: 1, content: "a" });
delete edits[0];
console.log(edits.length, edits[0] === undefined);
