export {};
const savedLog = console.log;
const messages: string[] = [];
console.log = messages.push.bind(messages, "first");
console.log((console.log = messages.push.bind(messages, "second"), "argument"));
console.log("later");
savedLog(messages.join("|"));
Object.defineProperty(console, "log", { value: messages.push.bind(messages, "defined"), writable: true });
console.log("property");
savedLog(messages.join("|"));
const alias = console;
alias.log = messages.push.bind(messages, "alias");
console.log("last");
savedLog(messages.join("|"));
console.log = savedLog;
const savedKeys = Object.keys;
Object.keys = Object.values;
console.log(Object.keys({ x: "value" }).join(","));
const byteFiles: Record<string, Uint8Array> = {};
byteFiles["sample.txt"] = new Uint8Array([5, 8]);
console.log(Object.keys(byteFiles).join(","));
Object.keys = savedKeys;
console.log(Object.keys(byteFiles).join(","));
console.log(Object.keys({ x: "value" }).join(","));
const savedFinite = Number.isFinite;
Number.isFinite = Number.isNaN;
console.log(Number.isFinite(NaN), Number.isFinite(1));
Number.isFinite = savedFinite;
console.log(Number.isFinite(NaN), Number.isFinite(1));

const mathAlias = Math;
const maxDescriptor = Object.getOwnPropertyDescriptor(Math, "max")!;
Object.defineProperty(Math, "max", {
    configurable: true,
    get() {
        console.log(this === mathAlias);
        return function (this: Math, x: number, y: number) {
            return this === mathAlias ? x - y : 0;
        };
    }
});
console.log(Math.max(7, 3), mathAlias === Math);
Object.defineProperty(Math, "max", maxDescriptor);
console.log(Math.max(7, 3));

function shadowBuiltins(Math: { max(a: number, b: number): number }, Object: { keys(): number }) {
    return Math.max(2, 5) + Object.keys();
}
console.log(shadowBuiltins({max: (a, b) => a + b}, {keys: () => 12}));
console.log(performance === globalThis.performance, new Date(0).getTime());
