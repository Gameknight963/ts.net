export {};
const events: string[] = [];
function iterable(limit: number, fail = ""): any {
    let index = 0;
    return {
        [Symbol.iterator]() { events.push("start"); return this; },
        next() {
            const current = index++;
            events.push("next" + current);
            if (fail === "next") throw "next-error";
            return { done: current >= limit, get value() { events.push("value" + current); return current; } };
        },
        return() { events.push("return"); if (fail === "close") throw "close-error"; return {}; }
    };
}
const [, second] = iterable(3);
console.log(second, events.join("|")); events.length = 0;
const [] = iterable(3);
console.log(events.join("|")); events.length = 0;
let rest: any[] = [];
const target: any = { set value(value: any) { events.push("set" + value); }, set rest(value: any[]) { rest = value; events.push("set-rest"); } };
function receiver(): any { events.push("target"); return target; }
const propertyKey: any = { toString() { events.push("key"); return "value"; } };
([receiver()[propertyKey]] = iterable(3));
console.log(events.join("|")); events.length = 0;
([...receiver().rest] = iterable(2));
console.log(rest.join(","), events.join("|")); events.length = 0;
function fail(): number { events.push("default"); throw "default-error"; }
try { const [value = fail()] = iterable(0, "close"); console.log(value); } catch (error) { console.log(String(error)); }
console.log(events.join("|")); events.length = 0;
try { const [value] = iterable(3, "next"); console.log(value); } catch (error) { console.log(String(error)); }
console.log(events.join("|")); events.length = 0;
function badTarget(): any { events.push("target"); throw "target-error"; }
try { ([badTarget().value] = iterable(3, "close")); } catch (error) { console.log(String(error)); }
console.log(events.join("|")); events.length = 0;
const object: any = { get source() { events.push("get"); return undefined; } };
function key(): string { events.push("source-key"); return "source"; }
function initial(): number { events.push("default"); return 7; }
({ [key()]: receiver()[propertyKey] = initial() } = object);
console.log(events.join("|")); events.length = 0;
try { const { [key()]: value } = null as any; console.log(value); } catch (error: any) { console.log(error.name); }
console.log(events.join("|"));
try {
    // @ts-expect-error Exercise the runtime TDZ through a captured default.
    const [value = ((): number => value)()]: number[] = [];
    console.log(value);
} catch (error: any) { console.log(error.name); }
function hoisted(): void {
    const read = () => value;
    console.log(read());
    var [value] = [3];
    console.log(read());
}
hoisted();
namespace Exports {
    export const [first, second = first + 1] = [5];
    export let { value = second + 1 } = {} as { value?: number };
}
console.log(Exports.first, Exports.second, Exports.value);
