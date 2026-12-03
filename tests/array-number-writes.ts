export {};
function write(view: any, index: number, value: number): void { view[index] = value; }
const events: string[] = [];
function reportArrayWrite(label: string, array: any, index: number, value: number): void {
    let outcome = 'ok';
    try { write(array, index, value); } catch { outcome = 'blocked'; }
    console.log(label, outcome, array.length, Object.hasOwn(array, String(index)), array[index]);
}
const indexed: number[] = [1, 2];
reportArrayWrite('existing', indexed, 0, 3);
reportArrayWrite('grow', indexed, 4, 5);
reportArrayWrite('undefined value', indexed, 2, undefined as unknown as number);
reportArrayWrite('negative zero index', indexed, -0, -0);
console.log('signed zero', Object.is(indexed[0], -0), 3 in indexed, 2 in indexed);
for (const key of [-1, 0.5, NaN, Infinity, -Infinity, undefined as unknown as number])
    reportArrayWrite('non-index', indexed, key, 8);
for (const key of [2147483647, 2147483648, 4294967294, 4294967295]) {
    const sparse: number[] = [];
    reportArrayWrite('large index', sparse, key, 9);
    console.log('sparse neighbor', Object.hasOwn(sparse, String(key - 1)));
}
const ownAccessor: number[] = [1];
Object.defineProperty(ownAccessor, '0', { get() { return 10; }, set(value: number) { events.push('own:' + value); }, configurable: true });
reportArrayWrite('own accessor', ownAccessor, 0, 11);
const inherited: number[] = [];
const arrayPrototype = Object.create(Array.prototype);
Object.defineProperty(arrayPrototype, '0', { set(value: number) { events.push('inherited:' + value); }, configurable: true });
Object.setPrototypeOf(inherited, arrayPrototype);
reportArrayWrite('inherited accessor', inherited, 0, 12);
Object.defineProperty(arrayPrototype, '1', { value: 13, writable: false });
reportArrayWrite('inherited readonly', inherited, 1, 14);
const ownReadonly: number[] = [1];
Object.defineProperty(ownReadonly, '0', { writable: false });
reportArrayWrite('own readonly', ownReadonly, 0, 15);
for (const mode of ['freeze', 'seal', 'preventExtensions']) {
    const limited: number[] = [1];
    if (mode === 'freeze') Object.freeze(limited);
    else if (mode === 'seal') Object.seal(limited);
    else Object.preventExtensions(limited);
    reportArrayWrite(mode, limited, 0, 16);
    reportArrayWrite(mode, limited, 1, 17);
}
const fixedLength: number[] = [1];
Object.defineProperty(fixedLength, 'length', { writable: false });
reportArrayWrite('fixed length existing', fixedLength, 0, 18);
reportArrayWrite('fixed length grow', fixedLength, 1, 19);
const rhsDescriptor: number[] = [1];
try { rhsDescriptor[0] = (Object.defineProperty(rhsDescriptor, '0', { writable: false }), 20); }
catch { console.log('readonly RHS blocked', rhsDescriptor[0]); }
const rhsPrototype: number[] = [1];
delete rhsPrototype[0];
rhsPrototype[0] = (Object.setPrototypeOf(rhsPrototype, arrayPrototype), 21);
console.log('prototype RHS', Object.hasOwn(rhsPrototype, '0'));
const rhsLength: number[] = [1, 2];
rhsLength[1] = (rhsLength.length = 0, 22);
console.log('length RHS', rhsLength.length, rhsLength[1], 0 in rhsLength);
const arrayProxy = new Proxy([1], { set(target, key, value) { events.push('array proxy:' + String(key) + ':' + value); return true; } });
reportArrayWrite('array proxy', arrayProxy, 0, 23);
const ordinaryObject: any = {};
write(ordinaryObject, 0, 24);
console.log('ordinary numeric property', ordinaryObject[0]);
class NumericArray extends Array<number> {}
const subclassArray = new NumericArray(1);
reportArrayWrite('subclass', subclassArray, 0, 25);
console.log(subclassArray instanceof NumericArray, Array.isArray(subclassArray));
console.log(events.join(','));
const constructed = new Array<number>(3);
const constructedAlias: any[] = constructed;
console.log('constructor holes', constructed.length, 0 in constructed, Array.isArray(constructed), constructed.constructor === Array, Object.getPrototypeOf(constructed) === Array.prototype);
constructedAlias[0] = 'mixed';
constructed[1] = 26;
constructedAlias[2] = undefined;
console.log('mixed aliases', constructedAlias[0], constructed[1], 2 in constructed, constructed[2]);
const noArguments = new Array<number>();
noArguments.push(27);
console.log('empty constructor', noArguments.length, noArguments[0]);
const missingArgument = new Array<number>(undefined as unknown as number);
console.log('undefined argument', missingArgument.length, 0 in missingArgument, missingArgument[0]);
for (const size of [-1, .5, NaN, Infinity, 4294967296]) {
    try { new Array<number>(size); console.log('bad length accepted'); }
    catch { console.log('bad length rejected'); }
}
let setterCalls = 0;
const materialized = new Array<number>(64);
materialized[32] = 1;
Object.setPrototypeOf(materialized, null);
Object.defineProperty(Array.prototype, '43', { set(value: number) { setterCalls++; }, configurable: true });
try {
    materialized[43] = 2;
    console.log('materialized own write', materialized[43], 43 in materialized, setterCalls);
    const inheritedMaterialized = new Array<number>(64);
    inheritedMaterialized[32] = 1;
    inheritedMaterialized[43] = 2;
    console.log('materialized inherited setter', Object.hasOwn(inheritedMaterialized, '43'), setterCalls);
} finally { delete (Array.prototype as any)[43]; }
const BoundArray: any = Array.bind(null, 2);
console.log('bound constructor', new BoundArray(3).join(','));
const ProxyArray = new Proxy(Array, { construct() { return [28]; } });
console.log('proxy constructor', new ProxyArray<number>(2).join(','));
function AlternateArray() {}
const alternate = Reflect.construct(Array, [2], AlternateArray);
console.log('alternate target', alternate.length, Object.getPrototypeOf(alternate) === AlternateArray.prototype);
const originalArray = Array;
let SelectedArray: ArrayConstructor = Array;
const replacementArray = function(this: any, length: number) { this.marker = length; };
const selectedBeforeArgument = new SelectedArray<number>((SelectedArray = replacementArray as unknown as ArrayConstructor, 2));
console.log('constructor selected first', selectedBeforeArgument.length, originalArray.isArray(selectedBeforeArgument));
const replacedConstructor = new SelectedArray<number>(3);
console.log('replacement constructor', (replacedConstructor as any).marker, originalArray.isArray(replacedConstructor));

function fillExistingNumbers(target: { [key: number]: number }, scale: number, shift: number): void {
    for (let i = 0; i < 8; i++) target[i] = i * scale + shift;
}

const tagged = new Array(8).fill(1);
const taggedAlias: any[] = tagged;
const originalLast = taggedAlias[7];
fillExistingNumbers(tagged, 0.5, 1.25);
console.log('packed alias', originalLast, taggedAlias[7], tagged.join(','));

const packedNumbers = [1, 2, 3, 4, 5, 6, 7, 8];
fillExistingNumbers(packedNumbers, -0, -0);
console.log('packed negative zero', Object.is(packedNumbers[7], -0));
const nanBits = new DataView(new ArrayBuffer(8));
nanBits.setBigUint64(0, 0x7ff8000000000001n);
fillExistingNumbers(packedNumbers, 0, nanBits.getFloat64(0));
console.log('packed NaN', Object.hasOwn(packedNumbers, 7), Number.isNaN(packedNumbers[7]));

const holeAndAccessor = [1, 2, 3, 4, 5, 6, 7, 8];
delete holeAndAccessor[2];
let storedThroughAccessor = 0;
Object.defineProperty(holeAndAccessor, '4', { set(value: number) { storedThroughAccessor = value; }, configurable: true });
fillExistingNumbers(holeAndAccessor, 2, 1);
console.log('sparse and accessor', Object.hasOwn(holeAndAccessor, 2), holeAndAccessor[2], storedThroughAccessor);

const frozenPacked = Object.freeze(new Array(8).fill(1));
try { fillExistingNumbers(frozenPacked, 1, 2); } catch (error) { console.log('packed readonly', error instanceof TypeError); }
console.log(frozenPacked[0]);
