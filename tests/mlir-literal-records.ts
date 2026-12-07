export {};
const identity = {};
function record(value: any): any { return { type: 'text', raw: value, text: 'body' }; }
for (const value of [undefined, null, 3, -0, NaN, identity, 'hello', true, Symbol('value'), 42n, () => 7]) {
    const item = record(value);
    console.log(item.type, Object.is(item.raw, value), Object.hasOwn(item, 'raw'),
        Object.getPrototypeOf(item) === Object.prototype, 'toString' in item,
        item instanceof Object, item.constructor === Object);
    item.raw = undefined;
    console.log(item.raw === undefined, Object.hasOwn(item, 'raw'));
    item.raw = null;
    console.log(item.raw === null);
    item.raw = 7;
    item.raw++;
    console.log(item.raw, JSON.stringify(item));
}
const first = record('first'), second = record('second');
first.raw = undefined;
console.log(first.raw === undefined, second.raw, Object.keys(first).join(','));
delete first.type;
first.type = 'again';
console.log(Object.keys(first).join(','), first.type, second.type);
const described = record('old');
Object.defineProperty(described, 'raw', { get() { return 'getter'; }, configurable: true });
console.log(described.raw, Object.keys(described).join(','));
delete described.raw;
described.raw = 'new';
console.log(described.raw, Object.keys(described).join(','));
const inherited = record('own');
Object.setPrototypeOf(inherited, { inherited: 9 });
console.log(inherited.inherited, 'inherited' in inherited, inherited.raw, Object.hasOwn(inherited, 'inherited'));
const frozen = Object.freeze(record('frozen'));
try { frozen.raw = 'changed'; } catch { console.log('frozen'); }
console.log(frozen.raw, Object.isFrozen(frozen));
const sealed = Object.seal(record('sealed'));
sealed.raw = 'written';
try { sealed.extra = 1; } catch { console.log('sealed'); }
console.log(sealed.raw, Object.keys(sealed).join(','));
const copied = { ...record('copy') };
console.log(copied.raw, copied.type, Object.keys(copied).join(','));
let effects = '';
function step(name: string): string { effects += name; return name; }
const ordered = { first: step('a'), nested: { value: step('b') }, last: step('c') };
console.log(effects, ordered.nested.value);
const named = { fn: function () {}, arrow: () => 1, ctor: class {} };
console.log(named.fn.name, named.arrow.name, named.ctor.name);
const unusual = { '': undefined, '\0': null, '\uD800': identity, '\u{10000}': 3 };
console.log(unusual[''] === undefined, unusual['\0'] === null,
    unusual['\uD800'] === identity, unusual['\u{10000}'], Object.keys(unusual).length);
console.log(({ a: 1 }).a, ({ a: 1, b: 2 }).b, ({ a: 1, b: 2, c: 3, d: 4 }).d);
const wide = { a: 1, b: 2, c: 3, d: 4, e: 5 };
const key = 'computed';
const fallback = { [key]: 8, ...wide, get value(): number { return this.e; }, method(): number { return this.a; } };
console.log(fallback.computed, fallback.value, fallback.method(), Object.keys(fallback).join(','));
const proto = { inherited: 'prototype' };
const explicit = { __proto__: proto, raw: 'own' } as any;
console.log(explicit.inherited, explicit.raw, Object.getPrototypeOf(explicit) === proto);

interface PackedToken { kind: string; width: number; raw: string }
let retainedToken: PackedToken | undefined;
function exposedTokens(): number {
    const tokens: PackedToken[] = [];
    for (let i = 0; i < 4; i++) tokens.push({ kind: "retained", width: i, raw: "original" });
    let total = 0;
    for (let i = 0; i < tokens.length; i++) {
        const token = tokens[i];
        retainedToken = token;
        total += token.width;
    }
    return total;
}
function currentToken(): PackedToken | undefined { return retainedToken; }
console.log(exposedTokens(), currentToken()?.raw, currentToken()?.width);

function possiblyMissingToken(input: string): number {
    const tokens: PackedToken[] = [];
    for (let i = 0; i < 4; i++) tokens.push({ kind: input, width: i, raw: "source" });
    let total = 0;
    for (let i = 0; i < tokens.length; i++) {
        const token = tokens[i];
        total += token.kind.length;
    }
    return total;
}
console.log(possiblyMissingToken("word"));
try { possiblyMissingToken(undefined as any); }
catch (error) { console.log(error instanceof TypeError); }

function readNumber(row: { raw: number }): number { return row.raw; }
const numeric = { raw: -0, count: 1 };
console.log(Object.is(readNumber(numeric), -0));
numeric.raw = NaN;
console.log(Number.isNaN(readNumber(numeric)));
numeric.raw = undefined as any;
console.log(readNumber(numeric) === undefined);
Object.defineProperty(numeric, 'raw', { get() { return 42; }, configurable: true });
console.log(readNumber(numeric));
delete (numeric as { raw?: number }).raw;
Object.setPrototypeOf(numeric, { raw: 27 });
console.log(readNumber(numeric), readNumber(Object.freeze({ raw: 6 })));

function localRecordArray(input: number): number {
    const entries: { value: number }[] = [{ value: input + 1 }, { value: input + 2 }];
    return entries[1].value;
}
console.log(localRecordArray(8));

function recordAt(index: number): { value: number } | undefined {
    const entries: { value: number }[] = [{ value: 1 }];
    return entries[index];
}
console.log(recordAt(0)?.value, recordAt(1) === undefined, recordAt(0.5) === undefined);

const aliasEntry = { value: 1 };
const aliasEntries = [aliasEntry, aliasEntry];
aliasEntries[0].value = 9;
console.log(aliasEntries[0] === aliasEntries[1], aliasEntry.value);

function scanRecords(offset: number, visits: number): number {
    const entries: { value: number }[] = [{ value: offset }, { value: offset + 3 }];
    let total: number = 0;
    for (let visit = 0; visit < visits; visit++) {
        for (let index = 0; index < entries.length; index++) {
            total += entries[index].value;
        }
    }
    return total;
}
console.log(scanRecords(4, 3), scanRecords(4, 0));

function scanOffset(): number {
    const entries: { value: number }[] = [{ value: 4 }, { value: 7 }];
    let total: number = 0;
    for (let index = 0; index < entries.length; index++)
        total += entries[index + 1].value;
    return total;
}
try { scanOffset(); } catch (error) { console.log(error instanceof TypeError); }

function scanDescending(): number {
    const entries: { value: number }[] = [{ value: 3 }, { value: 7 }];
    let total: number = 0;
    for (let index = 1; index >= 0; index--) total = total * 10 + entries[index].value;
    return total;
}
console.log(scanDescending());

function scanWithFraction(): number {
    const entries: { value: number }[] = [{ value: 8 }, { value: 6 }];
    let total: number = 0;
    for (let index: number = 0; index < entries.length; index++)
        total += entries[index].value * (index + 0.25);
    return total;
}

function scanFromNegativeZero(): number {
    const entries: { value: number }[] = [{ value: 4 }, { value: 7 }];
    let total: number = 0;
    for (let index: number = -0; index < entries.length; index++)
        total += entries[index].value + (Object.is(index, -0) ? 10 : 0);
    return total;
}
console.log(scanWithFraction(), scanFromNegativeZero());
