export {};

interface Row { value: number; label: string }
const rows: Row[] = [{ value: 1, label: "one" }, { value: 2, label: "two" }];
const mapped: Row[] = rows.map(row => ({ ...row, value: (row.value += 10) }));
console.log(rows[0].value, mapped[0].value, rows[0] === mapped[0]);
