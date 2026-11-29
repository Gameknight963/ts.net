function echo(value: unknown): unknown { return value; }
function relay(value: any): unknown { return echo(value); }
function describe(value: unknown): string { return typeof value; }
function show(value: any): void {
    console.log(describe(relay(value)));
    console.log(relay(value));
    if (value) console.log("truthy"); else console.log("falsey");
}
function nothing(): void { return; }
function fallsThrough(flag: boolean): unknown { if (flag) return "present"; }
function explicitUndefined(): unknown { return undefined; }
function scalarResult(): unknown { return 42; }
let value: any = 1;
show(value);
value = -0; show(value);
value = 0 / 0; show(value);
value = true; show(value);
value = false; show(value);
value = ""; show(value);
value = "hello"; show(value);
value = null; show(value);
value = undefined; show(value);
console.log(nothing());
console.log(fallsThrough(false));
console.log(fallsThrough(true));
console.log(explicitUndefined());
console.log(scalarResult());
console.log(void console.log("void side effect"));
let nullable: string | null = null;
console.log(nullable);
nullable = "defined";
console.log(nullable);
let unknownValue: unknown = false;
console.log(unknownValue);
unknownValue = null;
console.log(unknownValue);
function choose(flag: boolean, a: unknown, b: unknown): unknown { return flag ? a : b; }
function and(a: any, b: any): any { return a && b; }
function or(a: any, b: any): any { return a || b; }
console.log(choose(true, null, undefined));
console.log(choose(false, null, undefined));
console.log(and(null, "unused"));
console.log(and("yes", undefined));
console.log(or(undefined, "fallback"));
console.log(or("kept", null));
let uninitialized: any;
console.log(uninitialized);
let uninitializedUnknown: unknown;
console.log(uninitializedUnknown);
