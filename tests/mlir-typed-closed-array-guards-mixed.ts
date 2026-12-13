export {};

interface Patch { code: number }

function read(patch: Patch | Patch[]): number {
    if (Array.isArray(patch)) return patch.length;
    return patch.code;
}

function readAfterAssignment(patch: Patch | Patch[], replace: boolean): number {
    if (replace) patch = [{ code: 8 }, { code: 9 }];
    if (Array.isArray(patch)) return patch.length;
    return patch.code;
}

console.log(read({ code: 3 }), read([{ code: 4 }, { code: 5 }, { code: 6 }]));
console.log(readAfterAssignment({ code: 4 }, true), readAfterAssignment({ code: 4 }, false));
