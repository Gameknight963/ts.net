type Hunk = { count: number; lines: string[] };
type Patch = { hunks: Hunk[] };

const patch: Patch = { hunks: [] };
for (let i = 0; i < 3; i++) patch.hunks.push({ count: +(i + 1), lines: ["a"] });

function convert(value: Patch): Patch {
    return {
        ...value,
        hunks: value.hunks.map(hunk => ({
            ...hunk,
            lines: hunk.lines.map(line => line + "!")
        }))
    };
}

const converted = convert(patch);
let total = 0;
for (let i = 0; i < converted.hunks.length; i++) total += converted.hunks[i].count + converted.hunks[i].lines.length;
console.log(total, converted.hunks[0].lines.length);
