export {};
function wrongString(): number {
    const value = { n: 1 };
    Object.defineProperty(value, "n", { get() { return "bad"; } });
    return value.n;
}
function wrongNull(): number {
    const value = { n: 1 };
    Object.defineProperty(value, "n", { get() { return null; } });
    return value.n;
}
function wrongProxy(): number {
    return new Proxy({ n: 1 }, { get() { return false; } }).n;
}
function wrongStringReceiver(): number {
    const value: Record<string, number> = "x" as any;
    return value["0"];
}
function unusedWrong(): number {
    const value = { n: 1 };
    Object.defineProperty(value, "n", { get() { return "bad"; } });
    value.n;
    return 1;
}
function missing(): number {
    const value = { n: 1 };
    Object.defineProperty(value, "n", { get() { return undefined; } });
    return value.n;
}
