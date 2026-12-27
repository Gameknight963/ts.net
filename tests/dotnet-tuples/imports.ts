import { Bridge } from "dotnet:Example";
import { create, shifted, nest } from "dotnet:Jobs.Pairs";
import { ValueTuple_2 as Pair } from "dotnet:System";
import type { int, NamedTuple } from "dotnet";

const original: Pair<int, string> = create(3, "three");
const adjusted: NamedTuple<Pair<int, string>, ["balance", "note"]> = Bridge.Adjust(original);
const nested: Pair<int, Pair<int, string>> = nest(7, shifted(adjusted));
console.log(original.Item1, adjusted.Item1, adjusted.Item2, nested.Item1, nested.Item2.Item1, Bridge.Row().Rest.Item2.Item2);
