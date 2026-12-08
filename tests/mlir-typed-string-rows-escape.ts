export {};

function build(): string[][] {
    const rows: string[][] = [];
    rows.push(["first"]);
    return rows;
}

function run(): string {
    const rows: string[][] = build();
    rows[0] = ["replacement"];
    return rows[0][0];
}
console.log(run());
