export {};

type Entry = { id: number } & { size: number };

function makeEntry(id: number): Entry | undefined {
    return id < 0 ? undefined : { id, size: 2 };
}

function collect(): void {
    const entries: (Entry | undefined)[] = [];
    entries.push(makeEntry(-1), makeEntry(1));
    console.log(entries.length, 0 in entries, entries[0] === undefined, entries[1]?.size);
}

collect();
