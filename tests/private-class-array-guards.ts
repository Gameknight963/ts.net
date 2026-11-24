export {};
class Point {value = 0; name = 'item'; enabled = true; constructor(value: number) {this.value = value;}}
function packed(count: number): number {
    const points: Point[] = [];
    for (let i = 0; i < count; i++) points.push(new Point(i * 2 - 1));
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value + points[i].name.length + (points[i].enabled ? 1 : 0);
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
let stored: Point | undefined;
let sets = 0, gets = 0, guardedResult = 0;
Object.defineProperty(Array.prototype, '0', {
    configurable: true,
    set(value: Point) {sets++; stored = value;},
    get() {gets++; return stored;}
});
try {guardedResult = packed(3);}
finally {delete (Array.prototype as any)[0];}
console.log('indexed prototype', guardedResult, sets, gets);

const original = Object.getOwnPropertyDescriptor(Array.prototype, 'push')!;
let reads = 0;
Object.defineProperty(Array.prototype, 'push', {
    configurable: true,
    get() {reads++; return original.value;}
});
try {console.log('custom push', packed(3), reads);}
finally {Object.defineProperty(Array.prototype, 'push', original);}
Object.defineProperty(Array.prototype, 'push', {
    configurable: true,
    get() {throw new Error('push lookup');}
});
try {packed(3);}
catch (error) {console.log('throwing push', (error as Error).message);}
finally {Object.defineProperty(Array.prototype, 'push', original);}
console.log('restored', packed(3));
