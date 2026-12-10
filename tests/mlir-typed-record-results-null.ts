export {};

interface Item { value: number }
function choose(item: Item, flag: boolean): Item | null {
    if (!flag) return null;
    return item;
}
function work(flag: boolean): void {
    const item = { value: 7 };
    const result = choose(item, flag);
    console.log(result === undefined, result === null, result === item);
}
work(false);
work(true);
