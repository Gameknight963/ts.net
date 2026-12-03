function compare(a: any, b: any): void {
    console.log(a === b); console.log(a !== b);
    console.log(a == b); console.log(a != b);
    console.log(a < b); console.log(a > b);
    console.log(a <= b); console.log(a >= b);
}
compare(null, undefined);
compare(0 / 0, 0 / 0);
compare(0, -0);
compare("0", false);
compare("10", 2);
compare("a", "b");
function compareLiterals(value: any): void {
    console.log("literal comparisons", value === undefined, undefined !== value,
        value === "1", "1" !== value, value === "", value == "1");
}
compareLiterals(undefined);
compareLiterals(null);
compareLiterals(NaN);
compareLiterals(1);
compareLiterals("1");
compareLiterals("");
compareLiterals({ [Symbol.toPrimitive]() { console.log("compare coerced"); return "1"; } });
function arithmetic(a: any, b: any): void {
    console.log(a + b); console.log(a - b); console.log(a * b);
    console.log(a / b); console.log(a % b); console.log(a ** b);
    console.log(a & b); console.log(a | b); console.log(a ^ b);
    console.log(a << b); console.log(a >> b); console.log(a >>> b);
}
arithmetic("7", 2);
arithmetic(null, 1);
arithmetic(undefined, 0);
arithmetic(-9.5, 33);
function unary(a: any): void {
    console.log(+a); console.log(-a); console.log(~a); console.log(!a);
}
unary("2"); unary(null); unary(undefined); unary(-0);
function update(a: any): void {
    console.log(a++); console.log(typeof a); console.log(a);
    console.log(--a); console.log(a--); console.log(++a);
    a += "!"; console.log(a);
    a = "8"; a -= 3; console.log(a);
    a *= 2; a /= 5; a **= 3; a %= 7; console.log(a);
    a &= 3; a |= 4; a ^= 1; a <<= 2; a >>= 1; a >>>= 1; console.log(a);
}
update("2"); update(""); update(null); update(undefined);
function rhs(): any { console.log("rhs"); return "fallback"; }
function nullish(a: any): any { return a ?? rhs(); }
console.log(nullish(false)); console.log(nullish(0)); console.log(nullish(""));
console.log(nullish(null)); console.log(nullish(undefined));
function mixed(a: number, b: string): number | string { return a || b; }
function conditional(flag: boolean): number | string { return flag ? 42 : "other"; }
console.log(mixed(0, "text")); console.log(mixed(2, "text"));
console.log(conditional(true)); console.log(conditional(false));
console.log((console.log("sequence side effect"), "result"));
function left(): any { console.log("left"); return "2"; }
function right(): any { console.log("right"); return 1; }
console.log(left() + right());
console.log(left() > right());
console.log("a" + null);
console.log(`undefined: ${undefined}`);
