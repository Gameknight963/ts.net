export {};
async function run() {
    const value = 99;
    for (let value of (queueMicrotask(() => {
        try { console.log("let", typeof value); } catch (error) { console.log("let", (error as Error).name); }
    }), await Promise.resolve([1, 2]))) await 0;
    console.log("outer", value);
    for (const missing of (queueMicrotask(() => {
        try { console.log("const", typeof missing); } catch (error) { console.log("const", (error as Error).name); }
    }), await Promise.resolve([] as number[]))) await 0;
    try {
        for (let rejected of (queueMicrotask(() => {
            try { console.log("rejected binding", typeof rejected); } catch (error) { console.log("rejected binding", (error as Error).name); }
        }), await Promise.reject<number[]>("rhs rejection"))) await 0;
    } catch (error) { console.log(error); }
    for (var hoisted of await Promise.resolve([] as number[])) await 0;
    console.log("var", typeof hoisted!);
}
run();
