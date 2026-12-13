function run(): void {
    const helper = (): number => 42;
    const values: (() => number)[] = [helper];
    queueMicrotask(() => { console.log("same function", values[0] === helper, helper()); });
}
run();
