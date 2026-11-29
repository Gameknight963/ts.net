export {};
const events: string[] = [];
function initial(): number { events.push("default"); return 2; }
async function* values(value = initial()): AsyncGenerator<number, number, number> {
    var value: number;
    events.push("body");
    try { const input = yield await Promise.resolve(value); yield input + value; return value + 1; }
    finally { events.push("finally"); await 0; events.push("finished"); }
}
const iterator = values();
console.log(events.join("|"));
Promise.all([iterator.next(), iterator.next(4), iterator.return(9)]).then(results => {
    console.log(results.map(result => result.done + ":" + result.value).join("|"));
    console.log(events.join("|"));
});
function fail(): number { throw "default-error"; }
async function* badDefault(value = fail()): AsyncGenerator<number, void, unknown> { yield value; }
try { badDefault(); } catch (error) { console.log("sync default", String(error)); }
async function* badBody(): AsyncGenerator<number, void, unknown> { events.push("bad-body"); throw "body-error"; }
const failure = badBody(); console.log("created body");
failure.next().catch(error => console.log("body rejected", error));
async function* delegate(): AsyncGenerator<number, void, unknown> { yield* [Promise.resolve(3), 4]; }
async function read(): Promise<string> { const values: number[] = []; for await (const value of delegate()) values.push(value); return values.join(","); }
read().then(result => console.log("delegated", result));
async function* parameter([value = 2]: number[] = [], get = () => value): AsyncGenerator<number, void, unknown> {
    var value: number;
    yield get() + value;
    value = 9;
    yield get() + value;
}
const parameters = parameter();
Promise.all([parameters.next(), parameters.next()]).then(results => console.log("parameters", results.map(result => result.value).join(",")));
async function* untouched(): AsyncGenerator<number, number, unknown> {
    events.push("wrong-early-body");
    try { yield 1; return 2; } finally { events.push("wrong-early-finally"); }
}
untouched().return(8).then(result => console.log("early return", result.value, result.done));
untouched().throw("early-error").catch(error => console.log("early throw", error));
async function defining(): Promise<number> {
    class Defined { [await Promise.resolve("method")]() { return 12; } }
    return (new Defined() as any).method();
}
defining().then(value => console.log("async class", value));
async function autoAccessor(): Promise<number> {
    class Defined {
        // @ts-expect-error Runtime-computed auto-accessor key is observed through any.
        accessor [await Promise.resolve("value")] = 7;
    }
    return (new Defined() as any).value;
}
autoAccessor().then(value => console.log("async accessor", value));
