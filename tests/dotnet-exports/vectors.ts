import type { Vector, RectangularArray, int, byte, sbyte, short, ushort, char, float, uint } from "dotnet";

/** @dotnet Config.Vectors */
export function divideUnsigned(value: uint, divisor: uint): uint { return value / divisor; }

/** @dotnet Config.Vectors */
export function unsignedRemainder(values: Vector<uint>, value: uint = 4294967295): uint {
    values[0] = value;
    return values[0] % 7;
}

/** @dotnet Config.Vectors */
export function roundSingle(values: Vector<float>, value: float = 0.125): float {
    let rounded: float = value + 1;
    values[0] = rounded;
    rounded += 1;
    return rounded - value;
}

/** @dotnet Config.Vectors */
export function codeUnit(units: Vector<char>, replacement: char = 55296): char {
    const previous: char = units[0];
    units[0] = replacement;
    return previous;
}

/** @dotnet Config.Vectors */
export function wrap(bytes: Vector<byte>, signed: Vector<sbyte>, shorts: Vector<short>, words: Vector<ushort>): byte {
    signed[0]--;
    shorts[0]++;
    words[0]--;
    return ++bytes[0];
}

/** @dotnet Config.Vectors */
export function fill(grid: RectangularArray<byte, 2>, rows: Vector<Vector<sbyte>>): short {
    grid.Set(0, 0, rows[0][0]);
    return grid.Get(0, 0) + rows[0][0];
}

/** @dotnet Config.Vectors */
export function bump(values: Vector<int>): Vector<int> {
    for (let i: int = 0; i < values.length; i++) values[i]++;
    return values;
}

/** @dotnet Config.Vectors */
export function assign(numbers: Vector<number>, flags: Vector<boolean>, labels: Vector<string>): void {
    numbers[0] += 2.5;
    flags[0] = !flags[0];
    labels[0] += "!";
}

/** @dotnet Config.Vectors */
export function increment(values: Vector<int>, index: int): int {
    return ++values[index];
}

/** @dotnet Config.Vectors */
export function replaceRow(grid: Vector<Vector<int>>, row: Vector<int>): Vector<int> {
    let selected: Vector<int> = grid[0];
    if (grid.length > 1) selected = grid[1];
    grid[0] = row;
    selected[0] += 4;
    return selected;
}

/** @dotnet Config.Vectors */
export function label(grid: Vector<Vector<string>>): string {
    return grid[1][0];
}

/** @dotnet Config.Vectors */
export function copyLast(grid: RectangularArray<int, 2>): int {
    const last: int = grid.GetLength(1) - 1;
    const n: int = grid.Get(0, last);
    grid.Set(1, 0, n + 1);
    return grid.Get(1, 0);
}

/** @dotnet Config.Vectors */
export function labels(grid: RectangularArray<string, 3>): RectangularArray<string, 3> {
    grid.Set(0, 0, 1, grid.Get(0, 0, 0) + "!");
    return grid;
}

/** @dotnet Config.Vectors */
export function exchange(grids: Vector<RectangularArray<int, 2>>, cells: RectangularArray<Vector<int>, 2>): Vector<int> {
    const previous: Vector<int> = cells.Get(0, 1);
    grids[0].Set(1, 2, previous[0]);
    cells.Set(0, 1, cells.Get(0, 0));
    return previous;
}
