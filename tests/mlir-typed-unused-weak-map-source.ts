const cache = new WeakMap<object, number>();

export function lookup(key: object): number | undefined {
    return cache.get(key);
}

export function twice(value: number): number {
    return value * 2;
}
