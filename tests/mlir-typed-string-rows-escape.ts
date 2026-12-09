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

function makeBuffer() {
    const row: string[] = ["initial"];
    function append(value: string): void { row.push(value); }
    function expose(): string[] { return row; }
    return { append, expose };
}

const buffer = makeBuffer();
const exposed = buffer.expose();
exposed.push("outside");
buffer.append("inside");
console.log(buffer.expose() === exposed, exposed.join(","));
