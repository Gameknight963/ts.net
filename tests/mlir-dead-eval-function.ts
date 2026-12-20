export {};
function observable(): () => number {
    let count: number = 0;
    return (): number => ++count;
}
eval("console.log(1)");
