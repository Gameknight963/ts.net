export {};

interface Item { value: number }
function choose(item: Item, flag: boolean): Item | null {
    return flag ? item : null;
}
function work(flag: boolean): void {
    const item = { value: 7 };
    const result = choose(item, flag);
    console.log(result === undefined, result === null, result === item);
}
work(false);
work(true);
