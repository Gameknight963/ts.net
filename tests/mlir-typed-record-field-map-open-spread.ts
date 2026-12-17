type Hunk = { start: number; text: string };
type Patch = { label: string; count: number; hunks: Hunk[] };

function copyWithOverride(patch: Patch): Patch {
    return {
        ...patch,
        count: patch.count + 1,
        hunks: patch.hunks.map((hunk: Hunk): Hunk => ({ ...hunk, start: hunk.start + 1 }))
    };
}

const actual = {
    label: "update",
    count: 4,
    hunks: [{ start: 1, text: "one" }],
    extra: "must survive spread"
};
const typed: Patch = actual;
console.log(JSON.stringify(copyWithOverride(typed)));
