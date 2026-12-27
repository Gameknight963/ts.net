import type { int } from "dotnet";
import { ICounts, Signals } from "dotnet:Example";
import * as Example from "dotnet:Example";

/** @dotnet Sync.Counter */
export class Counter implements ICounts {
    Read(): int { return 5; }
}

/** @dotnet Sync.Operations */
export function update(counter: ICounts): int {
    ICounts.Count = ICounts.Start;
    Example.ICounts.Delta = counter.Read();
    ICounts.Add(ICounts.Delta);
    return Example.ICounts.Count < ICounts.Limit ? ICounts.Count : -1;
}

/** @dotnet Sync.Operations */
export function change(signal: Signals): int {
    signal.Value++;
    signal.Normal += 2;
    Signals.Done = true;
    return Signals.Done ? signal.Value : -1;
}

const sample: Signals = new Signals();
sample.Value = 40;
console.log(change(sample), sample.Snapshot());
