import type { int, double, Vector } from "dotnet";

/** @dotnet MyLib.Numbers */
export function select(value: int): int { return value + 10; }

/** @dotnet MyLib.Generic */
export function first<T>(items: Vector<T>): T { return items[0]; }

/** @dotnet MyLib.Generic */
export function replaceSecond<T, U>(other: T, items: Vector<U>, next: U): U {
    items[1] = next;
    return items[1];
}

/** @dotnet MyLib.Generic */
export function selectLocal<T>(flag: boolean, first: T, second: T): T {
    let selected: T;
    if (flag) selected = first;
    else selected = second;
    first = selected;
    return first;
}

/** @dotnet MyLib.Generic */
export function identity<T>(value: T): T { return value; }

/** @dotnet MyLib.Generic */
export function relay<T>(value: T): T { return identity(value); }

/** @dotnet MyLib.Generic */
export function echo(value: string): string { return value; }

/** @dotnet MyLib.Generic */
export function invert(value: boolean): boolean { return !value; }

/** @dotnet MyLib.Generic */
export function second<T, U>(first: T, last: U): U { return last; }

/** @dotnet MyLib.Generic */
export function pick<T>(first: boolean, a: T, b: T): T {
    if (first) return a;
    return b;
}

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
