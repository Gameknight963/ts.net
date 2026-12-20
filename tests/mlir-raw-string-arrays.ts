export {};

function work(): number {
    const source: string[] = ["alpha", "beta", "gamma"];
    const mapped: string[] = source.map((value: string): string => value + "!");
    let total: number = 0;
    for (let i: number = 0; i < mapped.length; i++) {
        total += mapped[i].length;
    }
    for (let i: number = 0; i < source.length; i++) {
        total += source[i].length;
    }
    const empty: string[] = [];
    const emptyMapped: string[] = empty.map((value: string): string => value + "!");
    total += emptyMapped.length;
    const joinedSource: string[] = ["x", "y"];
    total += joinedSource.map((value: string): string => value + "!").join("|").length;
    return total;
}

console.log(work());
