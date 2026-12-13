export {};

interface Row { value: number }

function makeRows(): Row[] {
    const rows: Row[] = [{ value: 3 }];
    rows[Symbol.iterator] = function* (): ArrayIterator<Row> {
        yield [{ value: 8 }, { value: 9 }] as unknown as Row;
    };
    return rows;
}

function read(row: Row | Row[]): number {
    if (Array.isArray(row)) return row.length;
    return row.value;
}

const [first] = makeRows();
console.log(read(first));
