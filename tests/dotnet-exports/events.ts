import type { int } from "dotnet";
import { Report, ReportExtensions, Broadcast, Handler, Mapper, Signal } from "dotnet:Example";

/** @dotnet Config.Signals */
export function wire(signal: Signal, callback: Handler): Handler {
    signal.add_Changed(callback);
    signal.add_Changed(callback);
    signal.Fire(2);
    signal.remove_Changed(callback);
    signal.Fire(3);
    signal.remove_Changed(callback);
    signal.Fire(10);
    Broadcast.add_Changed(callback);
    Broadcast.Fire(6);
    Broadcast.remove_Changed(callback);
    callback.Invoke(8);
    return callback;
}

/** @dotnet Config.Signals */
export function convert(callback: Mapper<int, string>, value: int): string {
    return callback.Invoke(value);
}

/** @dotnet Config.ReportChild */
export class ReportChild extends Report {
    BaseValue(): int { return super.Read(); }
}

/** @dotnet Config.Signals */
export function read(callback: Handler): int {
    const report: Report = new Report();
    const child: ReportChild = new ReportChild();
    return report.Read() + report.Read(callback) + child.BaseValue() + Report.Default();
}
