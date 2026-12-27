import type { int, Vector } from "dotnet";
import { Vectors } from "dotnet:Example";
import { Vectors as Exported } from "dotnet:Config";

const numbers: Vector<int> = Vectors.Numbers();
const alias: Vector<int> = Exported.bump(numbers);
const fractions: Vector<number> = Vectors.Fractions();
const flags: Vector<boolean> = Vectors.Flags();
const labels: Vector<string> = Vectors.Labels();
let index: int = 0;
alias[index++] += 3;
Exported.assign(fractions, flags, labels);
console.log(Vectors.Kind(numbers), Vectors.Kind(fractions), Vectors.Same(numbers, alias));
console.log(index, numbers[0], alias.length, fractions[0], flags[0], labels[0]);
