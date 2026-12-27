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
