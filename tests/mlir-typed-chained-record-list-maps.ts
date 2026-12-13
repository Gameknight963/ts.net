export {};

interface Row { value: number }
interface Rows { name: string; rows: Row[] }

function add(input: Rows): Rows;
function add(input: Rows[]): Rows[];
function add(input: Rows | Rows[]): Rows | Rows[] {
    if (Array.isArray(input)) return input.map(row => add(row));
    console.log("add", input.name);
    return { ...input, rows: input.rows.map(row => ({ ...row, value: row.value + 2 })) };
}

function multiply(input: Rows): Rows;
function multiply(input: Rows[]): Rows[];
function multiply(input: Rows | Rows[]): Rows | Rows[] {
    if (Array.isArray(input)) return input.map(row => multiply(row));
    console.log("multiply", input.name);
    return { ...input, rows: input.rows.map(row => ({ ...row, value: row.value * 3 })) };
}

const initial: Rows = { name: "sample", rows: [{ value: 4 }, { value: 5 }] };
const result = multiply(add(initial));
console.log(result.name, result.rows.length, result.rows[0].value, result.rows[1].value);
console.log(initial === result, initial.rows[0] === result.rows[0], initial.rows[0].value);
