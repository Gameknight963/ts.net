export {};

function describe(rows: readonly string[][]): string {
    return rows[0][0];
}

function work(): string {
    const rows: string[][] = [];
    rows.push(["typed"]);
    const other: string[][] = [["other"]];
    return describe(rows) + "," + describe(other);
}

console.log(work());
