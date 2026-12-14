export {};

const rows: { raw: string }[] = [];
rows[2] = { raw: "item" };
const result = rows.filter((row, index) => (console.log(index), row.raw !== ""));
console.log(result.length, result[0].raw);
