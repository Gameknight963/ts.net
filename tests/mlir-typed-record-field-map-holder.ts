export {};

interface Hunk { start: number; text: string }
interface Patch { label: string; header?: string; hunks: Hunk[] }

function offset(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk, index: number): Hunk =>
        ({ ...hunk, start: hunk.start + index + 10 })) };
}

const original: Patch = { label: "update", header: undefined, hunks: [
    { start: 1, text: "one" }, { start: 5, text: "two" }
] };
const result = offset(original);
console.log(result.label, result.hunks.length, result.hunks[0].start, result.hunks[1].start, result.hunks[1].text);
console.log(original === result, original.hunks[0] === result.hunks[0], original.hunks[0].start);
