import { Side as rightSide } from "dotnet:Example.Alternative";
import type { Pair } from "dotnet:Example";

export function right(pair: Pair): string {
    return pair.Side();
}
