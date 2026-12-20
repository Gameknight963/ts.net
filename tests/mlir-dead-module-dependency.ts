function unused(): () => number {
    let count: number = 0;
    return (): number => ++count;
}

console.log("dependency initialized");
export const marker: number = 2;
