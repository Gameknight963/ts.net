export {};
const trace: number[] = [];
class Base { set value(value: number) { trace.push(value); } }
class Derived extends Base {
    // @ts-expect-error Exercise JavaScript field definition over an inherited setter.
    value = 3;
}
const value = new Derived();
console.log(trace.length, Object.hasOwn(value, "value"), typeof value.value);
const key: any = "value";
const first = { get value(): number { return 1; }, [key]: 2 };
const second = { [key]: 1, get value(): number { return 2; }, set value(value: number) { trace.push(value); } };
console.log(first.value, second.value); second.value = 4; console.log(trace.join(","));
const prototype = { base: 1, method(value: number): number { return this.base + value; } };
const home = { __proto__: prototype, base: 3, method(value: number): number { return super.method(value) + arguments.length; } };
const moved = { base: 7, method: home.method };
console.log(home.method(2), moved.method(2), home.method.bind({ base: 9 }, 2)());
Object.setPrototypeOf(home, { base: 5, method(this: { base: number }, value: number): number { return this.base + value + 1; } });
console.log(moved.method(2));
class Self { static original = Self; }
console.log(Self.original === Self);
