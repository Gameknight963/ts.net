export {};

function append(rows: string[][], value: string): string[][] {
    rows.push([value]);
    return rows;
}

function argument(rows: string[][]): string {
    rows.push(["argument"]);
    return "call";
}

function report(rows: readonly string[][]): string {
    return rows[0][0] + "," + rows[1][0] + "," + rows[2][0] + "," + rows[3][0];
}

function work(): string {
    const rows: string[][] = [];
    rows.push(["first"]);
    const alias: string[][] = append(rows, argument(rows));
    append(alias, "last");
    return report(rows);
}

console.log(work());

function describe(rows: string[][]): string {
    return rows[0][0] + ":" + rows.length;
}

function createReader(label: string) {
    function read(): string[][] {
        const rows: string[][] = [];
        rows.push([label]);
        return rows;
    }
    function close(): string[][] {
        const rows: string[][] = [[label + " end"]];
        return rows;
    }
    return { read, close };
}

function readBoth(): string {
    const reader = createReader("start");
    const rows = reader.read();
    const same = rows;
    const finalRows = reader.close();
    console.log(rows.length, finalRows.length);
    return describe(same) + "," + describe(finalRows);
}

console.log(readBoth());
