export {};

type Hunk = { count: number; lines: string[] };
type Patch = { hunks: Hunk[] };

const patch: Patch = { hunks: [] };
for (let i = 0; i < 1000; i++)
    patch.hunks.push({ count: +(i + 1), lines: ["a"] });

function convert(value: Patch): Patch {
    return {
        ...value,
        hunks: value.hunks.map(hunk => ({
            ...hunk,
            lines: hunk.lines.map(line => line + "!")
        }))
    };
}

function work(): number {
    let total = 0;
    for (let pass = 0; pass < 50; pass++) {
        const converted = convert(patch);
        for (let index = 0; index < converted.hunks.length; index++)
            total += converted.hunks[index].count;
    }
    return total;
}

console.log(work());
