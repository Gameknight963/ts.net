import type { Vector, RectangularArray } from "dotnet";
import { DerivedMeter, Meter, Vectors, VectorReader } from "dotnet:Example";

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

const derived: Vector<DerivedMeter> = Vectors.Meters();
const wide: Vector<Meter> = derived;
const replacement: DerivedMeter = new DerivedMeter();
replacement.Value = 42;
const reader: VectorReader = new VectorReader();
console.log(Vectors.Read(derived), replace(wide, replacement).Value, derived[0].Value, reader.Count(wide), reader.Count("abc"));
