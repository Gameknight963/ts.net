export {};

function run(): number {
    const read = (): number => value;
    let total = 0;
    try {
        total += read();
    } catch (error) {
        if (error instanceof ReferenceError) total += 100;
    }
    const value: number = 7;
    return total + read();
}

console.log(run());

function runNamed(): number {
    let total = 0;
    try {
        total += read();
    } catch (error) {
        if (error instanceof ReferenceError) total += 100;
    }
    const value: number = 4;
    function read(): number { return value; }
    return total + read();
}

console.log(runNamed());

function runEarlySibling(early: boolean): number {
    const finish = (): number => advance(0);
    if (early) return finish();

    const advance = (depth: number): number => depth === 0 ? 10 : finish();
    return advance(1);
}

try {
    console.log(runEarlySibling(true));
} catch (error) {
    console.log(error instanceof ReferenceError);
}
console.log(runEarlySibling(false));
