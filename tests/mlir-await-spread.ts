export {};
const events: string[] = [];
let value = 4;
const symbol = Symbol("field");
const source = { get value() { events.push("get value"); return value; }, [symbol]: 6 };
Object.defineProperty(source, "hidden", { value: 8 });
async function copy() {
    return { ...source, after: await Promise.resolve().then(() => {
        events.push("await"); value = 40; source[symbol] = 60; return 2;
    }) };
}
async function run() {
    const result = await copy();
    console.log(events.join("|"), result.value, result[symbol], result.after);
    console.log(Object.keys(result).join("|"), (result as any).hidden, Object.getOwnPropertyDescriptor(result, "value")!.get);
    const empty = { ...(null as any), after: await 3, ...(undefined as any) };
    console.log(empty.after, Object.keys(empty).join("|"));
    const broken = { get value(): number { events.push("throw getter"); throw "getter error"; } };
    async function fail() { return { ...broken, after: await (events.push("unreachable"), 0) }; }
    try { await fail(); } catch (error) { console.log(error, events.join("|")); }
    function* generator(): Generator<number, typeof source & { after: number }, number> { return { ...source, after: yield 9 }; }
    const iterator = generator(); console.log(iterator.next().value);
    value = 400; source[symbol] = 600;
    const returned = iterator.next(7).value as { value: number; [symbol]: number; after: number };
    console.log(returned.value, returned[symbol], returned.after);
}
run();
