export {};
const events: string[] = [];
let calls = 0;
function noargs(): number { calls++; return calls; }
const flexible: (...values: any[]) => number = noargs;
function effect(value: string): any { events.push(value); return value; }
console.log("free", flexible(), flexible(effect("a"), effect("b")), calls, events.join(","));
console.log("metadata", noargs.name, noargs.length, noargs.toString().includes("calls++"));
const values = { value: 4, read(): number { return this.value; } };
console.log("receiver", values.read(), values.read.call({ value: 5 }), values.read.bind({ value: 6 })());
const base = { read(): number { return this.value; }, value: 7 };
const child = { value: 8, read(): number { return super.read() + 1; } };
Object.setPrototypeOf(child, base);
console.log("home", child.read(), child.read.call({ value: 9 }));
class Base { value = 10; read(): number { return this.value; } }
class Derived extends Base { read(): number { return super.read() + 1; } }
const instance = new Derived();
console.log("class", instance.read(), instance.read.call({ value: 12 } as Derived));
const optional: { read(): number } | undefined = values;
console.log("optional", optional?.read(), (undefined as unknown as typeof optional)?.read());
let defaultCalls = 0;
function defaults(value = ++defaultCalls): number { return value; }
const defaultAlias = defaults;
console.log("defaults", defaultAlias(), defaultAlias(9), defaultCalls);
function rest(...values: number[]): number { return values.length; }
const restAlias = rest;
console.log("rest", restAlias(), restAlias(1, 2));
function pattern({ value } = { value: 13 }): number { return value; }
const patternAlias = pattern;
console.log("pattern", patternAlias(), patternAlias({ value: 14 }));
function patternPair({ value }: { value: number }, extra: number): number { return value + extra; }
const pairAlias = patternPair;
console.log("pattern pair", pairAlias({ value: 20 }, 2), pairAlias.length);
function onlyThis(this: { value: number }): number { return this.value; }
const thisAlias = onlyThis;
console.log("explicit receiver", thisAlias.call({ value: 23 }), thisAlias.length);
function raw(): number { return arguments.length; }
const rawAlias: any = raw;
console.log("arguments", rawAlias("a", "b"), rawAlias());
function outer(value: number): () => number { return () => arguments[0] as number; }
const lexical = outer(15);
console.log("lexical arguments", lexical());
const missing = (): number => undefined as unknown as number;
const negative = (): number => -0;
const nan = (): number => NaN;
console.log("payloads", missing(), Object.is(negative(), -0), Number.isNaN(nan()));
const original = (): number => 16;
const proxied = new Proxy(original, { apply() { return 17; } });
console.log("proxy", proxied());
const holder: { read(): number } = { read: original };
holder.read = () => 18;
console.log("replacement", holder.read());
let depth = 0;
const recursive = function again(): number { return depth++ < 2 ? again() : depth; };
console.log("recursive", recursive());
let target: any, lexicalTarget = 0;
function Constructor(this: any): number {
    target = new.target;
    const check = (): number => new.target === Constructor ? 1 : 0;
    lexicalTarget = check();
    return 19;
}
const constructor: any = Constructor;
const constructed = new constructor(effect("constructor argument"));
console.log("construction", constructed instanceof Constructor, target === Constructor, lexicalTarget, events.join(","));
const boundConstructor = constructor.bind(null, "ignored");
console.log("bound construction", new boundConstructor() instanceof Constructor, target === Constructor);
const spreadValues: any = { *[Symbol.iterator]() { events.push("spread"); yield "ignored"; } };
console.log("spread", flexible(...spreadValues), events.join(","));
Promise.resolve(20).then((): number => 21).then(value => console.log("promise", value));

const sumCallbacks: (() => number)[] = [];
function fixedNumber(value: number) { return () => value; }
function sumFixedCallbacks(): number {
    let sum = -0;
    for (let index = 0; index < sumCallbacks.length; index++) sum += sumCallbacks[index]();
    return sum;
}
console.log("empty sum", Object.is(sumFixedCallbacks(), -0));
sumCallbacks.push(fixedNumber(-0), fixedNumber(-0));
console.log("negative zero sum", Object.is(sumFixedCallbacks(), -0));
sumCallbacks.push(fixedNumber(Infinity), fixedNumber(-Infinity));
console.log("invalid sum", Number.isNaN(sumFixedCallbacks()));
let mixedCalls = 0;
sumCallbacks.splice(2, 2, fixedNumber(2), () => {
    mixedCalls++;
    sumCallbacks.push(fixedNumber(7));
    return 3;
});
console.log("mixed callback sum", sumFixedCallbacks(), mixedCalls);
