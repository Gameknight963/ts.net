export {};

interface Row { value: number }

function makeRows(): any[] {
    const rows: Row[] = [{ value: 3 }];
    const widened = rows as any[];
    widened[0] = [{ value: 8 }, { value: 9 }];
    return widened;
}

function read(row: Row | Row[]): number {
    if (Array.isArray(row)) return row.length;
    return row.value;
}

const [first] = makeRows();
console.log(read(first));
