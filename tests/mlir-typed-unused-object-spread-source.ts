function value(label: string, result: number): number {
    console.log(label);
    return result;
}

const never = { exec: () => null } as unknown as RegExp;
const first = { never, number: value("first", 1) };
const second = { ...first, number: value("second", 2) };
const third = { ...second, number: value("third", 3) };
export const unused = { first, second, third };

export function answer(): number {
    return 42;
}
