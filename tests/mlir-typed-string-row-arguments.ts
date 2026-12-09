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
