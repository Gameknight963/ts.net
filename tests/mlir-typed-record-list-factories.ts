export {};

type Entry = { id: number } & { size: number };

function makeEntry(id: number): Entry {
    console.log("make", id);
    if (id < 0) throw new Error("invalid entry");
    if (id === 0) return { id, size: 1 };
    return { id, size: id * 2 };
}

function collect(): void {
    const entries: Entry[] = [];
    const first = makeEntry(0);
    entries.push(first);
    for (let id = 1; id <= 2; id++) entries.push(makeEntry(id));
    first.size = 7;
    for (let i = 0; i < entries.length; i++) {
        const entry = entries[i];
        console.log(entry.id, entry.size);
    }
}

collect();
