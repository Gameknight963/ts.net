import type { int } from "dotnet";
import { Signals } from "dotnet:Example";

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
