export {};

interface Hints { "*": number; "_": number }
interface Frame { source: string; hints: Hints }

function scan(source: string): Frame {
    const hints: Hints = { "*": -1, _: -1 };
    for (let i = 0; i < source.length; i++) {
        const char = source[i];
        if (char === "*" || char === "_") hints[char] = i;
    }
    return { source, hints };
}

class Key { id = 1; }
const key = new Key();
const store = new WeakMap<Key, Frame[]>();
store.set(key, [scan("cached* and _")]);

function last(key: Key, source: string, delimiter: "*" | "_"): number {
    const frame = store.get(key)?.at(-1);
    if (frame && frame.source === source) return frame.hints[delimiter];
    return scan(source).hints[delimiter];
}

function prefix(value: string): number {
    const first = value[0];
    if (first !== "*" && first !== "_") return -2;
    return last(key, value, first);
}

function local(first: boolean): number {
    const hints = { left: 3, right: 5 };
    const name = first ? "left" : "right";
    return hints[name];
}

interface Link { left: number; right: number; next?: Link }
function linked(first: boolean): number {
    const child: Link = { left: 3, right: 4 };
    const root: Link = { left: 1, right: 2, next: child };
    const key = first ? "left" : "right";
    return root.next![key];
}

console.log(last(key, "cached* and _", "*"), last(key, "cached* and _", "_"));
console.log(prefix("*xx*"), prefix("_x__"), prefix("xxx"));
console.log(local(true), local(false));
console.log(linked(true), linked(false));
