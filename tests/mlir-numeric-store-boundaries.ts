export {};
function nullStore(): void { (null as any).value = 1; }
function undefinedStore(): void { (undefined as any).value = 1; }
function nullKeyStore(): void {
    const key: any = { [Symbol.toPrimitive]() { throw new Error("key coerced before nullish check"); } };
    (null as any)[key] = 1;
}
