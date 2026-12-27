import { IDisposable } from "dotnet:System";
import { IEnumerable, List, Dictionary } from "dotnet:System.Collections.Generic";
import type { int } from "dotnet";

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
