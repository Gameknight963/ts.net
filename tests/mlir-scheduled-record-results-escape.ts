interface Row {
    count: number;
}

function make(count: number): Row[] {
    const rows: Row[] = [];
    rows.push({ count });
    return rows;
}

function run(): void {
    const read = (rows: Row[]): number => rows[0].count;
    const helpers = [read];
    queueMicrotask(() => console.log("same helper", helpers[0] === read, helpers[0](make(7))));
}

run();
