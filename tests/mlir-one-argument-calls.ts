export {};
const events: string[] = [];
let previous: IArguments | undefined;
function inspect(this: any, value = 7, ...rest: any[]): string {
    const fresh = previous !== arguments; previous = arguments;
    return `${this?.tag ?? "free"}:${arguments.length}:${value}:${rest.length}:${fresh}`;
}
const call: any = inspect;
console.log(call(), call(undefined), call(3), call(3, 4));
let selected: any = inspect;
const object = { tag: "before", get method() { events.push("get"); return selected; } };
function argument(): number { events.push("argument"); object.tag = "after"; selected = () => "wrong target"; return 5; }
console.log(object.method(argument()), events.join("|"));
let lastApply: any;
const proxy: any = new Proxy(inspect, { apply(target, receiver, values) {
    console.log("apply", values.length, values !== lastApply); lastApply = values;
    return Reflect.apply(target, receiver, values);
} });
console.log(proxy(1), proxy(undefined), proxy(2));
const bound = call.bind({ tag: "bound" }); console.log(bound(6));
const text: any = "abcd";
console.log(text.slice(1), text.substring(2), text.at(-1), text.charCodeAt(2), text.indexOf("c"));
console.log(([] as any[]).push(9), [1, 2].at(1));
const superObject = {
    __proto__: String.prototype,
    [Symbol.toPrimitive](hint: string) { events.push("convert " + hint); return "abcd"; },
    run() { return super.slice(1); }
};
console.log(superObject.run(), events.join("|"));

function Record(this: any, value = 8, ...rest: any[]): void {
    this.value = value; this.count = arguments.length; this.rest = rest.length;
    this.target = new.target;
}
const Constructor: any = Record;
let lastConstruct: any;
const ConstructProxy: any = new Proxy(Constructor, { construct(target, values, newTarget) {
    console.log("construct", values.length, values !== lastConstruct); lastConstruct = values;
    return Reflect.construct(target, values, newTarget);
} });
for (const value of [new Constructor(), new Constructor(undefined), new Constructor(3), new Constructor(3, 4), new ConstructProxy(5)]) {
    console.log(value.value, value.count, value.rest, value instanceof Constructor, value.target === ConstructProxy);
}
const boundConstructor: any = Constructor.bind(null);
console.log(new boundConstructor(6).value, new boundConstructor(6).target === Constructor);
class Base { value: any; constructor(value = 9) { this.value = value; } }
class Derived extends Base { extra = 10; }
console.log(new Derived().value, new Derived(4).value, new Derived(undefined).extra);
function* single(): Generator<number> { events.push("open"); try { yield 11; } finally { events.push("close"); } }
console.log(call(...single()), new Constructor(...single()).count, events.join("|"));
const missing: any = undefined; console.log(missing?.(argument()));
const invalid: any = 3;
try { invalid(argument()); } catch { console.log("invalid call", events.join("|")); }
try { new invalid(argument()); } catch { console.log("invalid new", events.join("|")); }
async function later(): Promise<void> {
    const receiver: any = { tag: "async", method: inspect };
    console.log(receiver.method(await Promise.resolve(12)));
    console.log((await Promise.resolve(call))(13));
}
later();
