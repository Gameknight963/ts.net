export {};

type Entry = Uint8Array | Entries | [Uint8Array | Entries, number];
type Entries = { [name: string]: Entry };

function note(value: number): number {
    console.log("initialized", value);
    return value;
}

function visit(entries: Entries): void {
    for (const key in entries) {
        let value = entries[key], level = 0;
        if (Array.isArray(value)) level = value[1], value = value[0];
        if (ArrayBuffer.isView(value)) console.log(key, value.length, level);
        else {
            console.log(key, level);
            visit(value as Entries);
        }
    }
}

function run(): void {
    const shared: Entries = { leaf: [new Uint8Array([5]), note(4)] };
    visit({ first: shared, second: shared });
}

run();
