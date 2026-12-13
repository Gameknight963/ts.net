export {};

interface Hunk { start: number }
interface Patch { label: string; header?: string; hunks: Hunk[] }

function offset(patch: Patch): Patch {
    return { ...patch, hunks: patch.hunks.map((hunk: Hunk): Hunk => ({ ...hunk, start: hunk.start + 10 })) };
}

const result = offset({ label: "update", header: undefined, hunks: [{ start: 1 }] });
console.log(Object.keys(result).join(","), result.hunks[0].start);
