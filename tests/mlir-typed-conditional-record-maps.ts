export {};

interface Row { value: number }
interface Rows { name: string; rows: Row[] }

function add(input: Rows): Rows;
function add(input: Rows[]): Rows[];
function add(input: Rows | Rows[]): Rows | Rows[] {
    if (Array.isArray(input)) return input.map(row => add(row));
    return { ...input, rows: input.rows.map(row => ({ ...row, value: row.value + 2 })) };
}

function multiply(input: Rows): Rows;
function multiply(input: Rows[]): Rows[];
function multiply(input: Rows | Rows[]): Rows | Rows[] {
    if (Array.isArray(input)) return input.map(row => multiply(row));
    return { ...input, rows: input.rows.map(row => ({ ...row, value: row.value * 3 })) };
}

function adapt(input: Rows, mode: number): Rows {
    if (mode === 1) input = add(input);
    else if (mode === 2) input = multiply(input);
    return input;
}

function adaptLocal(input: Rows, mode: number): Rows {
    let result: Rows = input;
    if (mode === 1) result = add(result);
    else if (mode === 2) result = multiply(result);
    return result;
}

const initial: Rows = { name: "sample", rows: [{ value: 4 }, { value: 5 }] };
const changed = adapt(initial, 1);
const changedLocal = adaptLocal(initial, 2);
console.log(adapt(initial, 0) === initial, adaptLocal(initial, 0) === initial);
console.log(changed.name, changed.rows[0].value, changedLocal.rows[1].value, initial.rows[0].value);
console.log(changed === initial, changedLocal.rows[0] === initial.rows[0]);
