export {};
function conditional(ready: boolean): number {
    try {
        // @ts-ignore Intentional self-reference tests a catchable TDZ error.
        let value: number = ready ? 7 : value;
        return value;
    } catch (error) { console.log("read", (error as Error).name); return -1; }
}
console.log(conditional(true), conditional(false));
function write(): number {
    try {
        // @ts-ignore Intentional write before initialization.
        let value: number = (value = 1);
        return value;
    } catch (error) { console.log("write", (error as Error).name); return -1; }
}
console.log(write());
function destructure(): number {
    try {
        // @ts-ignore Intentional self-reference in a lazy default.
        const [value = value]: number[] = [];
        return value;
    } catch (error) { console.log("default", (error as Error).name); return -1; }
}
console.log(destructure());
const outer = 9;
try {
    // @ts-ignore The inner binding shadows the initialized outer binding.
    const outer: number = outer + 1;
    console.log(outer);
} catch (error) { console.log("shadow", (error as Error).name); }
console.log(outer);
const holder = { read() { return holder; } };
console.log(holder.read() === holder);
function hoisted(): number {
    var value: number | undefined = value || 3;
    return value;
}
console.log(hoisted());
