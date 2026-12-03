export {};
const events: string[] = [];
class Box {
    value: number;
    constructor(value: number) { events.push("box"); this.value = value; }
    add(value: number): number { return this.value + value; }
}
function argument(): number { events.push("argument"); return 7; }
const first = new Box(argument());
console.log(first.value, first.add(3), events.join(","));
console.log(new Box(undefined as any).value, Object.is(new Box(-0).value, -0), Number.isNaN(new Box(NaN).value));
console.log(new Box(...[4] as [number]).value, Reflect.construct(Box, [5]).value);
const Bound = Box.bind(null, 9);
console.log(new Bound().value, new Proxy(Box, {}).prototype === Box.prototype, new (new Proxy(Box, {}))(11).value);
class Child extends Box { constructor(value: number) { super(value); } }
console.log(new Child(13).value);
class Target {
    name: string;
    constructor(value: number) { this.name = new.target.name + value; }
}
class Other extends Target {}
console.log(new Target(2).name, Reflect.construct(Target, [3], Other).name);
const Plain: any = function(this: any, value: number) { this.value = value; };
console.log(new Plain(17).value);
function numeric(value: number): number { return value + 1; }
const dynamic: any = numeric;
console.log(dynamic(), dynamic(2), dynamic(3, 99), dynamic(...[4]));
console.log(numeric.name, numeric.length, numeric === dynamic);
function make(base: number): (value: number) => number { return value => base + value; }
console.log(make(10)(2), make(20)(3));
function defaults(value = 5): number { return value; }
function rest(value: number, ...extra: number[]): number { return value + extra.length; }
function raw(value: number): string { return arguments.length + ":" + value; }
console.log(defaults(), defaults(undefined), rest(1, 2, 3), raw(4), (raw as any)(5, 6));
const parent = { value: 4, add(value: number): number { return this.value + value; } };
const object = { __proto__: parent, value: 8, add(value: number): number { return super.add(value) + this.value; } };
console.log(object.add(2), object.add.call({ value: 10 }, 3), object.add.bind({ value: 12 })(4));
console.log(new Proxy(numeric, { apply(target, receiver, args) { return Reflect.apply(target, receiver, args) + 10; } })(6));
console.log((value => String(value))(7), (value => value > 3)(8));
function optional(value?: number): number | undefined { return value; }
const optionalCall: any = optional;
console.log(optionalCall(), optionalCall(undefined), optionalCall(6), optionalCall(7, 8));
function pattern({ value }: { value: number }): number { return value; }
console.log(pattern({ value: 9 }));
class Replacement {
    value = 0;
    constructor(value: number) { return { value: value + 1 }; }
}
const replaced = new Replacement(19);
console.log(replaced.value, replaced instanceof Replacement);
const order: string[] = [];
const receiver = {
    bias: 30,
    get callback() {
        order.push('target');
        return function(this: { bias: number }, value: number): number { return this.bias + value; };
    }
};
function next(): number { order.push('argument'); return 2; }
console.log(receiver.callback(next()), order.join(','));
function lexical(this: { bias: number }): (value: number) => number {
    return value => this.bias + value;
}
const lexicalCallback = lexical.call({ bias: 40 });
console.log(lexicalCallback(3), lexicalCallback.call({ bias: 100 }, 4));
function input(value: number): string {
    return String(value) + ':' + Object.is(value, -0) + ':' + Number.isNaN(value);
}
const inputCallback = input;
console.log(inputCallback(-0), inputCallback(NaN), inputCallback(Infinity));
let missing: number | undefined;
console.log(inputCallback(missing as number));
const genericCallbacks: ((value: number) => any)[] = [defaults, rest, raw, value => value > 3];
for (const callback of genericCallbacks) console.log(callback(4));
function free(this: any, value: number): string { return String(this === undefined) + ':' + value; }
const freeCallback = free;
console.log(freeCallback(5));
function same(value: number | undefined): number | undefined { return value; }
const typedResults: ((value: number) => number | undefined)[] = [
    same, defaults, rest,
    function(value: number): number { return value + arguments.length; },
    numeric.bind(null),
    new Proxy(numeric, { apply(target, receiver, args) { return Reflect.apply(target, receiver, args) + 20; } })
];
for (const callback of typedResults) console.log(callback(4));
const sameCallback = same;
console.log(Object.is(sameCallback(-0), -0), Number.isNaN(sameCallback(NaN)), sameCallback(undefined));
const typedOrder: string[] = [];
const typedHolder = {
    bias: 40,
    get method(): (this: { bias: number }, value: number) => number {
        typedOrder.push('target');
        return function(this: { bias: number }, value: number): number { return this.bias + value; };
    }
};
function typedArgument(): number { typedOrder.push('argument'); return 3; }
console.log(typedHolder.method(typedArgument()), typedOrder.join(','));
function numericTarget(value: number): number { return new.target ? value + 100 : value; }
const numericTargetCallback = numericTarget;
console.log(numericTargetCallback(9), new (numericTarget as any)(10) instanceof numericTarget);

function callLocalNumeric(base: number): number {
    const increment = (value: number): number => base + value;
    const alias = increment;
    const defaulted = (value: number = 4): number => base + value;
    const receiverAware = function(this: any, value: number): number {
        return this === undefined ? value + 10 : value;
    };
    console.log(alias === increment, alias(3), receiverAware(2), receiverAware.call({}, 2));
    return defaulted(undefined as any);
}
console.log(callLocalNumeric(7));
