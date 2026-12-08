export {};

interface Entry { value: number; name: string; active: boolean }

function read(entry: Entry): number {
    return entry.value + entry.name.length + (entry.active ? 1 : 0);
}

function forward(entry: Entry, count: number): number {
    const alias: Entry = entry;
    return count > 0 ? forward(alias, count - 1) : read(alias);
}

function readModule(): number { return forward(moduleEntry, 2); }

try { readModule(); } catch { console.log("module record not initialized"); }
const moduleEntry: Entry = { value: 10, name: "module", active: true };
console.log(readModule());

function observe(value: number): number { console.log("evaluate", value); return value; }

function run(): number {
    const local: Entry = { name: "local", active: observe(2) < 0, value: observe(4) };
    const alias: Entry = local;
    return forward(alias, 1) + read({ value: observe(6), active: observe(8) > 0, name: "direct" });
}
console.log(run());
