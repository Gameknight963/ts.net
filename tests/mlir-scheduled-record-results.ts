interface Row {
    count: number;
}

function make(count: number): Row[] {
    const rows: Row[] = [];
    rows.push({ count }, { count: count + 10 });
    return rows;
}

function run(start: number): void {
    const reverse = (rows: Row[]): Row[] => rows.reverse();
    const read = (rows: Row[]): number => reverse(rows)[0].count;
    console.log("synchronous", read(make(start)));
    queueMicrotask(() => console.log("scheduled", read(make(start + 1))));
}

run(3);
run(8);
