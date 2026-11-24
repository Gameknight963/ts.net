export {};
export function createMap(count: number): Map<number, number> {
    const map = new Map<number, number>();
    for (let i = 0; i < count; i++) map.set(i, i + 1);
    return map;
}
export function lookupSum(input: Map<number, number>, count: number): number {
    const map = input;
    let sum = 0;
    for (let i = 0; i < count; i++) sum += map.get(i)!;
    return sum;
}
export function checkedSum(input: Map<number, number>, count: number): number {
    let sum = 0;
    try {
        const map = input;
        for (let i = 0; i < count; i++) sum += map.get(i)!;
    } catch {return sum;}
    return sum;
}
function update(input: Map<number, number>, count: number): number {
    const map = input;
    for (let i = 0; i < count; i++) map.set(i, map.get(i)! + 1);
    return lookupSum(map, count);
}
function removeEven(input: Map<number, number>, count: number): number {
    const map = input;
    for (let i = 0; i < count; i += 2) map.delete(i);
    return map.size;
}
function lastHas(input: Map<number, number> | Set<number>, count: number): boolean {
    const map = input;
    let present = false;
    for (let i = 0; i < count; i++) present = map.has(i);
    return present;
}
export function narrowed(input: Map<number, number>, initial: any): number {
    let key: any = initial;
    let sum = 0;
    if (typeof key === 'number') {
        const map = input;
        for (let i = 0; i < 3; i++) sum += map.get(key)!;
    }
    return sum;
}
const map = createMap(6);
console.log('basic', lookupSum(map, 6), update(map, 6), lastHas(map, 6));
console.log('delete', removeEven(map, 6), Array.from(map).join(';'), lastHas(map, 5));
console.log('empty', lookupSum(map, 0), lookupSum(map, -1), lookupSum(map, NaN));
console.log('narrowed', narrowed(map, 1), narrowed(map, 'text'));
console.log('set', lastHas(new Set([1, 3, 5]), 6));

const originalGet = Map.prototype.get, originalSet = Map.prototype.set;
const events: string[] = [];
const accessor = createMap(3);
Object.defineProperty(accessor, 'get', {get() {events.push('get'); return originalGet;}});
console.log('accessor', lookupSum(accessor, 3), events.join(','));
const empty = createMap(0);
Object.defineProperty(empty, 'get', {get() {throw new Error('empty getter');}});
console.log('empty getter', lookupSum(empty, 0));
for (const replacement of [null, undefined]) {
    const own = createMap(2);
    (own as any).get = replacement;
    try {lookupSum(own, 1);} catch {console.log('own non-callable', replacement === null);}
}
const own = createMap(3);
own.get = key => key + 20;
console.log('own override', lookupSum(own, 3));
const proto = createMap(3);
Object.setPrototypeOf(proto, {get(this: Map<number, number>, key: number) {return originalGet.call(this, key)! + 10;}});
console.log('prototype override', lookupSum(proto, 3));
const proxy = createMap(3);
Object.setPrototypeOf(proxy, new Proxy(Map.prototype, {get(target, key, receiver) {
    if (key === 'get') events.push('proxy');
    return Reflect.get(target, key, receiver);
}}));
events.length = 0;
console.log('proxy prototype', lookupSum(proxy, 3), events.join(','));
const proxyReceiver = new Proxy(createMap(2), {get(target, key) {
    const method = Reflect.get(target, key, target);
    return key === 'get' ? method.bind(target) : method;
}});
console.log('proxy receiver', lookupSum(proxyReceiver, 2));
const inherited = createMap(3);
const dataPrototype = Object.create(null);
dataPrototype.get = originalGet;
Object.setPrototypeOf(inherited, dataPrototype);
console.log('plain data prototype', lookupSum(inherited, 3));
const branded = createMap(3);
(branded as any).has = Set.prototype.has;
try {lastHas(branded, 3);} catch {console.log('wrong brand');}

function argumentUpdates(): string {
    const map = new Map<number, number>();
    for (let i = 0; i < 4; i++) map.set(i, i++);
    return Array.from(map).join(';');
}
console.log('argument updates', argumentUpdates());
function sourceArgument(): string {
    const map = new Map<number, number>();
    let calls = 0;
    function change(): number {
        map.set = function(key, value) {calls++; return originalSet.call(this, key, value + 10);};
        return 1;
    }
    for (let i = 0; i < 3; i++) map.set(i, change());
    return calls + ':' + Array.from(map).join(';');
}
console.log('source argument', sourceArgument());
export function coercingSet(): string {
    const map: any = new Map<number, number>();
    let calls = 0, equal = false;
    map[Symbol.toPrimitive] = function(this: any) {
        this.set = function(this: any, key: number, value: number) {
            calls++;
            return originalSet.call(this, key, value + 10);
        };
        return 0;
    };
    for (let i = 0; i < 3; i++) equal = map.set(i, i) == 0;
    return calls + ':' + equal + ':' + Array.from(map).join(';');
}
console.log('set result coercion', coercingSet());
export function multipleInitializers(): string {
    const map = new Map<number, number>();
    for (let i = 0, j = 1; i < 3; i++) map.set(i, j + i);
    return Array.from(map).join(';');
}
export function destructuredInitializer(): string {
    const map = new Map<number, number>();
    for (let [i, step] = [0, 2]; i < 6; i += step) map.set(i, i + 1);
    return Array.from(map).join(';');
}
console.log('multiple initializers', multipleInitializers());
console.log('destructured initializer', destructuredInitializer());
export function visibleCounter(input: Map<number, number>, count: number): number {
    const map = input;
    for (var i = 0; i < count; i += 2) map.delete(i);
    return i;
}
console.log('visible counter', visibleCounter(createMap(6), 6));
console.log('empty counter', visibleCounter(createMap(2), 0));
console.log('fractional counter', visibleCounter(createMap(6), 5.5));
const fallbackCounter = createMap(6);
let deleteCalls = 0;
fallbackCounter.delete = () => {deleteCalls++; return false;};
console.log('fallback counter', visibleCounter(fallbackCounter, 5.5), deleteCalls);
function redeclaredCounter(input: Map<number, number>): string {
    const map = input;
    for (var i = 0; i < 5; i += 2) map.delete(i);
    const reached = i;
    var i = 7;
    return reached + ':' + i;
}
function parameterCounter(input: Map<number, number>, i: number): number {
    const map = input;
    for (var i = 0; i < 4; i += 2) map.delete(i);
    return i;
}
console.log('redeclared counter', redeclaredCounter(createMap(6)), parameterCounter(createMap(6), 20));
export function localCounter(count: number): number {
    const map = new Map<number, number>();
    for (var i = 0; i < count; i += 2) map.set(i, i);
    const reached = i;
    var i = 7;
    return reached + i;
}
console.log('local counter', localCounter(5.5), localCounter(0));
function compactedIterator(): string {
    const map = createMap(100);
    const iterator = map.entries();
    iterator.next();
    for (let i = 1; i < 95; i++) map.delete(i);
    return map.size + ':' + Array.from(iterator).join(';');
}
function changingBound(): string {
    const map = new Map<number, number>();
    let bound = 4;
    for (let i = 0; i < bound; i++) {map.set(i, i); bound--;}
    return Array.from(map).join(';');
}
console.log('compaction', compactedIterator());
console.log('changing bound', changingBound());
function fractionalKeys(): string {
    const map = new Map<number, number>();
    for (let i = 0.5; i < 2; i += 0.5) map.set(i, i + 1);
    return Array.from(map).join(';');
}
console.log('fractional keys', fractionalKeys());
function fillKey(input: Map<number, number>, key: number, value: number): number {
    const map = input;
    for (let i = 0; i < 2; i++) map.set(key, value);
    return map.size;
}
const missingArguments = new Map<number | undefined, number | undefined>();
console.log('missing arguments', fillKey(missingArguments as Map<number, number>, undefined as any, undefined as any),
    missingArguments.has(undefined), missingArguments.get(undefined));
function failedArguments(input: Map<number, number>): number {
    try {
        const map = input;
        for (var i = 0; i < 4; i++) map.set(i, i++);
    } catch {return i!;}
    return i!;
}
const missingMethod = createMap(0);
(missingMethod as any).set = null;
console.log('failed arguments', failedArguments(missingMethod));
const changing = createMap(3);
let reads = 0;
Object.defineProperty(changing, 'get', {configurable: true, get() {
    reads++;
    if (reads === 1) Object.defineProperty(changing, 'get', {value: (key: number) => key + 30});
    return originalGet;
}});
console.log('changing getter', lookupSum(changing, 3), reads);
const optional = new Map<number | undefined, number | undefined>();
optional.set(undefined, 10); optional.set(0, undefined);
function optionalKey(input: Map<number, number>, key: number): number | undefined {
    const map = input;
    let result: number | undefined;
    for (let i = 0; i < 2; i++) result = map.get(key);
    return result;
}
console.log('optional key', optionalKey(optional as Map<number, number>, undefined as any), optionalKey(optional as Map<number, number>, 0));

export function fillMap(input: Map<number, number>, count: number): void {
    const map = input;
    for (let i = 0; i < count; i++) map.set(i, i + 1);
}
export function fillValue(input: Map<number, number>, count: number, value: number): void {
    const map = input;
    for (let i = 0; i < count; i++) map.set(i, value);
}
export function fillFromTwo(count: number): Map<number, number> {
    const map = new Map<number, number>();
    for (let i = 2; i < count; i++) map.set(i, i + 1);
    return map;
}
export function constantKey(count: number): Map<number, number> {
    const map = new Map<number, number>();
    for (let i = 0; i < count; i++) map.set(0, i);
    return map;
}
export function multipleSets(count: number): Map<number, number> {
    const map = new Map<number, number>();
    for (let i = 0; i < count; i++) {map.set(i, i); map.set(i + 10, i);}
    return map;
}
export function steppedKeys(count: number): Map<number, number> {
    const map = new Map<number, number>();
    for (let i = 0; i < count; i += 2) map.set(i, i);
    return map;
}
export function changedCounter(count: number): Map<number, number> {
    const map = new Map<number, number>();
    for (let i = 0; i < count; i++) map.set(i, i++);
    return map;
}
for (const count of [-3, 0, NaN, 2.1, 4.5]) {
    const target = new Map<number, number>();
    const cursor = target.entries();
    fillMap(target, count);
    console.log('capacity range', count, Array.from(cursor).join(';'), Array.from(fillFromTwo(count)).join(';'));
}
const populated = new Map([[99, 100]]);
fillMap(populated, 3);
console.log('populated capacity', Array.from(populated).join(';'));
const undefinedValues = new Map<number, number>();
fillValue(undefinedValues, 3, undefined as any);
console.log('capacity undefined values', undefinedValues.size, undefinedValues.has(2), undefinedValues.get(2) === undefined);
const overridden = new Map<number, number>();
let setCalls = 0;
overridden.set = function(key, value) {setCalls++; return originalSet.call(this, key, value + 10);};
fillMap(overridden, 3);
console.log('capacity override', setCalls, Array.from(overridden).join(';'));
console.log('unreserved shapes', Array.from(constantKey(4)).join(';'), Array.from(multipleSets(2)).join(';'),
    Array.from(steppedKeys(5)).join(';'), Array.from(changedCounter(5)).join(';'));

for (const count of [4, 5, 1024, 1025, 2048]) {
    const target = createMap(count);
    const snapshot = Array.from(target);
    const cursor = target.entries();
    fillMap(target, count);
    target.delete(0);
    fillMap(target, count);
    const keys = Array.from(target.keys());
    console.log('insert and update boundaries', count, target.size, target.get(count - 1), snapshot[0][1],
        cursor.next().value![0], keys[0], keys[keys.length - 1]);
}
const clearedInsertion = createMap(5);
const clearedCursor = clearedInsertion.entries();
clearedInsertion.clear();
fillMap(clearedInsertion, 5);
console.log('cleared insertion order', Array.from(clearedCursor).join(';'));

export function nullableWrite(input: Map<number, number>, key: number, value: number): void {
    const map = input;
    for (let i = 0; i < 1; i++) map.set(key, value);
}
export function nullablePresence(input: Map<number, number>, key: number): boolean {
    const map = input;
    let result = false;
    for (let i = 0; i < 1; i++) result = map.has(key);
    return result;
}
export function nullableRemove(input: Map<number, number>, key: number): boolean {
    const map = input;
    let result = false;
    for (let i = 0; i < 1; i++) result = map.delete(key);
    return result;
}
export function missingLookup(input: Map<number, number>): number | undefined {
    const map = input;
    let value: number | undefined;
    for (let i = 0; i < 1; i++) value = map.get(i);
    return value;
}
export function discardMissing(input: Map<number, number>): void {
    const map = input;
    for (let i = 0; i < 1; i++) map.get(i);
}
export function updatedKey(initial: number): Map<number, number> {
    const map = new Map<number, number>();
    let key = initial;
    for (let i = 0; i < 1; i++) map.set(key++, i);
    return map;
}
export function assignedValue(initial: number): Map<number, number> {
    const map = new Map<number, number>();
    let value = 0;
    for (let i = 0; i < 1; i++) map.set(i, value = initial);
    return map;
}
export function compoundValue(initial: number): Map<number, number> {
    const map = new Map<number, number>();
    let value = initial;
    for (let i = 0; i < 1; i++) map.set(i, value += 1);
    return map;
}
export function logicalValue(initial: number): Map<number, number> {
    const map = new Map<number, number>();
    let value = initial;
    for (let i = 0; i < 1; i++) map.set(i, value &&= 1);
    return map;
}
export function logicalOrValue(initial: number): Map<number, number> {
    const map = new Map<number, number>();
    let value = initial;
    for (let i = 0; i < 1; i++) map.set(i, value ||= 2);
    return map;
}
export function nullishValue(initial: number): Map<number, number> {
    const map = new Map<number, number>();
    let value = initial;
    for (let i = 0; i < 1; i++) map.set(i, value ??= 3);
    return map;
}
export function nestedAssignment(input: Map<number, number>): Map<number, number> {
    const other = input;
    const map = new Map<number, number>();
    let value = 0;
    for (let i = 0; i < 1; i++) map.set(i, value = other.get(i)!);
    return map;
}
export function nestedCompound(input: Map<number, number>): Map<number, number> {
    const other = input;
    const map = new Map<number, number>();
    let value = 0;
    for (let i = 0; i < 1; i++) map.set(i, value += other.get(i)!);
    return map;
}
const nullableArguments = new Map<number, number>();
nullableWrite(nullableArguments, undefined as any, 42);
console.log('nullable arguments', optionalKey(nullableArguments, undefined as any),
    nullablePresence(nullableArguments, undefined as any), nullableRemove(nullableArguments, undefined as any));
console.log('missing raw key', missingLookup(nullableArguments));
discardMissing(nullableArguments);
const postUndefined = updatedKey(undefined as any);
console.log('defined update', postUndefined.has(NaN), postUndefined.has(undefined as any), postUndefined.get(NaN));
console.log('assignment values', assignedValue(undefined as any).get(0), compoundValue(undefined as any).get(0),
    logicalValue(undefined as any).get(0));
console.log('logical values', logicalOrValue(undefined as any).get(0), nullishValue(undefined as any).get(0), nullishValue(0).get(0));
console.log('nested missing values', nestedAssignment(nullableArguments).get(0), nestedCompound(nullableArguments).get(0));
const special = new Map<number, number>();
for (let i = 0; i < 2; i++) special.set(i / 0, -i);
console.log('special raw numbers', special.has(NaN), special.has(Infinity), Object.is(special.get(NaN), -0));
