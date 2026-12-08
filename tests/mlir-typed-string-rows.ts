export {};

function build(empty: boolean): string[][] {
    const rows: string[][] = [];
    if (empty) return rows;

    let row: string[] = [];
    row.push("first");
    rows.push(row);
    rows.push(row);
    row.push("later");
    row = [];
    row.push("second");
    rows.push(row);
    return rows;
}

function key(): number {
    console.log("key");
    return 0;
}

function run(): number {
    const rows: string[][] = build(false);
    const first: string[] = rows[0];
    const repeated: string[] = rows[1];
    console.log(rows.length, first.length, repeated[1], rows[2][0], rows[-0][0]);
    console.log(build(true).length);

    const missing: string[] = rows[1.5];
    console.log("before read");
    try { console.log(missing[key()]); } catch { console.log("missing index"); }
    try { missing.push("abc".slice(key())); } catch { console.log("missing receiver"); }
    return rows.length;
}
console.log(run());
