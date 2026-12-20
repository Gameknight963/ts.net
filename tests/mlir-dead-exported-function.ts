export function observable(): () => number {
    let count: number = 0;
    return (): number => ++count;
}
console.log(1);
