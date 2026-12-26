import { Shape, IMeasurement, IValue } from "dotnet:Contracts";
import { Square, Unit, DerivedMeter } from "dotnet:Example";
import type { int } from "dotnet";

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
