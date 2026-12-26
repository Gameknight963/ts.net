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

/** @dotnet MyLib.Calc+Arithmetic+More */
export function cube(value: int): int { return square(value) * value; }

/** @dotnet MyLib.Calc+Arithmetic */
export function square(value: int): int { return value * value; }

/** @dotnet MyLib.Tools.Calc+Arithmetic */
export function negate(value: int): int { return -value; }

/** @dotnet */
export function subtract(a: int, b: int): int { return add(a, -b); }
