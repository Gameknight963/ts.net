export {};
function cast(value: unknown): string { return value as string; }
function accept(value: string): void { console.log(value === null, typeof value); }
const value = null as unknown as string;
console.log(value === null, typeof value, cast(null) === null);
accept(value);
const record = { value: cast(null) };
const values: string[] = [value, cast(null)];
console.log(record.value === null, values[0] === null, values[1] === null);
try { console.log((null as unknown as string).length); } catch (error) { console.log(error instanceof TypeError); }
console.log(cast("present"), cast(undefined));
