export {};

interface Entry { value: number; label: string }

function read(index: number): number {
    const entry = entries[index];
    console.log("read", index);
    return entry.value + entry.label.length;
}

try { read(0); } catch { console.log("array not initialized"); }
const entries: Entry[] = [{ value: 7, label: "first" }];
const other: { value: number }[] = [{ value: 2 }, { value: 9 }];

function append(value: number): number {
    return entries.push({ value, label: "last" });
}
function total(index: number): number {
    return read(index) + other[index].value;
}

console.log(total(0));
console.log(append(4), total(1));
try { read(1.5); } catch { console.log("fractional index"); }
try { read(2); } catch { console.log("missing index"); }

function buildEntries(count: number): Entry[] {
    const result: Entry[] = [];
    for (let i: number = 0; i < count; ++i)
        result.push({ value: i + 10, label: "built" });
    return result;
}

function readReturned(): number {
    return returnedEntries[0].value + returnedEntries[0].label.length;
}

try { readReturned(); } catch { console.log("returned array not initialized"); }
const returnedEntries: Entry[] = buildEntries(2);
const sharedEntries = returnedEntries;
console.log(readReturned());
console.log(sharedEntries[1].value, sharedEntries[1].label);

const suppliedEntries: Entry[] = [{ value: 9, label: "given" }];

function readDefault(rows: Entry[] = []): number {
    return rows.length === 0 ? 0 : rows[0].value + rows[0].label.length;
}

function readSupplied(): number {
    return suppliedEntries[0].value;
}

console.log(readDefault(suppliedEntries), readDefault(), readSupplied());
