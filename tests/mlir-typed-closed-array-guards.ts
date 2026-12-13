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
