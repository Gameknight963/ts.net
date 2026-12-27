import { Func, IDisposable } from "dotnet:System";
import { IEnumerable, List, Dictionary } from "dotnet:System.Collections.Generic";
import type { int, Vector } from "dotnet";

/** @dotnet Jobs.Sequences */
export function scan(items: Vector<int>, other: Vector<int>): int {
    let total: int = 0;
    for (const value of items) {
        items = other;
        if (value < 0) continue;
        if (value === 0) break;
        total += value;
    }
    return total;
}

/** @dotnet Jobs.Sequences */
export function firstVector<T>(items: Vector<T>, fallback: T): T {
    for (const item of items) return item;
    return fallback;
}

/** @dotnet Jobs.Sequences */
export function text(items: Vector<string | null>): string {
    let result: string = "";
    for (const item of items) result += item ?? "!";
    return result;
}

/** @dotnet Jobs.Sequences */
export function releaseVector(items: Vector<IDisposable>): int {
    let count: int = 0;
    for (using item of items) {
        count++;
        if (count === 2) break;
    }
    return count;
}

/** @dotnet Jobs.Sequences */
export function vectorCallbacks(items: Vector<int>): List<Func<int>> {
    const result: List<Func<int>> = new List<Func<int>>();
    for (let item of items) result.Add(new Func<int>((): int => ++item));
    return result;
}

/** @dotnet Jobs.Sequences */
export function sum(items: IEnumerable<int>): int {
    let total: int = 0;
    for (const x of items) {
        if (x < 0) continue;
        if (x === 0) break;
        total += x;
    }
    return total;
}

/** @dotnet Jobs.Sequences */
export function first(items: IEnumerable<int>): int {
    for (const x of items) return x;
    return -1;
}

/** @dotnet Jobs.Sequences */
export function all(items: List<int>): int {
    let total: int = 0;
    for (let item of items) total += item;
    return total;
}

/** @dotnet Jobs.Sequences */
export function entries(items: Dictionary<string, int>): int {
    let total: int = 0;
    for (const entry of items) total += entry.Value;
    return total;
}

/** @dotnet Jobs.Sequences */
export function pick<T>(items: IEnumerable<T>, fallback: T): T {
    for (const item of items) return item;
    return fallback;
}

/** @dotnet Jobs.Sequences */
export function identity<T>(items: IEnumerable<T>): IEnumerable<T> {
    return items;
}

/** @dotnet Jobs.Sequences */
export function releaseAll(items: IEnumerable<IDisposable>): int {
    let count: int = 0;
    for (using item of items) count++;
    return count;
}

/** @dotnet Jobs.Sequences */
export function callbacks(items: IEnumerable<int>): List<Func<int>> {
    const result: List<Func<int>> = new List<Func<int>>();
    for (let item of items) {
        result.Add(new Func<int>((): int => ++item));
        result.Add(new Func<int>((): int => item));
    }
    return result;
}

/** @dotnet Jobs.Sequences */
export function shared(items: IEnumerable<int>): List<Func<int>> {
    const result: List<Func<int>> = new List<Func<int>>();
    let outer: int = 0;
    for (const item of items) {
        outer += item;
        result.Add(new Func<int>((): int => outer));
    }
    return result;
}

/** @dotnet Jobs.Sequences */
export function mixed(items: IEnumerable<int>): List<Func<int>> {
    const result: List<Func<int>> = new List<Func<int>>();
    let total: int = 0;
    for (let item of items) {
        result.Add(new Func<int>((): int => {
            total += item;
            item++;
            return total;
        }));
    }
    return result;
}

/** @dotnet Jobs.Sequences */
export function nested(rows: IEnumerable<int>, columns: IEnumerable<int>): List<Func<int>> {
    const result: List<Func<int>> = new List<Func<int>>();
    let total: int = 0;
    for (let row of rows) {
        for (let column of columns) {
            result.Add(new Func<int>((): int => {
                total += column;
                return total;
            }));
            result.Add(new Func<int>((): int => {
                row += column;
                return row;
            }));
        }
    }
    return result;
}

const values: List<int> = new List<int>();
values.Add(3);
values.Add(-1);
values.Add(4);
values.Add(0);
values.Add(10);
const pairs: Dictionary<string, int> = new Dictionary<string, int>();
pairs.Add("one", 1);
pairs.Add("two", 2);
console.log(sum(values), all(values), entries(pairs));
