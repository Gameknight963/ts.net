function run(): void {
    const first = (): number => second();
    try {
        first();
    } catch (error: unknown) {
        console.log("before initialization", error instanceof ReferenceError);
    }
    const second = (): number => 42;
    queueMicrotask(() => { console.log("after initialization", first()); });
}
run();
