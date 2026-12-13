export {};

interface Row { value: number; label: string }
interface Patch { rows: Row[] }

function copyRows(patch: Patch): Row[] {
    return patch.rows.map(row => ({ ...row, value: row.value + 10 }));
}

const mapped = copyRows({ rows: [{ value: 1, label: "one" }] });
mapped.push({ value: 2, label: "two" });
console.log(mapped.length, mapped[0].value, mapped[1].label);
