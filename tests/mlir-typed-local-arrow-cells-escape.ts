export {};

function setup(): () => number {
    let total: number = 0;
    let step: number = 1;
    const advance = (): number => {
        total += step++;
        return total;
    };
    const read = (): number => total;
    advance();
    return read;
}

console.log(setup()(), setup()());
