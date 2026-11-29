export {};
let previous: IArguments | undefined;
let defaults = 0;
function describe(this: any, value = ++defaults, ...rest: any[]): string {
    const current = arguments;
    const fresh = current !== previous; previous = current;
    return (this?.name ?? "free") + ":" + arguments.length + ":" + value + ":" + rest.length + ":" + fresh;
}
const callable: any = describe;
console.log(callable(), callable(), callable(undefined), callable(7, 8));
const receiver = { name: "receiver", method: callable };
console.log(receiver.method(), receiver.method?.(), (receiver.method as any)());
const extracted = receiver.method; console.log(extracted());
const bound = callable.bind({ name: "bound" }); console.log(bound());
let gets = 0;
const getter = { name: "getter", get method() { gets++; return callable; } };
console.log(getter.method(), gets);
let lastArguments: any;
const proxy: any = new Proxy(describe, {
    apply(target, receiver, values) {
        const fresh = values !== lastArguments; lastArguments = values;
        console.log("trap", values.length, fresh);
        return Reflect.apply(target, receiver, values);
    }
});
console.log(proxy(), proxy());
const text: any = "abc";
console.log(text.slice(), text.substring(), text.at(), text.charCodeAt(), text.indexOf());
class Base { method(this: any): string { return this.name; } }
class Derived extends Base { name = "super"; invoke() { return super.method(); } }
console.log(new Derived().invoke());
const events: string[] = [];
const empty = { [Symbol.iterator]() { events.push("iterator"); return { next() { events.push("next"); return { done: true as const, value: undefined }; } }; } };
console.log(callable(...empty), events.join("|"));
const missing: any = undefined; console.log(missing?.());
async function main(): Promise<void> {
    const resolved: any = await Promise.resolve(callable);
    console.log(resolved());
    console.log((await Promise.resolve(receiver)).method());
}
main();
