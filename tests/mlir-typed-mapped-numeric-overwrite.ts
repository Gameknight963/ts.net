type Hunk = { count: number; lines: string[] };
type Patch = { hunks: Hunk[] };

const patch: Patch = { hunks: [] };
for (let i = 0; i < 4; i++) patch.hunks.push({ count: i + 1, lines: ["x"] });

function increaseCounts(value: Patch): Patch {
    return {
        ...value,
        hunks: value.hunks.map(hunk => ({
            ...hunk,
            count: hunk.count + 10
        }))
    };
}

const updated = increaseCounts(patch);
let total = 0;
for (let i = 0; i < updated.hunks.length; i++) total += updated.hunks[i].count;
console.log(total);
