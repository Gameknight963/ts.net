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

function rebindFromArrow(source: string): number {
    const write = () => { source += "x"; };
    const read = () => source.length;
    const before = read();
    write();
    return before * 10 + read();
}

console.log(rebindFromArrow("ab"));
