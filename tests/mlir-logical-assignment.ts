export {};
let absent: number | undefined;
let zero = 0, present = 2, flag = false, text: string | undefined;
console.log(absent ??= 3, absent, zero &&= 9, zero ||= 4, present ||= 8, flag ||= true, text ??= "text");
let missing: any = null, nan: any = NaN, empty: any = "";
console.log(missing ??= 5, nan ??= 8, empty ??= "wrong", empty ||= "fallback");
function fail(): never { throw "wrong RHS"; }
console.log(present ||= fail(), zero ??= fail(), flag ||= fail());
const events: string[] = [];
let stored: any;
const target = { get value(): any { events.push("get"); return stored; }, set value(value: any) { events.push("set:" + value); stored = value; } };
function receiver(): any { events.push("receiver"); return target; }
const key: any = { toString() { events.push("key"); return "value"; } };
console.log(receiver()[key] ??= (events.push("rhs"), 6), events.join("|")); events.length = 0;
console.log(receiver()[key] ||= fail(), events.join("|")); events.length = 0;
console.log(receiver()[key] &&= (events.push("rhs"), 7), events.join("|"));
const array = [0, 2]; let index = 0;
console.log(array[index++] ||= 4, index, array[0], array[1]);
class Base { storage: number | undefined; get value() { return this.storage; } set value(value: number | undefined) { this.storage = value; } }
class Derived extends Base {
    #value: number | undefined;
    update() { return [this.#value ??= 3, this.#value ||= 9, this.#value &&= 4, super.value ??= 5, this.value]; }
}
console.log(new Derived().update().join("|"));
const readonly: any = Object.defineProperty({}, "value", { value: 2 });
console.log(readonly.value ||= fail(), readonly.value ??= fail());
try { readonly.value &&= 3; } catch (error: any) { console.log(error.name); }
function captured() { let value: number | undefined; return () => [value ??= 1, value &&= value + 1].join("|"); }
const next = captured(); console.log(next(), next());
const texts: { value?: string } = {};
console.log(texts.value ??= "first", texts.value &&= "last", texts.value ||= "wrong");
function additions(values: string[]) {
    let local: any;
    const object: any = {};
    console.log(local ||= values[0] + 1, typeof local, object.value ??= values[0] + 2, typeof object.value);
}
additions([]); additions(["item"]);
