import type { long, ulong, nint, nuint, Ref, int, Vector, RectangularArray } from "dotnet";

/** @dotnet Config.Wide */
export function advance(x: nint): nint { return x + 1n; }

/** @dotnet Config.Wide */
export function half(x: nuint): nuint { return x >> 1n; }

/** @dotnet Config.Wide */
export function update(x: Ref<nint>, y: Vector<nint>): nint {
    y[0] = x.value;
    x.value = -3n;
    return ++y[0];
}

/** @dotnet Config.Wide */
export function bounds(low: long = -9223372036854775808n, high: ulong = 0xffff_ffff_ffff_ffffn): boolean {
    return low === -9223372036854775808n && high === 18446744073709551615n;
}

/** @dotnet Config.Wide */
export function localBounds(): boolean {
    return bounds() && !bounds(0n) && !bounds(undefined, 0n);
}

/** @dotnet Config.Wide */
export function increment(value: long): long {
    return value + 1n;
}

/** @dotnet Config.Wide */
export function divide(value: ulong, divisor: ulong): ulong {
    return value / divisor;
}

/** @dotnet Config.Wide */
export function signed(value: long, divisor: long): long {
    let total: long = value;
    total += 9007199254740993n;
    return total / divisor;
}

/** @dotnet Config.Wide */
export function max(): ulong {
    return 0xffff_ffff_ffff_ffffn;
}

/** @dotnet Config.Wide */
export function minimum(): long {
    return -9223372036854775808n;
}

/** @dotnet Config.Wide */
export function high(value: ulong): boolean {
    return value >= 0x8000000000000000n;
}

/** @dotnet Config.Wide */
export function shift(value: ulong, amount: ulong): ulong {
    return (value >> amount) ^ 1n;
}

/** @dotnet Config.Wide */
export function mask(value: long): long {
    return (value * 3n) & 0xffn;
}

/** @dotnet Config.Wide */
export function remainder(value: ulong, divisor: ulong): ulong {
    return value % divisor;
}

/** @dotnet Config.Wide */
export function negate(value: long): long {
    return -value;
}

/** @dotnet Config.Wide */
export function signedShift(value: long, count: long): long {
    return value >> count;
}

/** @dotnet Config.Wide */
export function overflow(): ulong {
    let value: ulong = 18446744073709551615n;
    return ++value;
}

/** @dotnet Config.Wide */
export function bump(items: Vector<ulong>, i: int): ulong {
    return ++items[i];
}

/** @dotnet Config.Wide */
export function copy(row: Vector<long>, matrix: RectangularArray<long, 2>): Vector<long> {
    row[0] = 9007199254740993n;
    matrix.Set(0, 1, 1n + row[0]);
    return row;
}
