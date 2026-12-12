export {};

type Entries = Record<string, [Uint8Array, { level: number }]>;

function print(entries: Entries): void {
    for (const key in entries) {
        const entry = entries[key];
        entry[0] = new Uint8Array([9]);
        console.log(entries[key][0][0], entry[1].level);
    }
    const absent = entries["missing"];
    console.log(absent === undefined);
    try {
        console.log(absent[0]);
    } catch (error) {
        console.log(error instanceof TypeError);
    }
}

print({ "file.txt": [new Uint8Array([7]), { level: 4 }] });
