export {};
const events: string[] = [];
function iterable(mode: string): any {
    let index = 0;
    return {
        [Symbol.iterator]() { events.push("start"); if (mode === "start") throw "start-error"; return this; },
        next() {
            events.push("next" + index);
            if (mode === "next") throw "next-error";
            if (mode === "done") return { get done() { throw "done-error"; } };
            if (mode === "value") return { done: false, get value() { throw "value-error"; } };
            return { done: index === 2, value: index++ };
        },
        get return(): any {
            events.push("get-return");
            if (mode === "getter") throw "getter-error";
            if (mode === "noncallable") return 1;
            return () => {
                events.push("return");
                if (mode === "close") throw "close-error";
                if (mode === "primitive") return 1;
                return {};
            };
        }
    };
}
function run(mode: string, action: string): string {
    try {
        for (const value of iterable(mode)) {
            events.push("body" + value);
            if (action === "break") break;
            if (action === "return") return "returned";
            if (action === "throw") throw "body-error";
            try { if (action === "continue") continue; } finally { events.push("finally"); }
        }
        return "done";
    } catch (error: any) { return typeof error === "string" ? error : error.name; }
}
console.log(run("ok", "break"), run("ok", "return"), run("ok", "continue"), run("ok", "normal"));
console.log(events.join("|")); events.length = 0;
console.log(run("start", "break"), run("next", "break"), run("done", "break"), run("value", "break"));
console.log(events.join("|")); events.length = 0;
console.log(run("getter", "break"), run("noncallable", "return"), run("primitive", "break"));
console.log(run("getter", "throw"), run("close", "throw"), run("primitive", "throw"));
console.log(events.join("|")); events.length = 0;
function badTarget(): any { events.push("target"); throw "target-error"; }
try { for (badTarget().value of iterable("ok")) { } } catch (error) { console.log(String(error)); }
console.log(events.join("|")); events.length = 0;
const targetBox: any = { set value(value: any) { events.push("set" + value); } };
function target(): any { events.push("target"); return targetBox; }
function key(): string { events.push("key"); return "value"; }
for (target()[key()] of iterable("ok")) break;
console.log(events.join("|")); events.length = 0;
outer: for (const first of iterable("ok")) {
    for (const second of iterable("ok")) {
        try { if (first === 0) continue outer; break outer; }
        finally { events.push("finally" + first + second); }
    }
}
console.log(events.join("|"));
events.length = 0;
for (const value of iterable("ok")) {
    try { break; }
    finally { events.push("override" + value); if (value === 0) continue; }
}
console.log(events.join("|"));
