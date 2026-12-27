import type { int, Vector } from "dotnet";

/** @dotnet MyLib.class */
export class Keyword {
    constructor(public readonly Value: int) {}
}

/** @dotnet MyLib.Distance */
export class Distance {
    constructor(public readonly Value: int) {}
    /** @dotnet operator */
    static op_Addition(left: Distance, right: Distance): Distance {
        return new Distance(left.Value + right.Value);
    }
    /** @dotnet operator */
    static op_CheckedAddition(left: Distance, right: Distance): Distance {
        const result: int = left.Value + right.Value;
        return new Distance(result < left.Value ? left.Value : result);
    }
    /** @dotnet operator */
    static op_UnaryNegation(value: Distance): Distance { return new Distance(-value.Value); }
    /** @dotnet operator */
    static op_Implicit(value: int): Distance { return new Distance(value); }
    /** @dotnet operator op_Explicit */
    static asInt(value: Distance): int { return value.Value; }
    /** @dotnet operator op_Explicit */
    static asDouble(value: Distance): number { return value.Value + 0.5; }
    /** @dotnet operator */
    static op_LessThan(a: Distance, b: Distance): boolean { return a.Value < b.Value; }
    /** @dotnet operator */
    static op_GreaterThan(a: Distance, b: Distance): boolean { return a.Value > b.Value; }
    static op_Modulus(a: Distance, b: Distance): int { return a.Value % b.Value; }
}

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

/** @dotnet MyLib.IChooser */
export interface Chooser<T> {
    Pick<U>(first: U, second: U): U;
    Keep<A, B extends Reading & TicketInfo>(value: T, left: A, right: B): B;
}

/** @dotnet MyLib.Choice */
export class Choice implements Chooser<int> {
    constructor(public UseFirst: boolean) {}
    Pick<T>(first: T, second: T): T { return this.UseFirst ? first : second; }
    Keep<X, Y extends TicketInfo & Reading>(value: int, left: X, right: Y): Y { return right; }
    static Read<T extends Reading>(gauge: T): int { return gauge.Value; }
}

/** @dotnet MyLib.Totals */
export function choose(key: Choice, gauge: Gauge): int {
    return key.Pick<int>(Choice.Read(gauge), 13);
}

/** @dotnet MyLib.ISlot */
export interface Slot<T> { Value: T; Replace(item: T): T; }

/** @dotnet MyLib.Cell */
export class Cell<T> implements Slot<T> {
    constructor(public Value: T) {}
    Replace(item: T): T {
        const previous: T = this.Value;
        this.Value = item;
        return previous;
    }
    Project<U>(item: T, result: U): U {
        this.Value = item;
        return result;
    }
    Copy(): Cell<T> { return new Cell<T>(this.Value); }
}

/** @dotnet MyLib.Totals */
export function cell(value: int): Cell<int> { return new Cell<int>(value); }

/** @dotnet MyLib.Totals */
export function projectCell(target: Cell<int>, value: int): string {
    return target.Project<string>(value, "cell");
}

/** @dotnet MyLib.Cells */
export class Cells<T> {
    constructor(public Items: Vector<T>) {}
    Replace(item: T): T {
        const previous: T = this.Items[0];
        this.Items[0] = item;
        return previous;
    }
}

/** @dotnet MyLib.Measured */
export class Measured<T extends Reading> {
    constructor(public Item: T) {}
    Visits: int = 0;
    Get(): T { return this.Item; }
    Visit(): Measured<T> { this.Visits++; return this; }
    Update(): void { this.Visit().Item.Value++; }
    Set(value: int): int {
        this.Item.Value = value;
        return this.Item.Value;
    }
    Both<U extends Reading>(other: U): int {
        this.Item.Value += 2;
        other.Value += 3;
        return this.Item.Value + other.Value;
    }
    Swap(next: T): int {
        this.Item = next;
        return 12;
    }
    ReplaceDuringWrite(next: T): void {
        this.Item.Value = this.Swap(next);
    }
}

/** @dotnet MyLib.Frozen */
export class Frozen<T extends Reading> {
    constructor(public readonly Item: T) {}
    Set(value: int): int {
        this.Item.Value = value;
        return this.Item.Value;
    }
}

/** @dotnet MyLib.Wallet */
export class Wallet {
    private static opened: int = Wallet.Start();
    private static Start(): int { return Registry.Initial - 8; }
    private constructor(private balance: int) {}
    static Open(initial: int): Wallet {
        Wallet.opened++;
        return new Wallet(initial);
    }
    static get Opened(): int { return Wallet.opened; }
    private Increase(amount: int): void { this["balance"] += amount; }
    protected Read(): int { return this.balance; }
    get Value(): int { return this.Read(); }
    private set Value(value: int) { this.balance = value; }
    Add(amount: int): int { this.Increase(amount); return this.Value; }
    Reset(): void { this.Value = 0; }
}

/** @dotnet MyLib.Basis */
export class Basis {
    constructor(protected start: int) {}
    Value(): int { return this.start; }
    get Score(): int { return this.Value(); }
}

/** @dotnet MyLib.Derived */
export class Derived extends Basis {
    readonly Twice: int = this.start * 2;
    constructor(input: int) { super(input + 1); }
    override Value(): int { return super.Value() + this.Twice; }
    override get Score(): int { return super.Score + 2; }
    Compare(): int { return this.Value() - super.Value(); }
}

/** @dotnet MyLib.Totals */
export function derived(input: int): Basis { return new Derived(input); }

/** @dotnet MyLib.Raw */
export class Raw {
    constructor(public Count: int, public readonly Name: string) {}
}

/** @dotnet MyLib.Middle */
export class Middle extends Raw {
    More: int = this.Count + 1;
}

/** @dotnet MyLib.Leaf */
export class Leaf extends Middle {
    Last: int = this.More + 1;
}

/** @dotnet MyLib.Restricted */
export class Restricted {
    protected constructor(public Code: int) {}
}

/** @dotnet MyLib.RestrictedChild */
export class RestrictedChild extends Restricted {}

/** @dotnet MyLib.PublicChild */
export class PublicChild extends RestrictedChild {
    constructor(code: int) { super(code); }
}

/** @dotnet MyLib.Totals */
export function leaf(): Leaf {
    let count: int = 0;
    const result: Leaf = new Leaf(++count, "test");
    result.Count = count;
    return result;
}
