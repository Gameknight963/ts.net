import type { int } from "dotnet";

/** @dotnet MyLib.Transform */
export type Transform<T, U> = (value: T) => U;

/** @dotnet MyLib.Notify */
export type Notify = (amount: int) => void;

/** @dotnet MyLib.Callbacks */
export function apply(map: Transform<int, string>, input: int): string {
    return map(input);
}

/** @dotnet MyLib.Callbacks */
export function send(callback: Notify, input: int): Notify {
    callback(input);
    return callback;
}

/** @dotnet MyLib.IChannel */
export interface Channel<T> {
    /** @dotnet event */
    add_Changed(handler: Transform<T, string>): void;
    /** @dotnet event */
    remove_Changed(handler: Transform<T, string>): void;
}

/** @dotnet MyLib.SingleChannel */
export class SingleChannel implements Channel<int> {
    private current: Transform<int, string>;
    constructor(private readonly fallback: Transform<int, string>) {
        this.current = fallback;
    }
    /** @dotnet event */
    remove_Changed(handler: Transform<int, string>): void {
        if (this.current === handler) this.current = this.fallback;
    }
    /** @dotnet event */
    add_Changed(handler: Transform<int, string>): void { this.current = handler; }
    Fire(value: int): string { return this.current(value); }
    add_Other(handler: Notify): void { handler(3); }
    remove_Other(handler: Notify): void { handler(4); }
}

/** @dotnet MyLib.IGrid */
export interface IGrid<T> {
    /** @dotnet indexer */
    get_Item(x: int, y: int): T;
    /** @dotnet indexer */
    set_Item(x: int, y: int, value: T): void;
}

/** @dotnet MyLib.Grid */
export class Grid implements IGrid<int> {
    public Value: int = 0;
    /** @dotnet indexer */
    set_Item(x: int, y: int, value: int): void { this.Value = value - x - y; }
    /** @dotnet indexer */
    get_Item(x: int, y: int): int { return this.Value + x + y; }
}

/** @dotnet MyLib.Offset */
export class Offset {
    constructor(public Value: int) {}
    /** @dotnet indexer */
    get_Item(index: int): int { return this.Value + index; }
    /** @dotnet indexer */
    set_Item(index: int, n: int): void { this.Value = n - index; }
}

/** @dotnet MyLib.IEntries */
export interface Entries {
    /** @dotnet indexer */
    get_Entry(name: string): string;
    /** @dotnet indexer */
    get_Entry(index: int): string;
    /** @dotnet indexer */
    set_Entry(a: int, b: int, value: string): void;
}

/** @dotnet MyLib.ICounter */
export interface Counter extends Named {
    Value: int;
    Add(amount: int): int;
    Add(label: string): int;
    Self(): Counter;
    Echo<T>(item: T): T;
    Keep<T extends Named>(item: T): T;
}

/** @dotnet MyLib.Labels+INamed */
export interface Named {
    readonly Name: string;
}

/** @dotnet MyLib.Counters */
export function bump(target: Counter, value: int): int {
    target.Value = value;
    target.Value++;
    return target.Keep<Counter>(target.Self()).Add(target.Echo<int>(3));
}

/** @dotnet MyLib.Counters */
export function label(target: Counter): int {
    return target.Add(target.Name);
}

/** @dotnet MyLib.Counters */
export function asNamed(target: Counter): Named {
    return target;
}

/** @dotnet MyLib.IRead */
export interface Read<T> {
    readonly Value: T;
}

/** @dotnet MyLib.IStore */
export interface Store<T> extends Read<T> {
    Replace(item: T): T;
    Project<U>(item: T, result: U): U;
}

/** @dotnet MyLib.INamedRead */
export interface NamedRead<T extends Named> extends Read<T> {
    EchoRead<U extends Named>(source: NamedRead<U>): NamedRead<U>;
}

/** @dotnet MyLib.INamedStore */
export interface NamedStore<T extends Named> extends Store<T>, NamedRead<T> {
    Find(name: string): T;
}

/** @dotnet MyLib.Counters */
export function update(store: Store<int>): int {
    return store.Replace(store.Value + 1);
}

/** @dotnet MyLib.Counters */
export function project(store: Store<int>): string {
    return store.Project<string>(store.Value, "ok");
}

/** @dotnet MyLib.Counters */
export function readName(store: NamedStore<Counter>): string {
    return store.EchoRead<Counter>(store).Value.Name;
}
