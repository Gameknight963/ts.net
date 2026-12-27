import { box, cast, type byte, type int, type float, type Vector, type RectangularArray } from "dotnet";
import { List, KeyValuePair_2 as KeyValuePair } from "dotnet:System.Collections.Generic";
import { Object as ClrObject, DayOfWeek } from "dotnet:System";

/** @dotnet Jobs.Caption */
export class Caption {
    static header: string | null = null;
    name: string = "first";
    words: Vector<string | null> | null = null;
    constructor(public label: string | null) {}
    get title(): string | null { return this.label; }
    set title(value: string | null) { this.label = value; }
}

/** @dotnet Jobs.IEntry */
export interface IEntry {
    label: string | null;
    readonly key: string | null;
}

/** @dotnet Jobs.Entry */
export class Entry implements IEntry {
    constructor(public label: string | null, public readonly key: string | null) {}
}

/** @dotnet Jobs.Objects */
export function fallback(value: ClrObject | null, other: ClrObject): ClrObject {
    return value ?? other;
}

function fail(): string { throw new Error("unexpected fallback"); }

/** @dotnet Jobs.Objects */
export function orFail(value: string | null): string {
    return value ?? fail();
}

/** @dotnet Jobs.Objects */
export function maybeText(value: string, keep: boolean): string | null {
    return keep ? value : null;
}

/** @dotnet Jobs.Objects */
export function describe(value: string | null): string {
    let copy: string | null = value;
    if (copy === null) return "absent";
    if (!copy) return "empty";
    copy = maybeText(copy, true);
    return copy ?? "other";
}

/** @dotnet Jobs.Objects */
export function textItems(input: Vector<string | null>, other: Vector<string>): Vector<string | null> {
    input[0] = null;
    input[1] = input[0] ?? other[0];
    return input;
}

/** @dotnet Jobs.Objects */
export function textGroups(items: List<Vector<string | null> | null> | null): List<Vector<string | null> | null> | null {
    return items;
}

/** @dotnet Jobs.Objects */
export function textPair(pair: KeyValuePair<int, string | null>): KeyValuePair<int, string | null> {
    return pair;
}

/** @dotnet Jobs.Objects */
export function maybeItems(input: Vector<int>, keep: boolean): Vector<int> | null {
    return keep ? input : null;
}

/** @dotnet Jobs.Objects */
export function itemsOr(input: Vector<int> | null, other: Vector<int>): Vector<int> {
    const selected: Vector<int> = input ?? other;
    if (selected.length > 0) selected[0] = 17;
    return selected;
}

/** @dotnet Jobs.Objects */
export function matrix(input: RectangularArray<string, 2> | null): RectangularArray<string, 2> | null {
    return input;
}

/** @dotnet Jobs.Objects */
export function list(input: List<string> | null): List<string> | null { return input; }

/** @dotnet Jobs.Objects */
export function rows(input: Vector<Vector<int>> | null): Vector<Vector<int>> | null {
    if (input === null) return null;
    return input;
}

/** @dotnet Jobs.Objects */
export function maybe(value: ClrObject, keep: boolean): ClrObject | null {
    return keep ? value : null;
}

type Maybe = ClrObject | null;

/** @dotnet Jobs.Optional */
export class Optional {
    Pick(value: Maybe, other: Maybe): Maybe {
        if (value === null) return other;
        return value;
    }
}

/** @dotnet Jobs.Objects */
export function echo(value: ClrObject): ClrObject { return value; }

/** @dotnet Jobs.Objects */
export function wrap<T>(value: T): ClrObject { return box<T>(value); }

/** @dotnet Jobs.Objects */
export function unwrap<T>(value: ClrObject): T { return cast<T>(value); }

/** @dotnet Jobs.Objects */
export function pack(items: Vector<ClrObject>): Vector<ClrObject> {
    items[0] = box<byte>(12);
    items[1] = box<float>(2.5);
    items[2] = box<DayOfWeek>(DayOfWeek.Friday);
    items[3] = box<string>("ok");
    items[4] = box<Vector<ClrObject>>(items);
    return cast<Vector<ClrObject>>(items[4]);
}

/** @dotnet Jobs.Objects */
export function collect(items: List<ClrObject>, value: ClrObject): boolean {
    items.Add(value);
    items.Add(box<int>(42));
    return ClrObject.ReferenceEquals(items[0], value) && cast<int>(items[1]) === 42;
}

/** @dotnet Jobs.Objects */
export function readInt(value: ClrObject): int {
    return cast<int>(value);
}

/** @dotnet Jobs.Objects */
export function readString(value: ClrObject): string {
    return cast<string>(value);
}
