/// <reference lib="esnext.disposable" />
export {};
async function ordering(asynchronous: boolean): Promise<string> {
    const events: string[] = [];
    try {
        await using first = { [Symbol.dispose]() { events.push("first"); } };
        const second: any = asynchronous
            ? { [Symbol.asyncDispose](): Promise<void> { events.push("second"); queueMicrotask(() => events.push("queued")); throw "dispose-error"; } }
            : { [Symbol.dispose]() { events.push("second"); queueMicrotask(() => events.push("queued")); throw "dispose-error"; } };
        await using value = second;
    } catch (error) { events.push(String(error)); }
    events.push("after");
    return events.join("|");
}
async function nullish(): Promise<string> {
    const events: string[] = [];
    { queueMicrotask(() => events.push("queued")); await using value = null; }
    events.push("after"); return events.join("|");
}
async function fallback(): Promise<string> {
    const events: string[] = [];
    {
        await using value = { [Symbol.dispose](): any { events.push("dispose"); return { get then() { events.push("wrong-then"); return undefined; } }; } };
        events.push("body");
    }
    events.push("after"); return events.join("|");
}
async function suppressed(): Promise<string> {
    try {
        await using value = { async [Symbol.asyncDispose]() { await 0; throw "dispose"; } };
        throw undefined;
    } catch (error: any) { return error.name + ":" + error.error + ":" + (error.suppressed === undefined); }
}
async function main(): Promise<void> {
    console.log(await ordering(false)); console.log(await ordering(true));
    console.log(await nullish()); console.log(await fallback()); console.log(await suppressed());
    const stack = new AsyncDisposableStack(); stack.defer(async () => { await 0; console.log("deferred"); }); await stack.disposeAsync();
    console.log(stack.disposed);
    await awaitedAcquisition();
}
async function awaitedAcquisition(): Promise<void> {
    async function acquire(name: string) { await 0; console.log("acquire", name); return { [Symbol.dispose]() { console.log("close", name); } }; }
    await using resource = await acquire("awaited");
    using synchronous = await acquire("sync-awaited");
    console.log("acquired");
}
main();
