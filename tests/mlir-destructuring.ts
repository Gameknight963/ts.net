export {};
const [first = 7, , third, ...tail] = [undefined, 2, 3, 4, 5];
console.log(first, third, tail.join(","));
const { a: renamed = 1, b: nullable = 2, nested: { c }, ...rest } = { a: undefined, b: null, nested: { c: 3 }, extra: 4 };
console.log(renamed, nullable, c, Object.keys(rest).join(","), rest.extra);
let left = 1, right = 2;
const original = [9, 8];
console.log(([left, right] = original) === original, left, right);
[left, right] = [right, left];
console.log(left, right);
const boxed = { value: 0 };
({ value: boxed.value = 7 } = {} as { value?: number });
console.log(boxed.value);
const symbol = Symbol("key");
const source: any = { [symbol]: 7, a: 8, b: 9 };
const { [symbol]: symbolValue, a, ...symbolRest } = source;
console.log(symbolValue, a, Reflect.ownKeys(symbolRest).length, symbolRest.b);
const [callback = () => 1] = [] as (() => number)[];
const { named = function retained() { return 2; } } = {} as { named?: () => number };
console.log(callback.name, named.name, callback(), named());
const closures: (() => number)[] = [];
for (const [value, other = 10] of [[1], [2, 3]]) closures.push(() => value + other);
console.log(closures[0](), closures[1]());
const [{ deep: [nested = 5] }] = [{ deep: [] as number[] }];
console.log(nested);
var hoisted = 0;
{ var [hoisted] = [12]; }
console.log(hoisted);
const [Type = class { value = 1; }, Named = class Retained { }] = [] as any[];
console.log(Type.name, Named.name, new Type().value);
const existing = [() => 0][0];
const [unchanged = existing] = [] as (() => number)[];
console.log(unchanged.name);
function caught(): () => number {
    try { throw { value: 13 }; }
    catch ({ value }: any) { return () => value; }
}
console.log(caught()());
const [{ get = (): number => later }, later]: [{ get?: () => number }, number] = [{}, 14];
console.log(get());
