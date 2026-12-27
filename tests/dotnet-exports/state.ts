import { Initialization } from "dotnet:Example";
import { start } from "./state-base";

let total: number = start + Initialization.tick();
add(1);

/** @dotnet State.Counter */
export function add(value: number): number {
    total += value;
    return total;
}

function current(): number { return total; }

/** @dotnet State.View */
export function read(): number { return current(); }
