import type { int } from "dotnet";

/** @dotnet MyLib.IAdder */
export interface Adder {
    Offset: int;
    Add(amount: int): int;
}

/** @dotnet MyLib.Total */
export class Total implements Adder {
    Value: int;
    Offset: int;
    constructor(start: int) {
        this.Value = start;
        this.Offset = 0;
    }
    Add(amount: int): int {
        this.Value += amount + this.Offset;
        return this.Value;
    }
    Twice(amount: int): int {
        return this.Add(amount * 2);
    }
}

/** @dotnet MyLib.Totals */
export function create(start: int): Total { return new Total(start); }

/** @dotnet MyLib.Totals */
export function change(total: Adder, amount: int): int { return total.Add(amount); }

/** @dotnet MyLib.Defaults */
export class Defaults {
    Level: int = 5;
    readonly Twice: int = this.Level * 2;
}

const X: int = 2;

/** @dotnet MyLib.Position */
export class Position {
    Step: int = X;
    readonly Initial: int;
    constructor(public X: int, public readonly Name: string) {
        this.Initial = X;
        this.X += this.Step;
    }
}

/** @dotnet MyLib.Totals */
export function position(name: string): Position {
    return new Position(new Defaults().Twice, name);
}

/** @dotnet MyLib.ITicket */
export interface TicketInfo { readonly Id: int; }

let serial: int = 0;

/** @dotnet MyLib.Ticket */
export class Ticket implements TicketInfo {
    readonly Id: int = ++serial;
    readonly Next: int = this.Id + 1;
}

/** @dotnet MyLib.IReading */
export interface Reading {
    Value: int;
    readonly Changes: int;
}

/** @dotnet MyLib.Gauge */
export class Gauge implements Reading {
    Raw: int = 1;
    Writes: int = 0;
    set Value(value: int) { this.Raw = value; this.Writes++; }
    get Value(): int { return this.Raw * 2; }
    get Changes(): int { return this.Writes; }
    set Reset(value: int) { this.Raw = value; }
}

function select(gauge: Gauge): Gauge { gauge.Writes++; return gauge; }

/** @dotnet MyLib.Totals */
export function adjustGauge(gauge: Gauge): int {
    select(gauge).Value += 3;
    return gauge.Value;
}

let current: int = 7;

/** @dotnet MyLib.Sequence */
export class Sequence {
    constructor(public Value: int) {}
    static get Current(): int { return current; }
    static set Current(value: int) { current = value; }
    static Create(): Sequence { return new Sequence(Sequence.Current++); }
    Next(): Sequence { return Sequence.Create(); }
}

/** @dotnet MyLib.Totals */
export function resetSequence(value: int): Sequence {
    Sequence.Current = value;
    return Sequence.Create();
}

let seed: int = 5;

/** @dotnet MyLib.Registry */
export class Registry {
    static Count: int = seed++;
    static readonly Initial: int = Registry.Count + 3;
    static Advance(): int { return ++Registry.Count; }
    readonly Snapshot: int = Registry.Count;
}

seed = 30;
