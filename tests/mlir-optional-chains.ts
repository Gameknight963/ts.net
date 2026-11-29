export {};
const events: string[] = [];
let absent: any = undefined;
function key(): string { events.push("key"); return "method"; }
function argument(): number { events.push("argument"); return 3; }
console.log(absent?.[key()](argument()), absent?.method?.(argument()));
const object: any = {
    value: 7,
    get method() {
        events.push("getter");
        return function(this: any, value = 0): any { return this === object ? this.value + value : "unbound"; };
    },
    factory() { return function(this: any): string { return this === undefined ? "unbound" : "bound"; }; }
};
console.log(object?.method(argument()), object.method?.(argument()), (object?.method)(argument()));
console.log((object.method as any)(), (object?.method as any)());
const extracted = object?.method;
console.log(extracted(), (0, object.method)(), (true ? object.method : object.method)());
console.log(object.factory()?.());
let original: any;
original = function(this: any): number { return this.value; };
const mutable: any = { value: 9, method: original };
function replace(): number { mutable.method = () => 99; return 0; }
console.log(mutable.method?.(replace()), mutable.method());
const sparse: any[] = [1, , 3];
function collect(...values: any[]): string { return values.map(value => String(value)).join(","); }
console.log(collect?.(...sparse));
console.log((0 as any)?.toString(), (false as any)?.toString(), ("" as any)?.length);
try { absent?.value.next; console.log("skipped"); } catch { console.log("wrong"); }
try { (absent?.value).next; } catch (error: any) { console.log(error.name); }
class Private {
    #value = 11;
    #method(): number { return this.#value; }
    #missing: (() => number) | undefined;
    static read(value: Private): number | undefined { return value.#method?.(); }
    missing(): number | undefined { return this.#missing?.(); }
}
console.log(Private.read(new Private()), new Private().missing());
console.log(events.join("|"));
