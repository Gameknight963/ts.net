import type { int, Vector } from "dotnet";
import { Span, ReadOnlySpan } from "dotnet:System";

/** @dotnet Config.Windows */
export function bump(items: Span<int>): Span<int> {
    const tail: Span<int> = items.Slice(1);
    tail[0].value++;
    return tail;
}

/** @dotnet Config.Windows */
export function sum(items: ReadOnlySpan<int>): int {
    let total: int = 0;
    for (let i: int = 0; i < items.Length; ++i) total += items[i].value;
    return total;
}

/** @dotnet Config.Windows */
export function array(items: Vector<int>): int {
    bump(new Span<int>(items));
    return sum(new ReadOnlySpan<int>(items));
}
