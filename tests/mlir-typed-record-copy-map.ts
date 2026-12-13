export {};

interface Row { value: number; label: string }

function trace(value: number): number {
    console.log("evaluate", value);
    return value + 100;
}

const rows: Row[] = [{ value: 1, label: "one" }, { value: 2, label: "two" }];
const mapped: Row[] = rows.map((row, index) => ({ ...row, value: row.value + 10 + index }));
// @ts-expect-error The spread overwrites value after trace runs.
const reordered: Row[] = rows.map(row => ({ value: trace(row.value), ...row }));
console.log(mapped.length, mapped[0].value, mapped[1].value, mapped[1].label);
console.log(rows[0] === mapped[0], rows[0].value, reordered[0].value);
const values: number[] = [5];
const optional: Row[] = rows.map((row, index) => ({ ...row, value: values[index] }));
console.log(optional[0].value, optional[1].value === undefined);
