export {};
const object = {
    value: 2,
    method(step: number): number { this.value += step; return this.value; },
    make() { return () => this.value; }
};
console.log(object.method(3));
const read = object.make();
console.log(read(), read.call({ value: 99 }));
const other = { value: 8 };
console.log(object.method.call(other, 2), object.method.apply(other, [3]), object.method.bind(other, 4)());
console.log(object.value, other.value, object.method.length, object.make.length);
function direct(this: unknown): string { return typeof this; }
console.log(direct(), direct.call(3), direct.call(null));
function unmapped(value: number): string {
    value = 9;
    const original: any = arguments[0];
    arguments[0] = 7;
    return [value, original, arguments[0], arguments.length].join("|");
}
const unchecked: any = unmapped;
console.log(unchecked(1, 2, 3), unchecked(...[2, 3]));
function defaults(value: any = arguments.length, other: any = arguments[0]): string { return [value, other, arguments.length].join("|"); }
const withDefaults: any = defaults;
console.log(withDefaults(), withDefaults(undefined, 4), withDefaults(3, 4, 5));
function captureArguments() { return () => arguments.length; }
const capture: any = captureArguments;
const escaped = capture(1, 2, 3);
console.log(escaped(), escaped.call({ value: 99 }, 10));
const recursive = function named(value: number): number { return value === 0 ? arguments.length : named(value - 1); };
console.log(recursive(2));
function nested(value: number): string {
    const inner: any = function () { return arguments.length; };
    return [arguments.length, inner(1, 2, 3)].join("|");
}
console.log(nested(1));
function restArguments(...values: number[]): string { return [values.join(","), arguments.length].join("|"); }
console.log(restArguments(1, 2, 3), restArguments.length);
