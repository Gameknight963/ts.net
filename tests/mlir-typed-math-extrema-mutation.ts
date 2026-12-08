export {};

const originalMax = Math.max;
function patch(): number {
    Math.max = (): number => 99;
    console.log("patch");
    return 2;
}
try {
    console.log(Math.max(patch(), 5));
    console.log(Math.max(2, 5));
} finally {
    Math.max = originalMax;
}

function shadow(Math: { min(first: number, second: number): number }): number {
    return Math.min(2, 5);
}
console.log(shadow({ min: (first: number, second: number): number => first + second }));
const value = { valueOf(): number { console.log("coerce"); return -1; } };
const spread: number[] = [4, 8, 2];
// @ts-expect-error The runtime coerces objects passed to Math.min.
console.log(Math.min(value, 3), Math.max(...spread));

const originalCeil = Math.ceil;
try {
    Math.ceil = (number: number): number => number + 100;
    console.log(Math.ceil(0.5));
} finally {
    Math.ceil = originalCeil;
}
