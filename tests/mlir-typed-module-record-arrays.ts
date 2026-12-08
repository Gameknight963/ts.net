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
