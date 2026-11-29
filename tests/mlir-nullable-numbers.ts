function missing(flag: boolean): number | undefined { if (flag) return 3; }
function identity(value: number | undefined): number | undefined { return value; }
function explicit(): number | undefined { return undefined; }
function bare(): number | undefined { return; }
function fallback(value: number | undefined): number { return value ?? 17; }
function equal(a: number | undefined, b: number | undefined): void {
    console.log(a === b); console.log(a !== b);
    console.log(a == b); console.log(a != b);
}
console.log(missing(false)); console.log(missing(true));
console.log(identity(undefined)); console.log(identity(0)); console.log(identity(-0));
console.log(identity(NaN)); console.log(explicit()); console.log(bare());
console.log(fallback(undefined)); console.log(fallback(0)); console.log(fallback(-0));
console.log(fallback(NaN));
equal(undefined, undefined); equal(undefined, 0); equal(0, undefined);
equal(NaN, NaN); equal(-0, 0); equal(3, 3);
let value: number | undefined = undefined;
console.log(value); console.log(typeof value);
value = identity(4);
console.log(value); console.log(typeof value);
console.log(`value: ${value}`);
value = identity(undefined);
console.log(value); console.log(typeof value);
console.log(`value: ${value}`);
let copy: number | undefined = value;
console.log(copy); console.log(copy === undefined);
function conditional(flag: boolean): number | undefined { return flag ? 42 : undefined; }
console.log(conditional(false)); console.log(conditional(true));
function truth(value: number | undefined): void {
    if(value) console.log("truthy"); else console.log("falsey");
    console.log(typeof value);
    console.log(value || 9);
    console.log(value && 8);
}
truth(undefined); truth(NaN); truth(-0); truth(2);
function lazy(): number { console.log("rhs"); return 7; }
function nullish(value: number | undefined): number { return value ?? lazy(); }
console.log(nullish(0)); console.log(nullish(undefined));
function reverse(flag: boolean): number | undefined { return flag ? undefined : 12; }
function nested(first: boolean, second: boolean): number | undefined {
    return first ? (second ? 5 : undefined) : (second ? undefined : 8);
}
console.log(reverse(true)); console.log(reverse(false));
console.log(nested(true, true)); console.log(nested(true, false));
console.log(nested(false, true)); console.log(nested(false, false));
function assignment(flag: boolean): number | undefined {
    let slot: any = "old";
    let result: number | undefined = flag ? (slot = 42) : undefined;
    console.log(slot);
    return result;
}
console.log(assignment(true)); console.log(assignment(false));
