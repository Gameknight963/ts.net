import { Initialization } from "dotnet:Example";
import { viaOtherModule } from "./state-cycle-reader";

const first: number = Initialization.tick();
const value: number = viaOtherModule() + first;

/** @dotnet Cycle.View */
export function read(): number { return value; }
