import { Shape, IMeasurement, IValue, ICaption } from "dotnet:Contracts";
import { Square, Unit, DerivedMeter, Reader, NamedPolicy, ScaledPolicy } from "dotnet:Example";
import type { int } from "dotnet";
import { GlobalContainer } from "dotnet:";
import { Box as GlobalBox } from "dotnet:GlobalContainer";
import { Box, SpecialBox, Create } from "dotnet:Example.Library";
import { Library } from "dotnet:Example";

function area(value: Shape): int { return value.Area(); }
function create(): Shape { return new Square(4); }

const square: Square = new Square(3);
const base: Shape = square;
base.Scale = 5;
console.log(square.Scaled());
console.log(area(square));
console.log(create().Area());
console.log(area(new Unit()));
console.log(square.Area(2));
const meter: DerivedMeter = new DerivedMeter();
const measurement: IMeasurement = meter;
const value: IValue = measurement;
value.Value = 20;
console.log(meter.Read());
console.log(measurement.Read());
console.log(measurement.Double());
console.log(meter.Value);
const container: GlobalContainer = new GlobalContainer();
const globalBox: GlobalBox = new GlobalContainer.Box(23);
console.log(container.Read(globalBox));
const special: Box = new SpecialBox(24);
console.log(special.Value);
console.log(Create(25).Value);
console.log(new Library.Box(26).Value);

function replace(original: Shape, useUnit: boolean): Shape {
    let selected: Shape = original;
    if (useUnit) selected = new Unit();
    original = new Square(6);
    selected.Scale = original.Area();
    return selected;
}
const first: Square = new Square(2);
console.log(replace(first, true) !== first);
console.log(first.Scale);
console.log(replace(first, false) === first);
console.log(first.Scale);
let current: Shape = first;
for (let i: number = 0; i < 3; i++) current = new Square(i + 1);
console.log(current.Area());
console.log(Library.Choose<Shape>(true, current, first) == current);
console.log(current != null);
if (current) console.log(current.Scaled());

let shared: Shape = new Square(3);
function readShared(): Shape { return shared; }
function replaceShared(): void { shared = new Square(4); }
const before: Shape = readShared();
replaceShared();
console.log(before.Area());
console.log(shared.Area());
console.log(readShared() === shared);
const reader: Reader = new Reader();
const caption: ICaption = reader;
const amount: int = reader.Read();
const text: string = caption.Read();
console.log(amount);
console.log(text);
const policy: NamedPolicy = new NamedPolicy();
console.log(policy.Mode);
console.log(policy.Count);
console.log(ScaledPolicy.Scale("a"));
console.log(ScaledPolicy.Scale(21));
