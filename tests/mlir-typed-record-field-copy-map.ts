export {};

interface Row { value: number; label: string }
interface Patch { rows: Row[] }

function copyRows(patch: Patch): Row[] {
    const mapped: Row[] = patch.rows.map((row, index) => ({ ...row, value: row.value + 10 + index }));
    console.log(patch.rows[0].value, mapped.length);
    return mapped;
}

const source: Patch = { rows: [{ value: 1, label: "one" }, { value: 2, label: "two" }] };
const mapped = copyRows(source);
console.log(mapped[0].value, mapped[1].value, mapped[1].label);
console.log(source.rows[0] === mapped[0], source.rows[0].value);
