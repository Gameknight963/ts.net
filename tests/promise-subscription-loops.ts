export {};
function pending(): Promise<number>[] {
    let finish!: (value: number) => void;
    const source = new Promise<number>(resolve => {finish = resolve;});
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => value + i));
    finish(10);
    return values;
}
function settled(): Promise<number>[] {
    const source = Promise.resolve(5);
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => value + i));
    return values;
}
function incoming(): Promise<number>[] {
    const source = Promise.resolve(2).then(value => value + 2);
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => value + i));
    return values;
}
function noncapturing(): Promise<number>[] {
    const source = Promise.resolve(7);
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => value + 1));
    return values;
}
function rejected(): Promise<number>[] {
    const source = Promise.reject<number>('failure');
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => value + i));
    return values;
}
function throwing(): Promise<number>[] {
    const source = Promise.resolve(3);
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => {throw 'callback:' + (value + i);}));
    return values;
}
function adopted(): Promise<number>[] {
    const source = Promise.resolve(30);
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => Promise.resolve(value + i)));
    return values;
}
const events: string[] = [];
function ordering(): Promise<number>[] {
    const source = Promise.resolve(40);
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => {events.push('callback:' + i); return value + i;}));
    events.push('sync');
    queueMicrotask(() => events.push('later'));
    return values;
}
let ownReads = 0;
function ownConstructor(): Promise<number>[] {
    const source = Promise.resolve(11);
    Object.defineProperty(source, 'constructor', {get() {ownReads++; return Promise;}});
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => value + i));
    return values;
}
let thenReads = 0;
function ownThen(): Promise<number>[] {
    const source = Promise.resolve(13), method = Promise.prototype.then;
    Object.defineProperty(source, 'then', {get() {thenReads++; return method;}});
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) values.push(source.then(value => value + i));
    return values;
}
function mutable(): Promise<number>[] {
    let source = Promise.resolve(20);
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) {
        values.push(source.then(value => value + i));
        source = Promise.resolve(i);
    }
    return values;
}
function stopped(): Promise<number>[] {
    const source = Promise.resolve(20);
    const values: Promise<number>[] = [];
    for (let i = 0; i < 4; i++) {
        if (i === 2) break;
        values.push(source.then(value => value + i));
    }
    return values;
}
function empty(): Promise<number>[] {
    const source = Promise.resolve(1);
    Object.defineProperty(source, 'then', {get() {throw 'empty then';}});
    const values: Promise<number>[] = [];
    for (let i = 0; i < 0; i++) values.push(source.then(value => value + i));
    return values;
}
function show(name: string, values: Promise<number>[]): void {
    Promise.all(values).then(result => console.log(name, result.join(',')));
}
show('pending', pending());
show('settled', settled());
show('incoming', incoming());
show('noncapturing', noncapturing());
show('own constructor', ownConstructor());
show('own then', ownThen());
show('mutable', mutable());
show('break', stopped());
show('empty', empty());
show('adopted', adopted());
Promise.all(ordering()).then(values => console.log('ordering', values.join(','), events.join(',')));
Promise.allSettled(rejected()).then(values => console.log('rejected', values.map(value => value.status).join(',')));
Promise.allSettled(throwing()).then(values => console.log('throwing', values.map(value => value.status === 'rejected' ? value.reason : value.value).join(',')));
console.log('own reads', ownReads, thenReads);

const species = Object.getOwnPropertyDescriptor(Promise, Symbol.species)!;
let speciesReads = 0;
Object.defineProperty(Promise, Symbol.species, {configurable: true, get() {speciesReads++; return Promise;}});
const customSpecies = settled();
Object.defineProperty(Promise, Symbol.species, species);
console.log('species reads', speciesReads);
show('custom species', customSpecies);

const push = Object.getOwnPropertyDescriptor(Array.prototype, 'push')!;
let pushReads = 0;
Object.defineProperty(Array.prototype, 'push', {configurable: true, get() {
    pushReads++;
    if (pushReads === 1) Object.defineProperty(Promise, Symbol.species, {configurable: true, get() {speciesReads++; return Promise;}});
    return push.value;
}});
const changedSpecies = settled();
Object.defineProperty(Array.prototype, 'push', push);
Object.defineProperty(Promise, Symbol.species, species);
console.log('push then species', pushReads, speciesReads);
show('push changed species', changedSpecies);

const then = Object.getOwnPropertyDescriptor(Promise.prototype, 'then')!;
const observed: unknown[] = [];
(Promise.prototype as any).then = function(this: Promise<unknown>, fulfilled: unknown, rejected: unknown): unknown {
    observed.push(fulfilled);
    return then.value.call(this, fulfilled, rejected);
};
const exposedHandlers = noncapturing();
Object.defineProperty(Promise.prototype, 'then', then);
console.log('handler identities', observed.length, observed[0] !== observed[1], observed[1] !== observed[2]);
show('exposed handlers', exposedHandlers);
let changedThenReads = 0;
pushReads = 0;
Object.defineProperty(Array.prototype, 'push', {configurable: true, get() {
    pushReads++;
    if (pushReads === 1) Object.defineProperty(Promise.prototype, 'then', {configurable: true, get() {changedThenReads++; return then.value;}});
    return push.value;
}});
const changedThen = settled();
Object.defineProperty(Array.prototype, 'push', push);
Object.defineProperty(Promise.prototype, 'then', then);
console.log('push then lookup', pushReads, changedThenReads);
show('push changed then', changedThen);
show('restored', settled());
