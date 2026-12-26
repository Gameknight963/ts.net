import type { int, double } from "dotnet";

/** @dotnet */
export function add(a: int, b: int): int { return a + b; }

/** @dotnet */
export function increment(a: int): number { return a + 1; }

/** @dotnet */
export function multiply(a: int, b: int): int { return a * b; }

/** @dotnet */
export function quotient(a: int, b: int): int { return a / b; }

/** @dotnet */
export function remainder(a: int, b: int): int { return a % b; }

/** @dotnet */
export function mixed(a: int, b: double): double { return a + b; }

/** @dotnet */
export function local(a: int, b: int): double {
    const c: int = a + b;
    return c * 2;
}

/** @dotnet MyLib.Calc */
export function scale(value: double, amount: number): double { return value * amount; }

/** @dotnet */
export function subtract(a: int, b: int): int { return add(a, -b); }
