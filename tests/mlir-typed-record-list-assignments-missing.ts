export {};

interface Row { value: number }

function makeRows(): Row[] {
    const rows: Row[] = [];
    rows.push({ value: 10 });
    return rows;
}

function read(assign: boolean): number {
    let rows!: Row[];
    if (assign) rows = makeRows();
    return rows.length;
}

console.log(read(true));
try {
    read(false);
} catch (error) {
    console.log(error instanceof TypeError);
}
