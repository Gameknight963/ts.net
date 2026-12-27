import type { Ptr, Vector, Ref, In, int, byte, uint, float, char, long, ulong, nuint } from "dotnet";

/** @dotnet Config.IAdvance */
export interface IAdvance {
    Step(p: Ptr<int>): Ptr<int>;
}

/** @dotnet Config.Advance */
export class Advance implements IAdvance {
    Count: int = 0;
    Step(p: Ptr<int>): Ptr<int> {
        p[1] += 2;
        return p.add(1);
    }
}

/** @dotnet Config.Pointers */
export function next(buffer: Ptr<int>, offset: int): Ptr<int> {
    buffer[offset]++;
    return buffer.add(offset);
}

/** @dotnet Config.Pointers */
export function previous(buffer: Ptr<int>, offset: int): Ptr<int> {
    const item: Ptr<int> = buffer.sub(offset);
    item.value += 7;
    return item;
}

/** @dotnet Config.Pointers */
export function fill(buffer: Ptr<byte>, length: int, value: byte): void {
    for (let i: int = 0; i < length; i++) buffer[i] = value;
}

/** @dotnet Config.Pointers */
export function widths(bits: Ptr<uint>, units: Ptr<char>, numbers: Ptr<float>, flags: Ptr<boolean>, values: Ptr<number>): void {
    bits[1]++;
    units[1] = units[0] + 1;
    numbers[1] = numbers[0] + 0.25;
    flags[1] = !flags[0];
    values[1] = values[0] * 2;
}

/** @dotnet Config.Pointers */
export function native(bits: Ptr<nuint>): void {
    bits[1] = bits.value >> 1n;
}

/** @dotnet Config.Pointers */
export function wide(signed: Ptr<long>, bits: Ptr<ulong>): void {
    signed[1] = signed.value - 1n;
    bits[1] = bits.value >> 1n;
}

/** @dotnet Config.IPoint */
export interface IPoint {
    Add(dx: int): void;
    readonly Sum: int;
}

/** @dotnet struct Config.Segment */
export class Segment {
    constructor(public Start: Point, public End: Point) {}
    Offset(dx: int): void { this.Start.Add(dx); this.End.Add(dx); }
}

/** @dotnet struct Config.Point */
export class Point implements IPoint {
    constructor(public X: int, public Y: int) {}
    Add(dx: int): void { this.X += dx; }
    get Sum(): int { return this.X + this.Y; }
    set First(value: int) { this.X = value; }
}

/** @dotnet Config.Geometry */
export function shifted(p: Point, dx: int): Point {
    p.Add(dx);
    return p;
}

/** @dotnet Config.Geometry */
export function adjust(items: Vector<Point>): int {
    items[0].Add(5);
    return items[0].Sum;
}

/** @dotnet Config.Geometry */
export function sample(items: Ptr<Point>): int {
    items[1].X++;
    return items[1].Sum;
}

/** @dotnet Config.Geometry */
export function separate(value: Point): int {
    const a: IPoint = value;
    const b: IPoint = value;
    const alias: IPoint = a;
    a.Add(5);
    alias.Add(2);
    return a.Sum * 100 + b.Sum;
}

/** @dotnet Config.ICode */
export interface ICode { Code: int; }

/** @dotnet struct Config.Message
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit")
 */
export class Message {
    constructor(
        /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(0) */ public Text: string,
        /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(8) */ public Code: int) {}
}

/** @dotnet struct Config.Packet
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Explicit", {"Size":16})
 */
export class Packet implements ICode {
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(8) */
    Code: int = 7;
    /** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(8) */
    Alias: int = 7;
    constructor(/** @dotnetAttribute System.Runtime.InteropServices.FieldOffsetAttribute(0) */ public Tag: byte) {}
}

/** @dotnet struct Config.Packed
 * @dotnetAttribute System.Runtime.InteropServices.StructLayoutAttribute("Sequential", {"Pack":1})
 */
export class Packed {
    constructor(public Tag: byte, public Code: int) {}
}

/** @dotnet Config.Geometry */
export function update(p: Ptr<Packet>): int {
    p[1].Code++;
    return p[0].Tag + p[1].Alias;
}

/** @dotnet struct Config.CellPair */
export class CellPair<T> {
    constructor(public Left: Cell<T>, public Right: Cell<T>) {}
}

/** @dotnet struct Config.Cell */
export class Cell<T> {
    constructor(public Value: T) {}
    Change(value: T): T {
        const old: T = this.Value;
        this.Value = value;
        return old;
    }
}

/** @dotnet Config.Geometry */
export function change(input: Cell<int>, value: int): Cell<int> {
    input.Change(value);
    return input;
}

/** @dotnet Config.Geometry */
export function changeCellPair(entries: Ptr<CellPair<int>>, value: int): int {
    return entries[1].Right.Change(value);
}

/** @dotnet readonly struct Config.Stamp */
export class Stamp {
    constructor(public readonly Value: int) {}
    Read(ignored: int): int { return this.Value; }
}

/** @dotnet struct Config.Mutable */
export class Mutable {
    constructor(public Value: int) {}
    /** @dotnet readonly */
    Read(ignored: int): int { return this.Value; }
    Increment(): int { return ++this.Value; }
    /** @dotnet readonly */
    OnCopy(): int { return this.Increment(); }
}

/** @dotnet Config.Geometry */
export function readSame(source: In<Mutable>, alias: Ref<Mutable>): int {
    return source.value.Read(alias.value.Increment());
}

/** @dotnet readonly struct Config.Snapshot */
export class Snapshot {
    constructor(public readonly Item: Mutable, public readonly Target: Advance) {}
    Next(): int { return this.Item.Increment(); }
    Update(): int { return ++this.Target.Count; }
}
