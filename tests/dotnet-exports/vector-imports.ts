import type { int, Vector, RectangularArray, byte, sbyte, short, ushort, char, float, uint } from "dotnet";
import { identity, first, replaceSecond } from "dotnet:MyLib.Generic";
import { HighBit, Batch, Vectors, Accumulator, Meter, Library, Item, Access, DerivedMeter } from "dotnet:Example";
import { Vectors as Exported } from "dotnet:Config";

const singles: Vector<float> = Vectors.Singles();
const singleValue: float = 16777217;
console.log(singleValue, Exported.roundSingle(singles, singleValue), singles[0], first(singles), Vectors.Scale());
let rounded: float = 0;
console.log(rounded = 16777217, rounded += 1, ++rounded, rounded++);
console.log(Vectors.Precision(singleValue), Vectors.Precision(1.5), Vectors.Sum(1, 0.25), Vectors.Scale(16777217));
singles[0] = -0;
console.log(1 / singles[0]);
console.log(Vectors.Fraction = 16777217, Vectors.Fraction += 1, Vectors.Fraction);
const unsigned: Vector<uint> = Vectors.Unsigned();
const top: uint = Vectors.Maximum;
console.log(Exported.unsignedRemainder(unsigned), unsigned[0], first(unsigned), Exported.divideUnsigned(top, 2));
console.log(top > 0, top + 1, -top, top + (-1), top * 2, top / 2);
console.log(Vectors.Signedness(top), Vectors.Signedness(1 as byte), Vectors.HighBits()[0], HighBit.Set);
console.log(unsigned[0]++, unsigned[0], --unsigned[0]);
const units: Vector<char> = Vectors.Units();
const previous: char = Exported.codeUnit(units);
console.log(previous, units[0], Vectors.Code(), Vectors.Kind(previous), Vectors.Kind(1 as ushort), first(units));
units[0]++;
console.log(units[0], Exported.codeUnit(units, -1), units[0]);
const bytes: Vector<byte> = Vectors.Bytes();
const signed: Vector<sbyte> = Vectors.Signed();
const shorts: Vector<short> = Vectors.Shorts();
const words: Vector<ushort> = Vectors.Words();
console.log(bytes[0], signed[0], Exported.wrap(bytes, signed, shorts, words), bytes[0], signed[0], shorts[0], words[0]);

const numbers: Vector<int> = Vectors.Numbers();
const alias: Vector<int> = Exported.bump(numbers);
const fractions: Vector<number> = Vectors.Fractions();
const flags: Vector<boolean> = Vectors.Flags();
const labels: Vector<string> = Vectors.Labels();
const small: byte = 2;
const large: int = 3;
console.log(Vectors.Total(), Vectors.Total(255, 257), Vectors.SelectWidth(small, small),
    Vectors.SelectWidth(small, large), Vectors.SelectWidth(fractions));
console.log(Vectors.ReadAll(Vectors.Meters()[0], Vectors.Meters()[0]));
let index: int = 0;
alias[index++] += 3;
Exported.assign(fractions, flags, labels);
console.log(Vectors.Kind(numbers), Vectors.Kind(fractions), Vectors.Same(numbers, alias));
console.log(index, numbers[0], alias.length, fractions[0], flags[0], labels[0]);
const grid: Vector<Vector<int>> = Vectors.Grid();
const selected: Vector<int> = Exported.replaceRow(grid, numbers);
console.log(grid[0][0], selected[0], grid[1].length);
const matrix: RectangularArray<int, 2> = Vectors.Matrix();
matrix.Set(0, 2, 20);
console.log(matrix.GetLength(0), matrix.Get(0, 2), Exported.copyLast(matrix), Vectors.ReadMatrix(matrix));
const matrices: Vector<RectangularArray<int, 2>> = Vectors.Matrices();
const cells: RectangularArray<Vector<int>, 2> = Vectors.Cells();
const original: Vector<int> = Exported.exchange(matrices, cells);
console.log(matrices[0].Get(1, 2), cells.Get(0, 1)[0], original[1]);
console.log(Vectors.Rows(numbers, numbers), numbers[0]);

const xs: int[] = [1, 2];
const names: string[] = ["x", "y"];
const empty: int[] = [];
console.log(new Batch().Score(0, ...xs, xs[0] = 9, ...xs));
console.log(new Batch(...names).Names, new Batch().Score(1, ...empty), Batch.Last(...[1, 2, 3]));
console.log(Vectors.Total(...xs), Vectors.SelectWidth(small, ...xs), Vectors.Change(...xs), xs[0]);

const rows: Vector<Vector<Meter>> = Vectors.MeterRows();
const table: RectangularArray<Meter, 2> = Vectors.MeterGrid();
const picked: Vector<Meter> = Library.Choose(true, rows[0], Vectors.Meters());
const pickedRows: Vector<Vector<Meter>> = Library.Choose<Vector<Vector<Meter>>>(false, Vectors.MeterRows(), rows);
const pickedTable: RectangularArray<Meter, 2> = Library.Choose(true, table, Vectors.MeterGrid());
picked[0].Value = 42;
pickedTable.Get(0, 0).Value++;
console.log(pickedRows[0][0].Value, table.Get(0, 0).Value, Vectors.Same(identity(numbers), numbers));
console.log(first(numbers), first(picked).Value, first(bytes), replaceSecond("tag", numbers, large), numbers[1]);
const collected: Vector<byte> = Vectors.Collect<byte>(256, 257);
console.log(Vectors.TopLeft(table).Value, Vectors.FirstRow(rows)[0].Value, collected[1]);
const generated: DerivedMeter = Library.Make<DerivedMeter>();
generated.Value = 18;
console.log(Library.Restricted<int>(12), Library.Restricted<Access>(Access.Write), Library.Reference("ok"),
    Library.Reference(numbers)[0], Library.Measure(generated), Library.AsMeter(generated).Value,
    Library.Make<Item>().Rank);

const live: Vector<int> = Vectors.Collect<int>(1, 2);
let sum: int = 0;
for (const x of live) {
    sum += x;
    live[1] = 5;
}
console.log(sum, Vectors.Change(...live), live[0], new Batch().Score(0, ...live, live[0] = 9, ...live));
const text: Vector<string> = Vectors.Collect<string>("a", "b");
console.log(new Batch(...text).Names, Vectors.Total(...collected), Vectors.Change(...collected), collected[0]);
console.log(new Batch().Score(4, ...Vectors.Collect<int>()), Vectors.ReadAll(...Vectors.Meters()));

const start: Accumulator = new Accumulator();
start.Sum = 4;
const counters: Vector<Accumulator> = Vectors.Collect<Accumulator>(start);
let total: int = 0;
for (let item of counters) {
    item.Sum++;
    total += item.Sum;
}
console.log(total, counters[0].Sum);
