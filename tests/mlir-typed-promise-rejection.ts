export {};

const parent = Promise.resolve(1);
const failed = parent.then((value: number): number => {
    const callbacks: (() => number)[] = [() => 10];
    console.log("reject");
    return callbacks[value]();
});
failed.then((value: number): number => {
    console.log("unexpected fulfillment");
    return value;
});
parent.then((value: number): number => {
    console.log("sibling reaction");
    return value;
});
console.log("synchronous");
