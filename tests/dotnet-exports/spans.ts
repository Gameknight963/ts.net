import type { int, Vector, Ref, In } from "dotnet";
import { Span, ReadOnlySpan } from "dotnet:System";
import { Window } from "dotnet:Example";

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

/** @dotnet Config.Windows */
export function first(items: Span<int>): Ref<int> { return items[0]; }

/** @dotnet Config.Windows */
export function view(items: ReadOnlySpan<int>): In<int> { return items[0]; }

/** @dotnet Config.Windows */
export function next(items: Span<int>): Ref<int> { return first(items.Slice(1)); }

/** @dotnet Config.Windows */
export function single(value: Ref<int>): Span<int> { return new Span<int>(value); }

/** @dotnet Config.Windows */
export function observe(value: In<int>): ReadOnlySpan<int> { return new ReadOnlySpan<int>(value); }

/** @dotnet Config.Windows */
export function local(value: int): int {
    const temp: Ref<int> = { value: value };
    const window: Span<int> = new Span<int>(temp);
    window[0].value++;
    return temp.value;
}

/** @dotnet Config.Windows */
export function wrap(items: Span<int>): Window { return new Window(items); }

/** @dotnet Config.Windows */
export function edit(items: Window): int {
    items.Set(0, items.Get(0) + 1);
    return items.Count;
}

/** @dotnet readonly ref struct Config.BufferView */
export class BufferView {
    constructor(private readonly items: Span<int>) {}
    count(): int { return this.items.Length; }
    update(i: int, value: int): void { this.items[i].value = value; }
}

/** @dotnet Config.Windows */
export function change(items: Span<int>): int {
    const view: BufferView = new BufferView(items);
    view.update(1, 21);
    return view.count();
}
