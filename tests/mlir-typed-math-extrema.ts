export {};

function clamp(value: number): number {
    return Math.max(0, Math.min(3, value));
}

function mark(label: string, value: number): number {
    console.log(label);
    return value;
}

console.log(clamp(0.5), clamp(-1), clamp(8));
console.log(Math.min(), Math.max(), Math.min(7), Math.max(9));
console.log(1 / Math.min(-0, 0), 1 / Math.min(0, -0), 1 / Math.min(-0, -0));
console.log(1 / Math.max(-0, 0), 1 / Math.max(0, -0), 1 / Math.max(-0, -0));
console.log(Math.max(mark("first", 0 / 0), mark("second", 2), mark("third", 5)));
console.log(Math.min(1 / 0, -1 / 0, 4), Math.max(-1 / 0, 1 / 0, 4));
const values: number[] = [6];
console.log(Math.min(values[0], 7), Math.max(values[2], 7));
// @ts-expect-error The runtime still coerces explicit undefined.
console.log(Math.min(void mark("void operand", 0), mark("after void", 2)));
console.log(Math.ceil(mark("ceil", 1.5)), Math.ceil(-1.5), 1 / Math.ceil(-0.1), 1 / Math.ceil(-0));
console.log(Math.ceil(values[2]), Math.ceil(1 / 0), Math.ceil(-1 / 0));

console.log(Math.log(mark("log", 1)), Math.log(-1), Math.log(-0), Math.log(0));
console.log(Math.log(values[2]), Math.log(1 / 0), Math.log(-1 / 0));
console.log(Math.ceil(Math.max(8, Math.min(13, Math.log(65536))) * 1.5));

function parseNumber(text?: string): number {
    return Number(text);
}

function inspectNaN(value?: number): boolean {
    // @ts-expect-error JavaScript accepts undefined and coerces it to NaN.
    return isNaN(value);
}

function inspectFinite(value?: number): boolean {
    // @ts-expect-error JavaScript accepts undefined and coerces it to NaN.
    return isFinite(value);
}

function printArgument(): number {
    console.log("argument evaluated");
    return 9;
}

function shadowed(): number {
    function Number(value: number): number { return value + 1; }
    return Number(4);
}

console.log(Number(), Number(undefined), Number(null), Number(true), Number(false));
console.log(1 / Number(-0), 1 / Number("-0"));
console.log(parseNumber(), parseNumber(""), parseNumber(" \t42.5e1 "), parseNumber("0x20"), parseNumber("4x"));
console.log(inspectNaN(), inspectFinite());
console.log(inspectNaN(Infinity), inspectFinite(Infinity));
console.log(inspectNaN(-Infinity), inspectFinite(-Infinity));
console.log(inspectNaN(-0), inspectFinite(-0));
console.log(inspectNaN(42), inspectFinite(42));
// @ts-expect-error The global predicates coerce strings in JavaScript.
console.log(isNaN("40"), isFinite("40"), isNaN("forty"), isFinite("forty"));
// @ts-expect-error Both global predicates accept omitted arguments in JavaScript.
console.log(isNaN(), isFinite());
// @ts-expect-error Extra arguments are evaluated and ignored in JavaScript.
console.log(Number("10", printArgument()));
console.log(Number(void printArgument()), shadowed());

function chooseBoolean(value: number, label: string = "negative"): any {
    if (value < 0) {
        console.log(label);
        return false;
    }
    return true;
}

function chooseNumber(value: boolean): any {
    if (value) return 11;
    return 12;
}

function chooseString(value: boolean): any {
    if (value) return "yes";
    return "no";
}

console.log(chooseBoolean(-1), chooseBoolean(1), chooseBoolean(-2, "supplied"));
console.log(chooseNumber(true), chooseNumber(false), chooseString(true), chooseString(false));
