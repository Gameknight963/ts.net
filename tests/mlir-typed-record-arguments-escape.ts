export {};

interface Entry { value: number }

function read(entry: Entry): number { return entry.value; }
const plain: Entry = { value: 8 };
const accessor: Entry = { get value(): number { console.log("getter"); return 5; } };
console.log(read(plain), read(accessor));

function replace(entry: Entry): number {
    entry = { value: entry.value + 2 };
    return entry.value;
}
console.log(replace(plain), plain.value);
