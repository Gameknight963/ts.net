import { Failure, Lease, Ticket } from "dotnet:Example";
import type { int } from "dotnet";

using startup: Lease = Lease.Open(7);

/** @dotnet Resources.Api */
export function acquire(first: Lease, code: int): int {
    using a: Lease = first, b: Lease = Lease.Open(code);
    if (code === 8) throw new Failure("body");
    return b.Value;
}

/** @dotnet Resources.Api */
export function ticket(value: Ticket): void {
    using resource: Ticket = value;
}

/** @dotnet Resources.Api */
export function close(resource: Lease): void {
    resource[Symbol.dispose]();
}
