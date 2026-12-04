export {};

function move(source: Uint16Array, target: Uint16Array, from: number, to: number, replacement: number): number {
    const sourceIndex = from | 0;
    const targetIndex = to | 0;
    const next = replacement | 0;
    const previous = source[sourceIndex];
    target[targetIndex] = previous;
    source[sourceIndex] = next;
    return previous;
}
function changedValue(source: Uint16Array, target: Uint16Array, index: number, replacement: number): number {
    const key = index | 0;
    const next = replacement | 0;
    const previous = source[key];
    target[key] = previous + 1;
    source[key] = next;
    return previous;
}

const source = new Uint16Array([65535, 2, 3]);
const target = new Uint16Array([7, 8, 9]);
console.log(move(source, target, 0, 2, 65538), source.join(','), target.join(','));
console.log(move(source, source, 1, 1, -1), source.join(','));
console.log(move(source, source.subarray(1), 2, 0, 11), source.join(','));
console.log(move(source, source.subarray(1), 1, 0, 14), source.join(','));
console.log(move(source, target, -1, 1, 22), source.join(','), target.join(','));
console.log(move(source, target, 0, 99, 1), source.join(','), target.join(','));
console.log(move(source, target, 2, 0, undefined as unknown as number), source.join(','), target.join(','));
console.log(changedValue(source, target, 1, 9), source.join(','), target.join(','));

const buffer = new ArrayBuffer(8, { maxByteLength: 12 });
const resized = new Uint16Array(buffer);
resized[0] = 40;
buffer.resize(4);
console.log(move(resized, target, 0, 0, 5), resized.join(','), target.join(','));
buffer.transfer();
console.log(move(resized, target, 0, 0, 5), target.join(','));
const shared = new Uint16Array(new SharedArrayBuffer(4));
shared[0] = 12;
console.log(move(shared, target, 0, 0, 3), shared.join(','), target.join(','));

const log: string[] = [];
function observed(view: Uint16Array, name: string, fail = false): Uint16Array {
    return new Proxy(view, {
        get(value, key) { log.push(name + ' get ' + String(key)); return Reflect.get(value, key); },
        set(value, key, assigned) {
            log.push(name + ' set ' + String(key));
            if (fail) throw 'blocked';
            return Reflect.set(value, key, assigned);
        }
    });
}
console.log(move(observed(source, 'source'), observed(target, 'target'), 1, 2, 44), log.join(','));
log.length = 0;
try { move(observed(source, 'source'), observed(target, 'target', true), 1, 2, 27); }
catch (error) { console.log(error, log.join(','), source[1]); }
