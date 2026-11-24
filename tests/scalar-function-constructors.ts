export {};
export function kernel(count: number, offset: number): number {
    const Constructor: any = function(this: any, value: number): void {this.value = value;};
    let total = offset;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(i) as {value: number};
        total += item.value;
    }
    return total;
}
function arithmetic(count: number): number {
    const Constructor: any = function(this: any, x: number, y = 2): void {
        this.x = x + y; this.y = -x; this.x = x * y;
    };
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(i) as {x: number; y: number};
        total += item.x + item.y * 2 + i / 2;
    }
    return total;
}
function defaulted(count: number): number {
    const Constructor: any = function(this: any, value = 7): void {this.value = value;};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor() as {value: number};
        total += item.value;
    }
    return total;
}
function constantFields(count: number): number {
    const Constructor: any = function(this: any): void {this.value = -3;};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor() as {value: number};
        total += item.value;
    }
    return total;
}
function nullable(count: number, value: number): number {
    const Constructor: any = function(this: any, value: number): void {this.value = value;};
    let total = -0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(value) as {value: number};
        total += item.value;
    }
    return total;
}
function suppliedDefault(count: number, value: number): number {
    const Constructor: any = function(this: any, value = 7): void {this.value = value;};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(value) as {value: number};
        total += item.value;
    }
    return total;
}
function nonfinite(count: number): number {
    const Constructor: any = function(this: any, value: number): void {this.value = value;};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(i / (i - i)) as {value: number};
        total += item.value;
    }
    return total;
}
function escaping(): number {
    const Constructor: any = function(this: any, value: number): void {this.value = value;};
    const values: {value: number}[] = [];
    let total = 0;
    for (let i = 0; i < 3; i++) {
        const item = new Constructor(i) as {value: number};
        values.push(item);
        total += item.value;
    }
    values[0].value = 10;
    return total + values[0].value;
}
function changedPrototype(): number {
    const Constructor: any = function(this: any, value: number): void {this.value = value;};
    Constructor.prototype = {get value() {return 20;}, set value(value: number) {}};
    let total = 0;
    for (let i = 0; i < 3; i++) {
        const item = new Constructor(i) as {value: number};
        total += item.value;
    }
    return total;
}
function exposedPrototype(): number {
    const Constructor: any = function(this: any, value: number): void {this.value = value;};
    const first = new Constructor(-1);
    Object.defineProperty(Object.getPrototypeOf(first), 'value', {get() {return 30;}, set(value: number) {}});
    let total = 0;
    for (let i = 0; i < 3; i++) {
        const item = new Constructor(i) as {value: number};
        total += item.value;
    }
    return total;
}
function missing(): number {
    const Constructor: any = function(this: any, value: number): void {this.value = value;};
    let total = 0;
    for (let i = 0; i < 3; i++) {
        const item = new Constructor(i) as {value: number; missing: number};
        total += item.value + item.missing;
    }
    return total;
}
function arrow(count: number): number {
    const Constructor: any = (value: number) => ({value});
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(i) as {value: number};
        total += item.value;
    }
    return total;
}
let effects = 0;
function effectful(): number {
    const Constructor: any = function(this: any, value: number): void {effects++; this.value = value;};
    let total = 0;
    for (let i = 0; i < 3; i++) {
        const item = new Constructor(i) as {value: number};
        total += item.value;
    }
    return total;
}
function typedReceiver(count: number): number {
    const Constructor: any = function(this: {value: number}, value: number): void {this.value = value;};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(i) as {value: number};
        total += item.value;
    }
    return total;
}
class Nominal {value = 0;}
function nominalAssertion(count: number): number {
    const Constructor: any = function(this: any, value: number): void {this.value = value;};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(i) as Nominal;
        total += item.value;
    }
    return total;
}
function generator(count: number): number {
    const Constructor: any = function*(this: any, value: number) {this.value = value;};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(i) as {value: number};
        total += item.value;
    }
    return total;
}
function asynchronous(count: number): number {
    const Constructor: any = async function(this: any, value: number) {this.value = value;};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(i) as {value: number};
        total += item.value;
    }
    return total;
}
let hookTrace = '';
function installHook(value: number): number {
    const descriptor = Object.create(null);
    descriptor.configurable = true;
    descriptor.set = (value: number) => {hookTrace += value + ',';};
    descriptor.get = () => 99;
    Object.defineProperty(Object.prototype, 'value', descriptor);
    return value;
}
function argumentHooks(count: number): number {
    const Constructor: any = function(this: any, value: number): void {this.value = value;};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(installHook(i)) as {value: number};
        total += item.value;
    }
    return total;
}
function bodyHooks(count: number): number {
    const Constructor: any = function(this: any, value: number): void {this.value = installHook(value);};
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Constructor(i) as {value: number};
        total += item.value;
    }
    return total;
}
for (const count of [0, -1, NaN, 1, 3, 3.5]) console.log('numbers', count, kernel(count, 5), arithmetic(count), defaulted(count));
console.log('nullable', nullable(3, undefined as any), nullable(3, NaN), nullable(3, Infinity), 1 / nullable(3, -0), nonfinite(3));
console.log('supplied defaults', suppliedDefault(3, undefined as any), suppliedDefault(3, 2), suppliedDefault(3, NaN));
console.log('constant fields', constantFields(3));
console.log('fallbacks', escaping(), changedPrototype(), exposedPrototype(), missing(), effectful(), effects);
console.log('checked projections', typedReceiver(3), nominalAssertion(3));
console.log('empty functions', generator(0), asynchronous(0));
try {generator(1);} catch (error) {console.log('generator throws', (error as Error).name);}
try {asynchronous(1);} catch (error) {console.log('async throws', (error as Error).name);}
console.log('empty arrow', arrow(0));
try {arrow(1);} catch (error) {console.log('arrow throws', (error as Error).name);}
let trace = '', gets = 0;
Object.defineProperty(Object.prototype, 'value', {
    configurable: true,
    set(value: number) {trace += value + ',';},
    get() {gets++; return 9;}
});
let intercepted = 0;
try {intercepted = kernel(3, 0);}
finally {delete (Object.prototype as any).value;}
console.log('inherited accessor', intercepted, trace, gets);
Object.defineProperty(Object.prototype, 'value', {configurable: true, value: 11, writable: false});
try {
    console.log('empty readonly', kernel(0, 4));
    try {kernel(1, 0);} catch (error) {console.log('readonly throws', (error as Error).name);}
} finally {delete (Object.prototype as any).value;}
gets = 0;
Object.defineProperty(Object.prototype, 'value', {configurable: true, get() {gets++; throw 'getter';}});
try {
    try {kernel(1, 0);} catch (error) {console.log('getter only throws', (error as Error).name);}
} finally {delete (Object.prototype as any).value;}
console.log('getter was not called', gets);
Object.defineProperty(Object.prototype, 'value', {configurable: true, set(value: number) {throw 'setter:' + value;}});
try {
    try {kernel(1, 0);} catch (error) {console.log('setter throws', error === 'setter:0');}
} finally {delete (Object.prototype as any).value;}
console.log('restored', kernel(3, 0), defaulted(3));
try {intercepted = argumentHooks(3);}
finally {delete (Object.prototype as any).value;}
console.log('argument hooks', intercepted, hookTrace);
hookTrace = '';
try {intercepted = bodyHooks(3);}
finally {delete (Object.prototype as any).value;}
console.log('body hooks', intercepted, hookTrace);
