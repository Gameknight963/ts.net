import { Shape, IMeasurement, IValue } from "dotnet:Contracts";
import { Square, Unit, DerivedMeter } from "dotnet:Example";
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
