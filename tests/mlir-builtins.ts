export {};
console.log(Math.max(1, 4, 2), Math.floor(1.9), Math.PI > 3);
console.log(performance.now() >= 0, Object.hasOwn({ x: 1 }, "x"));
const max = Math.max;
console.log(max(...[2, 6, 4]));
const missing: any = undefined;
const numericText: any = "3";
console.log(Number.isNaN(NaN), Number.isNaN(missing), isNaN(missing));
console.log(Number.isFinite(3), Number.isFinite(numericText), isFinite(numericText));
console.log(Number.isInteger(2), Number.isInteger(2.5), Number.isSafeInteger(9007199254740992));
const finite = Number.isFinite;
console.log(finite(1), finite(undefined));
console.log(parseInt("12px", 10), parseFloat("2.5px"), String(42), Boolean(0));
const map = new Map<string, number>([["x", 3], ["y", 4]]);
console.log(map.get("x"), map.has("z"), map.size, map instanceof Map);
map.set("x", 9);
console.log(map.get("x"));
const set = new Set<number>([1, 1, 2]);
console.log(set.size, set.has(2), set instanceof Set);
const date = new Date(0);
console.log(date.getUTCFullYear(), date instanceof Date);
const error = new TypeError("message");
console.log(error.name, error.message, error instanceof Error, error instanceof TypeError);
const typed = new Float64Array([1, 2, 3]);
console.log(typed.length, typed[1], typed instanceof Float64Array, Array.isArray(typed));
const constructor = Map;
const indirect = new constructor<string, number>();
indirect.set("a", 7);
console.log(indirect.get("a"));
const changing: any = { constructor: Map };
const captured = new changing.constructor((changing.constructor = Set, [["key", 8]]));
console.log(captured instanceof Map, captured.get("key"), changing.constructor === Set);
console.log();
console.log(...["spread", 1, true]);

function minPair(first: number, second: number): number { return Math.min(first, second); }
function minMixed(first: any, second: number): number { return Math.min(first, second); }
console.log(minPair(3, 4), max(3, 4), Math.min(), Math.max(4));
console.log(1 / minPair(0, -0), 1 / minPair(-0, 0), 1 / max(0, -0), 1 / max(-0, 0));
console.log(minPair(3, NaN), minPair(undefined as unknown as number, 2), max(Infinity, -Infinity));
let callSteps = 0;
const minInput = {valueOf() { callSteps = callSteps * 10 + 2; return 3; }};
function minArgument(): number { callSteps = callSteps * 10 + 1; return 4; }
console.log(minMixed(minInput, minArgument()), callSteps);
console.log(minMixed("8", 9), minMixed(null, 5), minMixed(false, 2));
for (const invalid of [2n, Symbol()]) {
    try { minMixed(invalid, 5); } catch { console.log("conversion rejected"); }
}
const min = Math.min;
function replaceMinDuringArgument(): number {
    Math.min = function (this: Math, first: number, second: number) {
        return this === Math ? (first === undefined ? second : first + second) : 0;
    };
    return 7;
}
console.log(Math.min(2, replaceMinDuringArgument()));
console.log(minPair(2, 7), minPair(undefined as unknown as number, 7));
const proxyMin = new Proxy(min, {
    apply(target, receiver, args) {
        console.log(receiver === Math, args.length, args[0] === undefined);
        return Reflect.apply(target, receiver, args);
    }
});
Math.min = proxyMin;
console.log(minPair(undefined as unknown as number, 7));
Math.min = min;
let convertedAfterNaN = false;
Math.min(NaN, {valueOf() { convertedAfterNaN = true; return 0; }} as any, 2);
console.log(convertedAfterNaN);

const clockName: string = ["per", "formance"].join("");
const clock = (globalThis as any)[clockName] as Performance;
const originalNow = Object.getOwnPropertyDescriptor(clock, "now");
try {
    clock.now = (): number => 137;
    console.log("clock through global alias", performance.now());
} finally {
    if (originalNow) Object.defineProperty(clock, "now", originalNow);
    else Reflect.deleteProperty(clock, "now");
}

const originalValueOf = Date.prototype.valueOf;
try {
    Date.prototype.valueOf = () => 12345;
    console.log((new Date(1) as unknown as number) / 5);
} finally {
    Date.prototype.valueOf = originalValueOf;
}
