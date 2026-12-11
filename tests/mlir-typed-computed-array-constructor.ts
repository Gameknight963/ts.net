export {};

function replaceArrayTest(key: string): void {
    const values = [1, 2];
    const constructor = (values as any)[key];
    constructor.isArray = (): boolean => false;
}

console.log(Array.isArray([1]));
replaceArrayTest("constructor");
console.log(Array.isArray([1]));
