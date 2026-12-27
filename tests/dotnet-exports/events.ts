import type { byte, int } from "dotnet";
import { PairOfCallbacks, Formatter, Twice, Receiver, Report, ReportExtensions, Broadcast, Handler, Mapper, Signal } from "dotnet:Example";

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

/** @dotnet Config.Relay */
export class Relay {
    constructor(public readonly signal: Signal) {}
    /** @dotnet event */
    add_Changed(handler: Handler): void { this.signal.add_Changed(handler); }
    /** @dotnet event */
    remove_Changed(handler: Handler): void { this.signal.remove_Changed(handler); }
    /** @dotnet event */
    static add_Sent(handler: Handler): void { Broadcast.add_Changed(handler); }
    /** @dotnet event */
    static remove_Sent(handler: Handler): void { Broadcast.remove_Changed(handler); }
}

/** @dotnet Config.Accumulator */
export class Accumulator {
    public Total: int = 0;
    Add(value: int): void { this.Total += value; }
}

/** @dotnet Config.Signals */
export function bind(sink: Receiver): Handler {
    return new Handler(sink.Self().Add);
}

/** @dotnet Config.Signals */
export function map(sink: Receiver): Mapper<int, string> {
    return new Mapper<int, string>(sink.Format);
}

/** @dotnet Config.Signals */
export function triple(value: int): int { return value * 3; }

/** @dotnet Config.Signals */
export function multiplier(): Mapper<int, int> {
    return new Mapper<int, int>(triple);
}

/** @dotnet Config.Signals */
export function identity(): Mapper<int, int> {
    return new Mapper<int, int>(Signal.Identity<int>);
}

/** @dotnet Config.Signals */
export function inherited(): Mapper<int, int> {
    return new Mapper<int, int>(Twice.Pick);
}

/** @dotnet Config.Signals */
export function render(sink: Formatter<string>): Mapper<int, string> {
    return new Mapper<int, string>(sink.Render<int>);
}

/** @dotnet Config.Signals */
export function square(): Mapper<int, int> {
    return new Mapper<int, int>((value: int): int => value * value);
}

/** @dotnet Config.Signals */
export function echoByte(): Mapper<byte, byte> {
    return new Mapper<byte, byte>((value: byte): byte => value);
}

/** @dotnet Config.Signals */
export function broadcast(): Handler {
    return new Handler((value: int): void => { Broadcast.Fire(value + 1); });
}

/** @dotnet Config.Signals */
export function sum(start: number): Mapper<number, number> {
    let total: number = start;
    return new Mapper<number, number>((n: number): number => total += n);
}

/** @dotnet Config.Signals */
export function pair(start: int): PairOfCallbacks {
    let total: int = start;
    const first: Mapper<int, int> = new Mapper<int, int>((n: int): int => total += n);
    const second: Mapper<int, int> = new Mapper<int, int>((n: int): int => total -= n);
    total++;
    return new PairOfCallbacks(first, second);
}

/** @dotnet Config.Signals */
export function capture(receiver: Receiver): Handler {
    return new Handler((n: int): void => { receiver.Add(n); });
}

/** @dotnet Config.Signals */
export function listen(signal: Signal): int {
    const original: Accumulator = new Accumulator();
    let current: Accumulator = original;
    const handler: Handler = new Handler(current.Add);
    current = new Accumulator();
    signal.add_Changed(handler);
    signal.Fire(7);
    signal.remove_Changed(new Handler(original.Add));
    signal.Fire(10);
    return original.Total + current.Total;
}
