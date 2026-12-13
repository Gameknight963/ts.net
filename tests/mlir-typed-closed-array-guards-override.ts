export {};

interface Patch { code: number }

function read(patch: Patch | Patch[]): number {
    if (Array.isArray(patch)) return 9;
    return patch.code;
}

const original = Array.isArray;
try {
    Array.isArray = (_value: unknown): _value is Patch[] => true;
    console.log(read({ code: 3 }));
} finally {
    Array.isArray = original;
}
console.log(read({ code: 4 }));
