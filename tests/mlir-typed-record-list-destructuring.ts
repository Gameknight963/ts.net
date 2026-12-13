export {};

type Entry = { label: string; rank: number };

function load(count: number): Entry[] {
    console.log("load", count);
    const entries: Entry[] = [];
    for (let index = 0; index < count; index++)
        entries.push({ label: "entry", rank: index + 1 });
    return entries;
}

function unpack(count: number): void {
    const [first] = load(count);
    const [, second] = load(count);
    console.log(first === undefined, second === undefined);
    if (first !== undefined) console.log(first.label, first.rank);
    if (second !== undefined) console.log(second.label, second.rank);
}

unpack(0);
unpack(1);
unpack(2);

try {
    const [missing] = load(0);
    console.log(missing.label);
} catch {
    console.log("missing element");
}
