export {};
function identity<T>(value: T): T { return value; }
function first<T>(values: T[]): T | undefined { return values[0]; }
function field<T extends { x: number }>(value: T): number { return value.x; }
const numberValue: number = identity(3);
const booleanValue: boolean = identity(false);
const object = { x: 7, label: "same" };
const objectValue = identity(object);
console.log(numberValue + 2, booleanValue, objectValue === object, field(objectValue));
console.log(first([2, 3]), first<number>([]), typeof first<boolean>([]));
const unknownNumber: unknown = 4;
const unknownBoolean: unknown = true;
console.log((unknownNumber as number) + numberValue, unknownBoolean as boolean);
console.log((1 as any) as number);
const general: unknown = object;
console.log((general as { x: number }).x, (general as { x: number }) === object);
const array: unknown = [1, 2];
console.log((array as number[])[1]);
const trace: number[] = [];
function once(values: number[]): unknown { values.push(1); return 9; }
console.log((once(trace) as number) + 1, trace.length);
function optionalNumber(value?: number): number { return value!; }
function optionalBoolean(value?: boolean): boolean { return value!; }
console.log(typeof optionalNumber(), typeof optionalBoolean(), optionalNumber(0), optionalBoolean(false));
const constant = { x: 1 } as const;
const checked = { x: 2 } satisfies { x: number };
console.log(constant.x, checked.x);
