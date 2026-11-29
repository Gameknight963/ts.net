export {};
const events: string[] = [];
const object: any = { get value() { events.push("getter"); return 1; }, method() { events.push("call"); return 7; } };
const absent: any = null;
function key(): string { events.push("key"); return "value"; }
console.log(delete absent?.[key()], delete object?.[key()], Object.hasOwn(object, "value"));
// @ts-expect-error Valid JavaScript: deleting a call result evaluates the call.
console.log(delete object?.method(), Object.hasOwn(object, "method"));
const wrapped: any = { get value() { events.push("wrong-getter"); throw 1; } };
// @ts-expect-error Assertions disappear from the deleted reference.
console.log(delete (wrapped.value as any), Object.hasOwn(wrapped, "value"));
// @ts-expect-error Exercise an asserted optional reference.
console.log(delete (absent?.value as any));
const fixed: any = {};
Object.defineProperty(fixed, "value", { value: 3, configurable: false });
try { console.log(delete fixed?.value); } catch (error: any) { console.log(error.name); }
const keyObject: any = { toString() { events.push("coerce"); return "x"; } };
const numeric: any = { x: 2 };
console.log(delete numeric[keyObject], Object.hasOwn(numeric, "x"));
class Base { value = 1; }
class Derived extends Base {
    remove(): boolean {
        // @ts-expect-error Observe the ReferenceError before key coercion.
        return delete (super[keyObject] as any);
    }
}
try { new Derived().remove(); } catch (error: any) { console.log(error.name); }
console.log(events.join("|"));
const array = [1, 2, 3];
console.log(delete array[1], array.length, 1 in array);
function deleteKey(value: any, key: number | undefined): boolean {
    // @ts-expect-error Undefined is coerced to a property key at runtime.
    return delete value[key];
}
const indexed: any = { 1: 1, undefined: 2 };
console.log(deleteKey(indexed, 1), deleteKey(indexed, undefined), Object.keys(indexed).length);
