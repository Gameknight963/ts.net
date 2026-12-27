import { Initialization } from "dotnet:Example";
import { viaOtherModule } from "./state-cycle-reader";

/** @dotnet Cycle.Partial */
export class Partial {
    static Value: number = 12;
}

const first: number = Initialization.tick();
const value: number = viaOtherModule() + first;

/** @dotnet Cycle.View */
export function read(): number { return value; }
