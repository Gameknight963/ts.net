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
