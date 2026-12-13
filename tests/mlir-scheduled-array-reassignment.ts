function run(): void {
    let values: number[] = [1];
    queueMicrotask(() => { console.log("replacement", values[0]); });
    values = [2];
}
run();
