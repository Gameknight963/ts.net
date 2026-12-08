export {};

function build(): string[][] {
    const rows: string[][] = [];
    rows.push(["first"]);
    return rows;
}

function missing(): string {
    const rows: string[][] = build();
    const row: string[] = rows[99];
    return row[0];
}

console.log(missing());
