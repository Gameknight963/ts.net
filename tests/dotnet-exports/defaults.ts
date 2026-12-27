import type { int, byte, Vector } from "dotnet";

/** @dotnet Config.Values */
export function add(x: int, delta: int = -3): int { return x + delta; }

/** @dotnet Config.Values */
export function text(s: string = "", flag: boolean = false): string { return flag ? "set" : s; }

/** @dotnet Config.Values */
export function scale(x: byte = 2, factor: number = 1.5): number { return x * factor; }

/** @dotnet Config.Values */
export function choose<T>(x: T, y: T, flag: boolean = true): T { return flag ? x : y; }

/** @dotnet Config.Values */
export function label(value: string | null = null): string { return value ?? "missing"; }

/** @dotnet Config.Values */
export function optional(): boolean {
    let count: number = 0;
    return label() === "missing" && label(void count++) === "missing" && count === 1 && label("") === "";
}

/** @dotnet Config.Key */
export class Key { constructor(public name: string) {} }

/** @dotnet Config.OptionalBox */
export class OptionalBox<T extends Key> {
    constructor(public value: T | null) {}
    read(): T | null { return this.value; }
    clear(): void { this.value = null; }
    present(): boolean { return this.value !== null; }
}

/** @dotnet Config.Values */
export function maybe<T extends Key>(value: T | null = null): T | null {
    if (value === null) return null;
    return value;
}

/** @dotnet Config.Values */
export function missing<T extends Key>(): boolean { return maybe<T>() === null; }

/** @dotnet Config.Values */
export function relay<T extends Key>(value: T | null): T | null { return maybe<T>(value); }

/** @dotnet Config.Values */
export function hasKey(value: Key | null = null): boolean { return value !== null; }

/** @dotnet Config.Values */
export function keyDefault(): boolean { return !hasKey() && hasKey(new Key("ok")); }

/** @dotnet Config.Values */
export function empty(values: Vector<int> | null = null): boolean { return values === null; }

/** @dotnet Config.Values */
export function noValues(): boolean { return empty(); }

/** @dotnet Config.Values */
export function local(): boolean {
    let calls: int = 0;
    const result: int = add(6, void calls++);
    return result === 3 && calls === 1 && add(7) === 4 && add(8, 1) === 9 &&
        text() === "" && text("hi") === "hi" && text(undefined, true) === "set" &&
        scale() === 3 && choose("yes", "no") === "yes";
}
