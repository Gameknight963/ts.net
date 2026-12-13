function run(source: string): void {
    const tokens: string[] = source.split(",");
    const original: number[] = [1, 2];
    const numbers: number[] = original;
    const sample: number[] = [8];
    const tokenAt = (items: string[], index: number): string => items[index];
    const numberAt = (items: number[], index: number): number => items[index];

    console.log("sync", tokenAt(tokens, 0), numberAt(numbers, 0));
    queueMicrotask(() => {
        tokens[0] = "changed by microtask";
        numbers[3] = 5;
        sample[0]++;
        console.log("microtask", tokenAt(tokens, 0), numberAt(numbers, 2), numberAt(sample, 0));
    });
    setTimeout(() => {
        console.log("timer", tokenAt(tokens, 0), tokenAt(tokens, 9), numberAt(numbers, 0), numberAt(numbers, 3));
    }, 0);
    original[0] = 7;
}
run("one,two");
run("three,four");
