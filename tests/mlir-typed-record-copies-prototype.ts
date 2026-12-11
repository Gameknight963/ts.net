export {};

function merge<A, B>(left: A, right: B): A & B {
    const result: Record<string, unknown> = {};
    for (const key in left) result[key] = left[key];
    for (const key in right) result[key] = right[key];
    return result as A & B;
}

Object.defineProperty(Object.prototype, "offset", {
    configurable: true,
    get(): number { return 90; },
    set(value: number) { console.log("setter", value); },
});
try {
    const result = merge({ offset: 3 }, { size: 4 });
    console.log(result.offset, result.size);
} finally {
    delete (Object.prototype as { offset?: number }).offset;
}
