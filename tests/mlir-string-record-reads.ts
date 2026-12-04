export {};

interface Row { kind: string; raw: string; }

function read(row: Row): unknown { return row.raw; }
function optional(row: { raw?: string }): unknown { return row.raw; }
function choose(row: Row, keep: boolean): Row | undefined { return keep ? row : undefined; }
function narrowed(row: Row, keep: boolean): unknown {
    const selected = choose(row, keep);
    return selected === undefined ? 'missing' : selected.raw;
}

const row = { kind: 'text', raw: 'first' };
console.log(read(row), read({ raw: 'reordered', kind: 'text' }));
row.raw = 'updated';
console.log(read(row));

const extra = { extra: 1, kind: 'text', raw: 'extra' };
const wide = { a: 1, b: 2, c: 3, kind: 'text', raw: 'wide' };
console.log(read(extra), read(wide), optional({}));

const dynamic = { kind: 'text', raw: 'initial' };
Object.defineProperty(dynamic, 'raw', { value: null, configurable: true });
console.log(read(dynamic) === null);
Object.defineProperty(dynamic, 'raw', { value: undefined, configurable: true });
console.log(read(dynamic) === undefined);

let effects = '';
Object.defineProperty(dynamic, 'raw', {
    get() { effects += 'getter '; return 'changed'; }, configurable: true
});
console.log(read(dynamic), effects);
delete (dynamic as Partial<Row>).raw;
Object.setPrototypeOf(dynamic, { get raw() { effects += 'inherited '; return 'prototype'; } });
console.log(read(dynamic), effects);

const proxy = new Proxy({ kind: 'text', raw: 'target' }, {
    get(target, key) { effects += String(key); return Reflect.get(target, key); }
});
console.log(read(proxy), effects);
console.log(narrowed(proxy, true), narrowed(proxy, false), effects);
