export {};

function makeProcessor(): (row: readonly string[], index: number, read: boolean) => number {
    let seen: number = 0;
    return (row: readonly string[], index: number, read: boolean): number => {
        seen++;
        return read ? seen * 100 + row.length * 10 + row[index].length : seen;
    };
}

function argument(index: number): number {
    console.log("argument", index);
    return index;
}

function run(): number {
    const rows: string[][] = [];
    rows.push(["first", "second"]);
    const process: (row: readonly string[], index: number, read: boolean) => number = makeProcessor();
    const alias: (row: readonly string[], index: number, read: boolean) => number = process;
    console.log(process(rows[99], argument(1), false));
    try {
        alias(rows[99], argument(2), true);
    } catch {
        console.log("missing row");
    }
    return alias(rows[0], argument(0), true);
}

console.log(run());
