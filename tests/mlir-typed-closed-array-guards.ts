export {};

interface Patch { code: number }

function read(patch: Patch | Patch[]): number {
    if (Array.isArray(patch)) {
        return (() => patch.map(item => read(item)).length)();
    }
    return patch.code;
}

function readForwarded(patch: Patch | Patch[]): number {
    if (Array.isArray(patch)) return patch.length;
    return read(patch);
}

function readSideEffect(): number {
    console.log("construct patch");
    return 3;
}

const patch: Patch = { code: readSideEffect() };
console.log(readForwarded(patch), readForwarded({ code: 5 }), read({ code: 7 }));

function readList(input: Patch | Patch[]): number {
    let rows: Patch[];
    if (Array.isArray(input)) rows = input;
    else rows = [input];
    const first = rows[0];
    return rows.length * 100 + (first ? first.code : 0);
}

console.log(readList([{ code: readSideEffect() }, { code: 7 }]), readList([]));

function countList(rows: Patch[]): number {
    return rows.length + rows[0].code;
}

console.log(countList([{ code: 8 }, { code: 9 }]));
