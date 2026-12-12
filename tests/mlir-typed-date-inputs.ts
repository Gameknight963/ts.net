export {};

function fallback(): number {
    console.log("fallback");
    return 6000.75;
}

function stamp(options: { mtime?: string }): number {
    return +(new Date(options.mtime || fallback()) as unknown as number);
}

console.log(stamp({ mtime: "2024-01-01T00:00:00Z" }));
console.log(stamp({ mtime: "invalid" }));
console.log(stamp({ mtime: "" }));
console.log(stamp({}));

function isZero(options: { mtime?: string }): boolean {
    return (options.mtime as string | number | undefined) == 0;
}

console.log(isZero({ mtime: "0" }), isZero({ mtime: "" }), isZero({}), isZero({ mtime: "invalid" }));

function fromBoolean(options: { value?: boolean }): number {
    return +(new Date(options.value as any) as unknown as number);
}

console.log(fromBoolean({ value: false }), fromBoolean({ value: true }), fromBoolean({}));
console.log(+(new Date(void fallback() as any) as unknown as number));

function conditionalStamp(options: { mtime?: string }): number {
    return +(new Date(options.mtime == null ? fallback() : options.mtime) as unknown as number);
}

console.log(conditionalStamp({ mtime: "2024-01-01T00:00:00Z" }));
console.log(conditionalStamp({ mtime: "" }));
console.log(conditionalStamp({}));

function hasTime(options: { mtime?: string }): boolean {
    return null != options.mtime;
}

console.log(hasTime({ mtime: "" }), hasTime({}));
