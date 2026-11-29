export {};
const events: string[] = [];
async function loops(): Promise<string> {
    const reads: (() => number)[] = [];
    for (let i = 0; i < 4; i++) {
        try {
            reads.push(() => i);
            await 0;
            if (i === 1) continue;
            if (i === 2) break;
        } finally { events.push("finally" + i); await 0; }
    }
    let total = 0;
    for (const [value, other = 10] of [[1], [2, 3]]) {
        await 0; total += value + other;
        reads.push(() => value);
    }
    while (total < 18) { await 0; total++; }
    return reads.map(read => read()).join(",") + ":" + total;
}
async function protectedWork(): Promise<number> {
    try { await Promise.reject("failure"); return 0; }
    catch (error) { events.push(String(error)); await 0; return 1; }
    finally { events.push("last"); await 0; }
}
async function override(): Promise<number> {
    try { await 0; return 1; } finally { await 0; return 2; }
}
const receiver = { value: 7, method(value: number): number { events.push("method"); return this.value + value; } };
async function key(): Promise<"method"> { events.push("key"); await 0; return "method"; }
async function argument(): Promise<number> { events.push("argument"); receiver.method = () => 99; await 0; return 3; }
async function savedCall(): Promise<number> { return receiver[await key()](await argument()); }
async function pattern(): Promise<string> {
    const [first = await Promise.resolve(5), ...rest] = [undefined, 2, 3];
    const { value = await Promise.resolve(first + 1), ...tail } = {} as { value?: number, other?: number };
    return first + ":" + value + ":" + rest.join(",") + ":" + Object.keys(tail).length;
}
async function forAwait(): Promise<string> {
    const values: number[] = [];
    for await (const value of [Promise.resolve(1), 2, Promise.resolve(3)]) { values.push(value); if (value === 2) break; }
    return values.join(",");
}
Promise.all([loops(), protectedWork(), override(), savedCall(), pattern(), forAwait()]).then(values => {
    console.log(values.join("|"));
    console.log(events.join("|"));
});
async function varRedeclaration(): Promise<number> {
    var value = 5;
    await 0;
    const before = value;
    var value: number;
    return before + value;
}
varRedeclaration().then(value => console.log("var redeclaration", value));
async function parameterScope([value = 2]: number[] = [], read = () => value): Promise<number[]> {
    var value: number;
    await 0;
    value += 7;
    await 0;
    var value: number;
    return [read(), value];
}
parameterScope().then(values => console.log("parameter scope", values.join(",")));
