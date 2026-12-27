import { box, cast, type byte, type int, type float, type Vector } from "dotnet";
import { List } from "dotnet:System.Collections.Generic";
import { Object as ClrObject, DayOfWeek } from "dotnet:System";

/** @dotnet Jobs.Objects */
export function fallback(value: ClrObject | null, other: ClrObject): ClrObject {
    if (value === null) return other;
    return value;
}

/** @dotnet Jobs.Objects */
export function maybe(value: ClrObject, keep: boolean): ClrObject | null {
    return keep ? value : null;
}

type Maybe = ClrObject | null;

/** @dotnet Jobs.Optional */
export class Optional {
    Pick(value: Maybe, other: Maybe): Maybe {
        if (value === null) return other;
        return value;
    }
}

/** @dotnet Jobs.Objects */
export function echo(value: ClrObject): ClrObject { return value; }

/** @dotnet Jobs.Objects */
export function wrap<T>(value: T): ClrObject { return box<T>(value); }

/** @dotnet Jobs.Objects */
export function unwrap<T>(value: ClrObject): T { return cast<T>(value); }

/** @dotnet Jobs.Objects */
export function pack(items: Vector<ClrObject>): Vector<ClrObject> {
    items[0] = box<byte>(12);
    items[1] = box<float>(2.5);
    items[2] = box<DayOfWeek>(DayOfWeek.Friday);
    items[3] = box<string>("ok");
    items[4] = box<Vector<ClrObject>>(items);
    return cast<Vector<ClrObject>>(items[4]);
}

/** @dotnet Jobs.Objects */
export function collect(items: List<ClrObject>, value: ClrObject): boolean {
    items.Add(value);
    items.Add(box<int>(42));
    return ClrObject.ReferenceEquals(items[0], value) && cast<int>(items[1]) === 42;
}

/** @dotnet Jobs.Objects */
export function readInt(value: ClrObject): int {
    return cast<int>(value);
}

/** @dotnet Jobs.Objects */
export function readString(value: ClrObject): string {
    return cast<string>(value);
}
