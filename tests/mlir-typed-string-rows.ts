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
    console.log(Array.isArray(first), Array.isArray(missing));
    console.log("before read");
    try { console.log(missing[key()]); } catch { console.log("missing index"); }
    try { missing.push("abc".slice(key())); } catch { console.log("missing receiver"); }
    return rows.length;
}
console.log(run());

function makeReader(label: string) {
    function read(mode: number): string[][] {
        if (mode === 0) return [];
        let row: string[] = [label];
        if (mode === 1) {
            const rows: string[][] = [row];
            row.push("same row");
            row = ["next row"];
            console.log(row[0]);
            return rows;
        }
        const rows: string[][] = [];
        rows.push(row);
        return rows;
    }
    return { read };
}

function readRows(): number {
    const reader = makeReader("row");
    const empty = reader.read(0);
    const literal = reader.read(1);
    const appended = reader.read(2);
    console.log(empty.length, literal[0][1], appended[0][0]);
    return literal.length;
}

console.log(readRows());

function rowBuffer() {
    let row: string[] = [];
    function append(value: string): void { row.push(value); }
    function take(): string[][] {
        if (row.length === 0) return [];
        const rows: string[][] = [row];
        row = [];
        return rows;
    }
    return { append, take };
}

function drainRows(): number {
    const first = rowBuffer();
    const second = rowBuffer();
    first.append("one");
    second.append("other");
    const saved = first.take();
    first.append("two");
    const next = first.take();
    console.log(saved[0][0], next[0][0], second.take()[0][0], first.take().length);
    return next.length;
}

console.log(drainRows());
