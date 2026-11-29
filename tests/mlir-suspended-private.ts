export {};
const events: string[] = [];
const checks: ((value: object) => boolean)[] = [];
async function key(check: (value: object) => boolean, wait = Promise.resolve("read")): Promise<string> {
    checks.push(check); events.push("before:" + check({})); return await wait;
}
async function create(seed: number, wait: Promise<string>) {
    return class {
        [await key(value => #late in value, wait)]() { return this.#method(); }
        #late = seed;
        #method() { return this.#late; }
        set #pair(value: number) { this.#late = value; }
        get #pair() { return this.#late; }
        update(value: number) { this.#pair = value; return this.#pair; }
        static #count = seed;
        static { events.push("ready:" + seed); }
        static read() { return this.#count; }
        static has(value: object) { return #late in value; }
    };
}
function* defining(): Generator<string, any, string> {
    return class {
        [yield String((checks.push(value => #late in value), #late in {}))]() { return this.#late; }
        #late = 7;
    };
}
async function* asyncDefining(): AsyncGenerator<string, any, string> {
    return class {
        [yield await key(value => #late in value)]() { return this.#late; }
        #late = 9;
    };
}
async function main(): Promise<void> {
    let finishA!: (value: string) => void, finishB!: (value: string) => void;
    const first = create(2, new Promise<string>(resolve => { finishA = resolve; }));
    const second = create(4, new Promise<string>(resolve => { finishB = resolve; }));
    finishB("read"); const B = await second;
    finishA("read"); const A = await first;
    const a = new A(), b = new B();
    console.log(events.join("|"), (a as any).read(), (b as any).read(), a.update(6), A.read(), B.read());
    console.log(A.has(a), A.has(b), B.has(a), B.has(b), checks[0](a), checks[1](b));
    class Derived extends A {}
    try { Derived.read(); } catch (error: any) { console.log("static", error.name); }
    const generator = defining(); console.log("yield", generator.next().value);
    const C = generator.next("read").value; console.log("generator", new C().read());
    const cancelled = defining(); cancelled.next(); const leaked = checks[checks.length - 1]; cancelled.return(undefined);
    console.log("cancelled", leaked({}), leaked(new C()));
    const abrupt = defining(); abrupt.next(); const leakedThrow = checks[checks.length - 1];
    try { abrupt.throw("cancel"); } catch (error) { console.log("throw", error, leakedThrow(new C())); }
    let rejectKey!: (reason: unknown) => void;
    const rejected = create(8, new Promise<string>((_resolve, reject) => { rejectKey = reject; }));
    const failedCheck = checks[checks.length - 1]; rejectKey("key-error");
    try { await rejected; } catch (error) { console.log("rejected", error, failedCheck(a)); }
    const asynchronous = asyncDefining(); console.log("async yield", (await asynchronous.next()).value);
    const D = (await asynchronous.next("read")).value; console.log("async generator", new D().read());
    const stopped = asyncDefining(); await stopped.next(); const asyncCheck = checks[checks.length - 1]; await stopped.return(undefined);
    console.log("async cancelled", asyncCheck(new D()));
}
main();
