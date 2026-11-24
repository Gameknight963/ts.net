export {};
function sum(callbacks: (() => number)[]): number {
    let total = 0;
    for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    return total;
}
function suffix(callbacks: (() => number)[]): number {
    let total = 10;
    for (let i = 2; i < callbacks.length; i++) total += callbacks[i]();
    return total;
}
function capture(value: number): () => number { return () => value; }
function twice(value: number): number { return value * 2; }
console.log('empty', sum([]), suffix([]));
const emptyBody = [1, 2];
for (let i = 0; i < emptyBody.length; i++);
console.log('empty-body', emptyBody.length);
console.log('mixed-pure', sum([capture(2), () => 3, () => twice(4), capture(5)]));
console.log('suffix', suffix([capture(1), capture(2), capture(3), capture(4)]));
console.log('numbers', sum([capture(NaN)]), sum([capture(Infinity)]), sum([capture(-0)]));
const missing = function(value: number): number { return value; };
console.log('missing', sum([capture(1), missing as () => number]));
const defaults = function(value: number = 8): number { return value; };
console.log('default', sum([capture(1), defaults]));

let trace = '';
const shrink = [capture(2), function(): number { trace += 'shrink;'; shrink.length = 2; return 3; }, capture(100)];
console.log('shrink', sum(shrink), trace);
trace = '';
const grow = [capture(2), function(): number { trace += 'grow;'; grow.push(capture(7)); return 3; }];
console.log('grow', sum(grow), trace);
trace = '';
const replace = [capture(2), function(): number { trace += 'replace;'; replace[2] = capture(9); return 3; }, capture(100)];
console.log('replace', sum(replace), trace);
trace = '';
let mutable = [capture(2), function(): number { trace += 'swap;'; mutable = [capture(8), capture(8), capture(9)]; return 3; }, capture(100)];
function globalSum(): number {
    let total = 0;
    for (let i = 0; i < mutable.length; i++) total += mutable[i]();
    return total;
}
console.log('swap-binding', globalSum(), trace);

trace = '';
const sparse = [capture(2), capture(3), capture(4)];
delete (sparse as any)[1];
const inherited = Object.create(Array.prototype);
Object.defineProperty(inherited, '1', {get() {trace += 'get;'; return function(this: unknown): number {trace += this === sparse ? 'receiver;' : 'wrong;'; return 5;};}});
Object.setPrototypeOf(sparse, inherited);
console.log('inherited-hole', sum(sparse), trace);

trace = '';
const accessor = [capture(2), capture(3)];
Object.defineProperty(accessor, '1', {get() {trace += 'own;'; return capture(8);}});
console.log('own-accessor', sum(accessor), trace);

const receiver = [capture(2), function(this: unknown): number { return this === receiver ? 5 : 500; }];
console.log('receiver', sum(receiver));
function bound(this: {value: number}): number { return this.value; }
console.log('bound', sum([capture(2), bound.bind({value: 8})]));
function args(): number { return arguments.length; }
console.log('arguments', sum([capture(2), args]));

trace = '';
const proxy = new Proxy(() => 3, {apply(target, receiver, values) { trace += values.length + ':'; return 7; }});
console.log('proxy', sum([capture(2), proxy, capture(4)]), trace);
trace = '';
const like: any = {0: capture(2), 1: function(this: unknown): number {return this === like ? 5 : 500;}, get length() {trace += 'length;'; return 2;}};
function sumLike(callbacks: any): number {
    let total = 0;
    for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    return total;
}
console.log('array-like', sumLike(like), trace);

trace = '';
const thrown = [capture(2), function(): number {trace += 'throw;'; throw 9;}, capture(100)];
try { console.log(sum(thrown)); } catch (error) {console.log('throw', error, trace);}
// Earlier callbacks must finish before reading the still-uninitialized binding.
try {
    const tdz = [capture(2), () => late];
    console.log(sum(tdz));
    const late = 7;
} catch { console.log('tdz'); }

trace = '';
const removed = [capture(2), function(): number {trace += 'delete;'; delete (removed as any)[2]; return 3;}, capture(4)];
try { console.log(sum(removed)); } catch {console.log('deleted-call', trace);}
try { console.log(sum([capture(2), 4 as any])); } catch {console.log('not-callable');}

// These bodies deliberately use the ordinary path.
function withArguments(callbacks: ((value: number) => number)[]): number {
    let total = 0;
    for (let i = 0; i < callbacks.length; i++) total += callbacks[i](i);
    return total;
}
console.log('with-arguments', withArguments([value => value + 1, value => value + 2]));
function multiple(callbacks: (() => number)[]): number {
    let total = 0;
    for (let i = 0; i < callbacks.length; i++) {total += callbacks[i](); trace += i;}
    return total;
}
trace = '';
console.log('multiple-statements', multiple([capture(2), capture(3)]), trace);

function caught(callbacks: (() => number)[]): number {
    let total = 0;
    try {
        for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    } catch {console.log('caught-prefix', total);}
    finally {console.log('finally-prefix', total);}
    return total;
}
console.log('caught-impure', caught([capture(2), () => {throw 9;}]));
try {
    const callbacks = [capture(2), () => later];
    console.log('caught-pure', caught(callbacks));
    const later = 9;
} catch {console.log('unexpected-outer-catch');}
function nullable(callbacks: (() => number)[], total: number): number {
    for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    return total;
}
console.log('nullable', nullable([], undefined as any), nullable([capture(2)], undefined as any), nullable([capture(2)], 3));
console.log('negative-zero', Object.is(nullable([], -0), -0));
function narrowedAny(callbacks: (() => number)[], total: any): any {
    if (typeof total === 'number') {
        for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    }
    return total;
}
function narrowedUnion(callbacks: (() => number)[], total: number | string): number | string {
    if (typeof total === 'number') {
        for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    }
    return total;
}
function narrowedLocal(callbacks: (() => number)[]): unknown {
    let total: unknown = 4;
    if (typeof total === 'number') {
        for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    }
    return total;
}
console.log('narrowed-storage', narrowedAny([capture(2)], 3), narrowedAny([capture(2)], 'text'), narrowedUnion([capture(2)], 5), narrowedUnion([], 'text'), narrowedLocal([capture(2)]));
