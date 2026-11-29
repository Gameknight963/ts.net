export {};
function numeric(value: any): number { let number: number = value; number = value; return number; }
function boolean(value: any): boolean { let result: boolean = value; result = value; return result; }
function argument(value: any): number { return numeric(value); }
function returned(value: any): number { return value; }
function conditional(flag: boolean, value: any): number { return flag ? 42 : value; }
function arithmetic(value: any): number { return value + 1; }
function booleanReturn(value: any): boolean { return value; }
console.log(numeric(3), argument(4), returned(5), conditional(false, 6), conditional(true, "unused"), arithmetic(7));
console.log(boolean(false), boolean(true), booleanReturn(false), 1 / numeric(-0));
const nan = numeric(NaN); console.log(nan !== nan);
console.log(typeof numeric(undefined), typeof returned(undefined), typeof boolean(undefined));
console.log(typeof conditional(false, undefined), arithmetic(undefined));
