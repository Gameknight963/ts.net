export {};

interface Hints { "*": number; "_": number }
interface Frame { source: string; hints: Hints; last: number }

function scan(source: string): Frame {
    const hints: Hints = { "*": -1, _: -1 };
    let last = -1;
    for (let index = 0; index < source.length; index++) {
        const key = source[index];
        if (key !== "*" && key !== "_") continue;
        hints[key] = index;
        last = index;
    }
    return { source, hints, last };
}

class Key { id = 7; }
const key = new Key();
const other = new Key();
const stacks = new WeakMap<Key, Frame[]>();

function begin(key: Key, source: string): void {
    const stack = stacks.get(key);
    if (stack) stack.push(scan(source));
    else stacks.set(key, [scan(source)]);
}

function end(key: Key): void {
    const stack = stacks.get(key);
    if (!stack) return;
    stack.pop();
    if (stack.length === 0) stacks.delete(key);
}

function read(key: Key, source: string): number {
    const frame = stacks.get(key)?.at(-1);
    if (frame && frame.source === source) return frame.last;
    return scan(source).last;
}

begin(key, "a*");
begin(key, "b__");
begin(other, "c*_");
console.log(read(key, "b__"), read(other, "c*_"), read(other, "none"));
end(key);
console.log(read(key, "a*"));
end(key);
console.log(stacks.has(key), stacks.has(other));
