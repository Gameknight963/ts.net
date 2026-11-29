export {};
function identity<T>(value: T): T { return value; }
const value: string = identity("hello");
console.log(value.length, value + "!");
const absent: string[] = [];
const result: any = identity(absent[99] + 1);
console.log(typeof result, result !== result);
const unknownString: unknown = "checked";
console.log((unknownString as string).length);
function optionalString(value?: string): string { return value!; }
console.log(typeof optionalString(), optionalString("ok"));
const trace: string[] = [];
function once(values: string[]): unknown { values.push("once"); return "value"; }
console.log((once(trace) as string).length, trace.join(","));
