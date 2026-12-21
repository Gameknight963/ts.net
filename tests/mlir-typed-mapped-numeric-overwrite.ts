type Hunk = { count: number; lines: string[] };

const hunks: Hunk[] = [];
for (let i = 0; i < 4; i++) hunks.push({ count: i + 1, lines: ["x"] });

function increaseCounts(values: Hunk[]): Hunk[] {
    return values.map(hunk => ({
        ...hunk,
        count: hunk.count + 10
    }));
}

const updated = increaseCounts(hunks);
let total = 0;
for (let i = 0; i < updated.length; i++) total += updated[i].count;
console.log(total);
