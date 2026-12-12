export {};

type Entry = Uint8Array | Entries | [Uint8Array | Entries, number];
type Entries = { [name: string]: Entry };

function option(level: number): number {
    console.log("option", level);
    return level;
}

function visit(entries: Entries): number {
    let total = 0;
    for (const key in entries) {
        let value = entries[key], level = 0;
        if (Array.isArray(value)) level = value[1], value = value[0];
        if (ArrayBuffer.isView(value)) {
            console.log(key, value.length, level);
            total += value.length + level;
        } else {
            console.log(key, level);
            total += visit(value as Entries);
        }
    }
    return total;
}

console.log(visit({ folder: [{
    file: [new Uint8Array([5]), option(1)],
    empty: [{}, option(2)],
    raw: new Uint8Array(0),
}, option(3)] }));

type OrdinaryEntries = { [name: string]: [{ count: number }, number] };

function printOrdinary(entries: OrdinaryEntries): void {
    for (const key in entries) {
        const pair = entries[key];
        console.log(key, pair[0].count, pair[1]);
    }
}

printOrdinary({ row: [{ count: 7 }, 4] });
