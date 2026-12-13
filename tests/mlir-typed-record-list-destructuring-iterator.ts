export {};

type Entry = { label: string; rank: number };
const entries: Entry[] = [{ label: "indexed", rank: 1 }];
entries[Symbol.iterator] = function* (): Generator<Entry, undefined, unknown> {
    yield { label: "iterator", rank: 2 };
    return undefined;
};
const [entry] = entries;
console.log(entry.label, entry.rank);
