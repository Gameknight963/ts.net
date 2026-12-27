import "./structs";
import "./spans";
import "./attributes";
import "./exceptions";
import "./resources";
import "./events";
import "./generic-types";
import type { Vector, RectangularArray, Ref, In } from "dotnet";
import type { IValue, IMeasurement, Shape, ITable } from "dotnet:Contracts";
import { Table, Library, Access, Wide, WideMask, WideNumbers, HighBit, Small, Signed, DerivedMeter, Meter, Vectors, VectorReader } from "dotnet:Example";

/** @dotnet Config.Meters */
export function bump<T extends ITable>(input: T): T {
    input[1]++;
    return input;
}

/** @dotnet Config.Meters */
export function bumpClass<T extends Table>(input: T): number {
    let index: number = 0;
    input[index++] += 2;
    return index;
}

/** @dotnet Config.Meters */
export function constrained<T extends Meter>(input: T): T { return Library.AsMeter<T>(input); }

/** @dotnet Config.Meters */
export function forward<U, T extends Meter & IValue>(ignored: U, input: T): T { return constrained<T>(input); }

/** @dotnet Config.Meters */
export function update<T extends Meter>(input: T): Meter {
    input.Count += 3;
    input.Value++;
    return input;
}

/** @dotnet Config.Meters */
export function readInterface<T extends Meter>(input: T): number {
    const measure: IMeasurement = input;
    return measure.Read();
}

/** @dotnet Config.Meters */
export function area<T extends Shape>(input: T): number { return input.Area(); }

/** @dotnet Config.Meters */
export function rebind<T extends IValue>(input: T, next: T): T {
    input.Value = (input = next, 3);
    return input;
}

/** @dotnet Config.Meters */
export function copyAndUpdate<T extends IMeasurement>(input: T, next: T): T {
    let copy = input;
    copy.Value += (copy = next, 2);
    return copy;
}

/** @dotnet Config.Meters */
export function advanceRef<T extends IMeasurement>(input: Ref<T>): T {
    input.value.Value++;
    input.value.Read();
    return input.value;
}

/** @dotnet Config.Meters */
export function readIn<T extends IMeasurement>(input: In<T>): number {
    return input.value.Read();
}

/** @dotnet Config.Meters */
export function advance<T extends IMeasurement>(input: T, other: T): T {
    input.Value++;
    other.Value = 100;
    input.Read();
    return input;
}

/** @dotnet Config.Meters */
export function snapshot<T extends IMeasurement>(input: T): T {
    return Library.Keep<T>(input, input.Read());
}

/** @dotnet Config.Meters */
export function wideEnum(value: Wide, flags: Vector<WideMask>): Wide {
    const alias: Vector<WideMask> = WideNumbers.Same<WideMask>(flags);
    alias[0] = WideNumbers.Mask(WideMask.All);
    if (flags[0] < WideMask.High) return Wide.Zero;
    if (value === Wide.Precise) return WideNumbers.Accept(value);
    return Wide.Min;
}

/** @dotnet Config.Meters */
export function highBit(value: HighBit): HighBit {
    if (value > 0) return value;
    return HighBit.Set;
}

/** @dotnet Config.Meters */
export function swapAccess(items: Vector<Access>, next: Access): Access {
    const old: Access = items[0];
    items[0] = next;
    return old;
}

/** @dotnet Config.Meters */
export function copyEnum(items: Vector<Small>, grid: RectangularArray<Signed, 2>): Signed {
    items[0] = Small.Max;
    grid.Set(0, 0, Signed.Min);
    return grid.Get(0, 0);
}

/** @dotnet Config.Meters */
export function replace(items: Vector<Meter>, next: Meter): Meter {
    const old: Meter = items[0];
    items[0] = next;
    return old;
}

/** @dotnet Config.Meters */
export function widen(items: Vector<DerivedMeter>): Vector<Meter> {
    return items;
}

/** @dotnet Config.Meters */
export function putRow(rows: Vector<Vector<DerivedMeter>>, next: Vector<Meter>): void {
    const wide: Vector<Vector<Meter>> = rows;
    wide[0] = next;
}

/** @dotnet Config.Meters */
export function putCell(rows: RectangularArray<Vector<DerivedMeter>, 2>, next: Vector<Meter>): void {
    const wide: RectangularArray<Vector<Meter>, 2> = rows;
    wide.Set(0, 0, next);
}

/** @dotnet Config.Meters */
export function put3D(rows: RectangularArray<Vector<Meter>, 3>, next: Vector<Meter>): void {
    rows.Set(0, 1, 0, next);
}

/** @dotnet Config.Meters */
export function put4D(rows: RectangularArray<Vector<Meter>, 4>, next: Vector<Meter>): void {
    rows.Set(1, 0, 0, 0, next);
}

const table: Table = new Table();
console.log(bump(table)[1], bumpClass(table), table[0]);
const derived: Vector<DerivedMeter> = Vectors.Meters();
const wide: Vector<Meter> = derived;
forward("test", derived[0]).Value = 12;
const replacement: DerivedMeter = new DerivedMeter();
replacement.Value = 42;
const permissions: Vector<Access> = Vectors.Permissions();
const combined: number = Vectors.Combine(permissions[0], Access.Write);
const reader: VectorReader = new VectorReader();
console.log(Vectors.Read(derived), replace(wide, replacement).Value, derived[0].Value, reader.Count(wide), reader.Count("abc"), combined);
