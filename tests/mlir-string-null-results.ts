export {};
const invalid = new Date(NaN), valid = new Date(0);
function result(date: Date): string { return date.toJSON(); }
function forward(value: string): string { return value; }
function defaulted(value = invalid.toJSON()): string { return value; }
const alias = invalid.toJSON;
const bound = alias.bind(invalid);
const values: string[] = [1, 2].map(bound);
function show(value = "fallback"): void { console.log("callback", value === null, typeof value); }
[1].map(bound).forEach(show);
class DefaultHolder { constructor(public value = "fallback") {} }
console.log("constructor", new DefaultHolder(invalid.toJSON()).value === null);
console.log(invalid.toJSON() === null, result(invalid) === null, forward(result(invalid)) === null);
console.log(bound() === null, alias.call(invalid) === null, values[0] === null, values[1] === null);
console.log(defaulted() === null, defaulted("present"), result(valid));
const record = { value: invalid.toJSON() };
class Holder { value = invalid.toJSON(); }
console.log(record.value === null, new Holder().value === null);
console.log(typeof result(invalid), result(invalid) ?? "missing", `${result(invalid)}`, result(invalid) + "!");
console.log(values.join(","), JSON.stringify(record));
try { console.log(result(invalid).length); } catch (error) { console.log(error instanceof TypeError); }
console.log(valid.toJSON().length, valid.toJSON().startsWith("1970"));
async function asynchronous(): Promise<string> { return result(invalid); }
asynchronous().then(value => console.log("async", value === null));
