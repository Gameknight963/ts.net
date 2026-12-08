export {};

function build(): string[][] {
    const rows: string[][] = [];
    rows.push(["first"]);
    return rows;
}

function read(present: boolean): number {
    const rows: string[][] = build();
    return (present ? rows[0] : rows[99]).length;
}

console.log(read(true));
try { console.log(read(false)); }
catch (error) { console.log(error instanceof TypeError); }
