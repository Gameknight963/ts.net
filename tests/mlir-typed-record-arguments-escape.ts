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

function write(entry: Entry, value: number): number { return (entry.value = value); }
const setter: Entry = {
    get value(): number { return 0; },
    set value(value: number) { console.log("setter", value); }
};
console.log(write(plain, 6), plain.value, write(setter, 4), setter.value);
