export {};

function show(value: string = "fallback"): string {
    return typeof value + ":" + value;
}

console.log(show());
console.log(show(undefined));
console.log(show(null as any));
console.log(show(42 as any));
