export {};
console.log(typeof top);
var top: any = 3;
var top: any;
console.log(top);
var top: any = undefined;
console.log(typeof top);
function hoisted(flag: boolean): any {
    console.log(typeof value);
    if (flag) { var value: any = 7; }
    var value: any;
    return value;
}
console.log(hoisted(true), hoisted(false));
function loop(): number {
    var total = 0;
    for (var i = 0; i < 3; i++) { var term = i + 1; total += term; }
    console.log(i, term!);
    return total;
}
console.log(loop());
function parameter(value: number): number { var value: number; return value; }
function parameterWrite(value: number): number { var value: number = value + 1; return value; }
function defaultParameter(value = 5): number { var value: number; return value; }
console.log(parameter(2), parameterWrite(2), defaultParameter(), defaultParameter(8));
function restParameter(...value: number[]): number { var value: number[]; return value.length; }
console.log(restParameter(1, 2));
function repeated(value: number): number {
    if (value > 0) { var result = 1; } else { var result = 2; }
    var result: number;
    return result;
}
console.log(repeated(1), repeated(0));
function missing(): void { var numberValue: number | undefined; var boolValue: boolean | undefined; var textValue: string | undefined; console.log(typeof numberValue, typeof boolValue, typeof textValue); }
missing();
var self: any = self;
console.log(typeof self);
function shadow(): number { var value = 1; { let value = 2; console.log(value); } return value; }
console.log(shadow());
