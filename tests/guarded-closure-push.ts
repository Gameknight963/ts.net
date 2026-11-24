export {};

function collect(): (() => number)[] {
    const callbacks: (() => number)[] = [];
    for (let i = 0; i < 8; i++) callbacks.push(() => i);
    return callbacks;
}
console.log('captures', collect().map(read => read()).join(','));
function captureNegativeZero(): boolean {
    const callbacks: (() => number)[] = [];
    for (let i = -0; i < 1; i++) callbacks.push(() => i);
    return Object.is(callbacks[0](), -0);
}
console.log('negative zero', captureNegativeZero());

const changed: (() => number)[] = [];
for (let i = 0; i < 4; i++) { changed.push(() => i); i += 0.5; }
console.log('mutated', changed.map(read => read()).join(','));

let checks = 0;
const condition: (() => number)[] = [];
function below(value: number): boolean { checks++; return value < 3; }
for (let i = 0; below(i); i++) condition.push(() => i);
console.log('condition', checks, condition.map(read => read()).join(','));

let updates = 0;
const update: (() => number)[] = [];
for (let i = 0; i < 3; (i++, updates++)) update.push(() => i);
console.log('update', updates, update.map(read => read()).join(','));

const empty: (() => number)[] = [];
for (let i = 0; i < 0; i++) empty.push(() => i);
const fraction: (() => number)[] = [];
for (let i = 0; i < 2.5; i++) fraction.push(() => i);
console.log('bounds', empty.length, fraction.map(read => read()).join(','));

const original = Object.getOwnPropertyDescriptor(Array.prototype, 'push')!;
let ownCalls = 0;
const own: (() => number)[] = [];
own.push = function(this: (() => number)[], ...items: (() => number)[]): number {
    ownCalls++;
    return original.value.apply(this, items);
};
for (let i = 0; i < 3; i++) own.push(() => i);
console.log('own push', ownCalls, own.map(read => read()).join(','));

const negative: (() => number)[] = [];
for (let i = 0; i < -2; i++) negative.push(() => i);
const nan: (() => number)[] = [];
for (let i = 0; i < NaN; i++) nan.push(() => i);
const unbounded: (() => number)[] = [];
for (let i = 0; i < Infinity; i++) { unbounded.push(() => i); if (i === 2) break; }
console.log('other bounds', negative.length, nan.length, unbounded.map(read => read()).join(','));

let reads = 0;
let result: (() => number)[];
try {
    Object.defineProperty(Array.prototype, 'push', {
        configurable: true,
        get() { reads++; return original.value; }
    });
    result = collect();
} finally { Object.defineProperty(Array.prototype, 'push', original); }
console.log('lookup', reads, result!.map(read => read()).join(','));

let writes = 0;
try {
    Object.defineProperty(Array.prototype, '2', {
        configurable: true,
        set(this: any, value: any) {
            writes++;
            Object.defineProperty(this, '2', { value, writable: true, enumerable: true, configurable: true });
        }
    });
    result = collect();
} finally { delete (Array.prototype as any)[2]; }
console.log('setter', writes, result!.map(read => read()).join(','));

function beyondReservationLimit(): number {
    const callbacks: (() => number)[] = [];
    for (let i = 0; i < 1048577; i++) callbacks.push(() => i);
    return callbacks[0]() + callbacks[1048576]();
}
console.log('large fallback', beyondReservationLimit());
