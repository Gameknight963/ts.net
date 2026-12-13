export {};

interface Match { value: number }

function find(index: number): Match | null {
    return index === 2 ? { value: 7 } : null;
}

function search(index: number): number {
    let result = find(2);
    if (!result) return -1;
    result = find(index);
    // @ts-expect-error The reassignment invalidates the guard.
    return result.value;
}

console.log(search(2));
