export {};
const events: string[] = [];
const item = {value: 7};
function invoke(fn: (item: any, value: number) => number, item: any, value: number): number {return fn(item, value);}
function add(item: any, value: number): number {return item.value + value;}
console.log(invoke(add, item, 3), add(item, 4), add.length, add.name);
function make(base: number) {return (item: any, value: number): number => base + item.value + value;}
const first = make(10), second = make(20);
console.log(invoke(first, item, 2), invoke(second, item, 2), first !== second);
function identity(item: any, value: number): number {return value;}
console.log(Object.is(invoke(identity, item, -0), -0), Number.isNaN(invoke(identity, item, NaN)), invoke(identity, item, Infinity));
const dynamic: any = identity;
console.log(dynamic(item), dynamic(item, undefined), dynamic(item, 5, 99), dynamic(...[item, 6]));
function optional(item: any, value?: number): number | undefined {return value;}
console.log(optional(item), invoke(optional as any, item, undefined as any));
function defaults(item: any, value = 8): number {return item.value + value;}
function rest(item: any, value: number, ...extra: number[]): number {return item.value + value + extra.length;}
function args(item: any, value: number): number {return arguments.length + item.value + value;}
function pattern({value}: {value: number}, n: number): number {return value + n;}
console.log(invoke(defaults, item, undefined as any), invoke(rest, item, 3), (rest as any)(item, 3, 4), invoke(args, item, 3), invoke(pattern, item, 3));
const parent = {tag: 2, run(item: any, value: number): number {return this.tag + item.value + value;}};
const child = {__proto__: parent, tag: 5, run(item: any, value: number): number {return super.run(item, value) + this.tag;}};
console.log(child.run(item, 3), child.run.call({tag: 9}, item, 3), child.run.apply({tag: 10}, [item, 3]), invoke(child.run.bind({tag: 11}), item, 3));
class Base {tag = 3; run(item: any, value: number): number {return this.tag + item.value + value;}}
class Derived extends Base {run(item: any, value: number): number {return super.run(item, value) + 1;}}
console.log(new Derived().run(item, 3));
const Constructor: any = function(this: any, input: any, value: number): number {
    this.value = input.value + value; this.target = new.target; return 0;
};
const instance = new Constructor(item, 3);
console.log(instance.value, instance.target === Constructor, instance instanceof Constructor);
const proxy = new Proxy(add, {apply(target, receiver, args) {events.push('trap'); return Reflect.apply(target, receiver, args) + 1;}});
console.log(invoke(proxy, item, 3), events.join(','));
events.length = 0;
const holder = {get run() {events.push('get'); return add;}};
function firstArg(): any {events.push('first'); return item;}
function secondArg(): number {events.push('second'); return 4;}
console.log(holder.run(firstArg(), secondArg()), events.join(','));
let target = add;
const original = target;
function replace(): number {target = () => 99; return 3;}
console.log(target(item, replace()), target(item, 3), target !== original);
function mutate(item: any, value: number): number {item.value++; value++; return item.value + value;}
const mutable = {value: 1};
console.log(invoke(mutate, mutable, 2), mutable.value);
const retained: IArguments[] = [];
function retain(item: any, value: number): number {retained.push(arguments); arguments[1] = 99; return value;}
console.log(invoke(retain, item, 2), invoke(retain, item, 3), retained[0] !== retained[1], retained[0][1], retained[1][1]);
const native: any = 'abc'.indexOf;
console.log(native.call('abc', 'b', 0), Math.max(2, 3));
let delayed = 0;
async function asyncPair(item: any, value: number): Promise<number> {return item.value + value;}
asyncPair(item, 3).then(value => {delayed = value; console.log('async', delayed);});
function* generator(item: any, value: number): Generator<number> {yield item.value + value;}
console.log(generator(item, 3).next().value);
