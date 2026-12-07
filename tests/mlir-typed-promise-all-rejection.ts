export {};

const parent = Promise.resolve(1);
const failed = parent.then((value: number): number => {
    const callbacks: (() => number)[] = [() => 10];
    console.log("reject");
    return callbacks[value]();
});
const sibling = parent.then((value: number): number => {
    console.log("sibling reaction");
    return value;
});
Promise.all([failed, sibling, failed]).then((values: number[]): number => {
    console.log("unexpected fulfillment");
    return values[0];
});
console.log("synchronous");
