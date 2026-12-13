export {};

interface Frame { text: string }
class Key { id = 7; }
const key = new Key();
const missing = new Key();
const stacks = new WeakMap<Key, Frame[]>();
const stack = [{ text: "first" }, { text: "last" }];
stacks.set(key, stack);

function observeIndex(): number {
    console.log("index evaluated");
    return -1;
}

function report(key: Key, index: number): void {
    const frame = stacks.get(key)?.at(index);
    if (frame) console.log(frame.text);
    else console.log("missing");
}

function inspectLast(key: Key): void {
    const frame = stacks.get(key)?.at(-1);
    if (frame && frame.text !== "") console.log(frame.text);
    else console.log("empty or missing");
}

function observeOptional(key: Key): void {
    const frame = stacks.get(key)?.at(observeIndex());
    if (frame) console.log(frame.text);
}

function shrink(): number {
    stack.pop();
    return -1;
}

inspectLast(missing);
inspectLast(key);
observeOptional(missing);
observeOptional(key);
report(key, -1.9);
report(key, -0.5);
report(key, NaN);
report(key, Infinity);
report(key, -Infinity);
report(key, -2147483648);
report(key, 4294967296);
report(key, 0);
const latest = stack.at(shrink());
if (latest) console.log(latest.text);
stack.pop();
inspectLast(key);

try {
    const rows = stacks.get(missing) as Frame[];
    const row = rows.at(observeIndex());
    if (row) console.log(row.text);
} catch {
    console.log("ordinary missing");
}
