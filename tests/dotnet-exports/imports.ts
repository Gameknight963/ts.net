import type { int } from "dotnet";
import { add as sum } from "dotnet:Lib.Math";
import { cube } from "dotnet:MyLib.Calc+Arithmetic+More";
import { identity, pick, second } from "dotnet:MyLib.Generic";
import { Choose, Describe, Print } from "dotnet:Example.Library";

/** @dotnet Sample.Methods */
export function forward<T>(value: T): T { return identity(value); }

const result: int = sum(39, 3);
console.log(result);
console.log(cube(3));
console.log(forward(1.5));
console.log(identity<int>(2147483647) + 1);
console.log(pick(false, "left", "right"));
console.log(second(1, true));
Print(Describe(Choose(true, "one", "two")));
Print(Describe(result));
