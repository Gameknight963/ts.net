export {};
function booleanNumber(value: boolean): number { return +value; }
function stringNumber(value: string): number { return +value; }
console.log(booleanNumber(true), booleanNumber(false), +(1 === 1), +(1 < 0));
for (const value of ['', '12', '-0', '0x20', ' 3 ', 'bad']) {
    const number = stringNumber(value);
    console.log(number, Object.is(number, -0), Number.isNaN(number));
}
let missingBoolean: boolean | undefined;
console.log(Number.isNaN(booleanNumber(missingBoolean as boolean)));
console.log(stringNumber(null as unknown as string), Number.isNaN(stringNumber(undefined as unknown as string)));
function operations(value: any): void {
    console.log(+value, -value, ~value, Object.is(-value, -0));
}
for (const value of [true, false, '12', '-0', '', null, undefined]) operations(value);
let calls = 0;
const value = { valueOf() { calls++; return 7; } };
operations(value);
console.log(calls);
const large: any = 3n;
console.log(-large, ~large);
try { console.log(+large); } catch (error) { console.log(error instanceof TypeError); }
const symbol: any = Symbol('value');
for (const operation of [(value: any) => +value, (value: any) => -value, (value: any) => ~value]) {
    try { operation(symbol); } catch (error) { console.log(error instanceof TypeError); }
}
