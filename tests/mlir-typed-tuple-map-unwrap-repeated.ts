export {};

type Entries = Record<string, Uint8Array | [Uint8Array, { level: number }]>;

function print(entries: Entries): void {
    for (const key in entries) {
        let entry = entries[key];
        for (let attempt = 0; attempt < 2; attempt++) {
            if (Array.isArray(entry)) {
                console.log("unwrapped", entry[1].level);
                entry = entry[0];
            }
            console.log(Array.isArray(entry), entry[0]);
        }
    }
}

print({ "file.txt": [new Uint8Array([7]), { level: 4 }] });
