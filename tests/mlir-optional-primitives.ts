function identity(value: boolean | undefined): boolean | undefined { return value; }
function missing(flag: boolean): boolean | undefined { if(flag) return false; }
function bare(): boolean | undefined { return; }
function explicit(): boolean | undefined { return undefined; }
function choose(flag: boolean): boolean | undefined { return flag ? true : undefined; }
function reverse(flag: boolean): boolean | undefined { return flag ? undefined : false; }
function show(value: boolean | undefined): void {
    console.log(value); console.log(typeof value);
    if(value) console.log("truthy"); else console.log("falsey");
    console.log(value ?? true);
    console.log(value || "fallback");
    console.log(value && "selected");
    console.log(`value: ${value}`);
}
show(identity(true)); show(identity(false)); show(identity(undefined));
show(missing(true)); show(missing(false)); show(bare()); show(explicit());
show(choose(true)); show(choose(false)); show(reverse(true)); show(reverse(false));
function equal(a: boolean | undefined, b: boolean | undefined): void {
    console.log(a === b); console.log(a !== b); console.log(a == b); console.log(a != b);
}
equal(undefined, undefined); equal(false, undefined); equal(undefined, false);
equal(false, false); equal(false, true); equal(true, true);
function stringIdentity(value: string | undefined): string | undefined { return value; }
function stringForward(value: string | undefined): string | undefined { return stringIdentity(value); }
function showString(value: string | undefined): void {
    console.log(value); console.log(typeof value);
    console.log(value ?? "fallback");
    console.log(`value: ${value}`);
}
showString(stringIdentity("")); showString(stringIdentity("text")); showString(stringIdentity(undefined));
showString(stringForward("forwarded")); showString(stringForward(undefined));
function manyReturns(value: number): string {
    if(value < 0) return "negative";
    if(value === 0) return "zero";
    return "positive";
}
console.log(manyReturns(-1)); console.log(manyReturns(0)); console.log(manyReturns(1));
function nested(first: boolean, second: boolean): boolean | undefined {
    return first ? (second ? false : undefined) : (second ? undefined : true);
}
show(nested(true, true)); show(nested(true, false)); show(nested(false, true)); show(nested(false, false));
function accept(value: number): boolean {
    if(value < 2) return false;
    return true;
}
function typedLoop(count: number): number {
    let total = 0;
    for(let i=0;i<count;i++) {
        const text = manyReturns(i-2);
        const selected = accept(i);
        if(selected) total += text.length; else total -= text.length;
    }
    return total;
}
console.log(typedLoop(6));
