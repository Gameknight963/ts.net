import type { int, byte } from "dotnet";

/** @dotnet Config.Values */
export function add(x: int, delta: int = -3): int { return x + delta; }

/** @dotnet Config.Values */
export function text(s: string = "", flag: boolean = false): string { return flag ? "set" : s; }

/** @dotnet Config.Values */
export function scale(x: byte = 2, factor: number = 1.5): number { return x * factor; }

/** @dotnet Config.Values */
export function choose<T>(x: T, y: T, flag: boolean = true): T { return flag ? x : y; }

/** @dotnet Config.Values */
export function local(): boolean {
    let calls: int = 0;
    const result: int = add(6, void calls++);
    return result === 3 && calls === 1 && add(7) === 4 && add(8, 1) === 9 &&
        text() === "" && text("hi") === "hi" && text(undefined, true) === "set" &&
        scale() === 3 && choose("yes", "no") === "yes";
}
