import type { int } from "dotnet";

/** @dotnet MyLib.ICounter */
export interface Counter extends Named {
    Value: int;
    Add(amount: int): int;
    Add(label: string): int;
    Self(): Counter;
    Echo<T>(item: T): T;
    Keep<T extends Named>(item: T): T;
}

/** @dotnet MyLib.Labels+INamed */
export interface Named {
    readonly Name: string;
}

/** @dotnet MyLib.Counters */
export function bump(target: Counter, value: int): int {
    target.Value = value;
    target.Value++;
    return target.Keep<Counter>(target.Self()).Add(target.Echo<int>(3));
}

/** @dotnet MyLib.Counters */
export function label(target: Counter): int {
    return target.Add(target.Name);
}

/** @dotnet MyLib.Counters */
export function asNamed(target: Counter): Named {
    return target;
}
