import type { Vector, int } from "dotnet";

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
