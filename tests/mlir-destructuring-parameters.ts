export {};
function sum([first, second = 2]: number[], { value = first }: { value?: number } = {}): number {
    return first + second + value;
}
console.log(sum([1]), sum([3, 4], { value: 5 }));
function capture([value = 1]: number[] = [], get = () => value): () => number {
    value += 2;
    return get;
}
console.log(capture()(), capture([4])());
const outer = 7;
function scopes([get = () => outer]: (() => number)[] = []): number {
    var outer = 9;
    return get() + outer;
}
console.log(scopes());
function bodyVar([value]: number[], get = () => value): number[] {
    var value = 9;
    return [get(), value];
}
console.log(bodyVar([3]).join(","));
function defaults([first = 2, second = first + 1]: number[]): number { return first + second; }
console.log(defaults([]), sum.length, capture.length);
