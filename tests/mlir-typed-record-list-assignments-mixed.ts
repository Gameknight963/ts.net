export {};

interface Row { value: number }

function makeRows(text: string): Row[] {
    const rows: Row[] = [];
    for (let i: number = 0; i < text.length; ++i) rows.push({ value: i + 10 });
    return rows;
}

function select(input: string | Row | [Row]): Row {
    let rows: Row[];
    if (typeof input === "string") rows = makeRows(input);
    else if (Array.isArray(input)) rows = input;
    else rows = [input];
    return rows[0];
}

console.log(select("ab").value, select({ value: 20 }).value, select([{ value: 30 }]).value);
