export {};

function makeRows(empty: boolean): string[][] {
    console.log("make rows", empty);
    const rows: string[][] = [];
    if (!empty) rows.push(["first"], ["skip"], ["stop"], ["unreached"]);
    return rows;
}

function run(): number {
    let count: number = 0;
    scan: for (const row of makeRows(false)) {
        if (row[0] === "skip") continue scan;
        if (row[0] === "stop") break scan;
        count += row[0].length;
    }
    for (const row of makeRows(true)) count += row.length;
    return count;
}

function makeCounter(): (row: readonly string[]) => number {
    let count: number = 0;
    return (row: readonly string[]): number => count += row[0].length;
}

function grow(): number {
    const rows: string[][] = [];
    rows.push(["a"], ["bb"]);
    const alias: string[][] = rows;
    let count: number = 0;
    const addRow: (row: readonly string[]) => number = makeCounter();
    for (const row of rows) {
        if (row[0] === "a") alias.push(["cccc"]);
        if (row[0] === "bb") continue;
        count = addRow(row);
    }
    return count;
}

function key(): number {
    console.log("key before missing row");
    return 0;
}

function missing(): number {
    const rows: string[][] = [];
    rows.push(["ok"], rows[9]);
    let count: number = 0;
    try {
        for (const row of rows) count += row[key()].length;
    } catch {
        console.log("missing row");
    }
    return count;
}

console.log(run(), grow(), missing());
