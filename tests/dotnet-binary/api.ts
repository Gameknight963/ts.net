import type { int } from "dotnet";
import { Read } from "dotnet:Versions.Values";

/** @dotnet Updates.Api */
export function increment(value: int): int {
    return Read(value);
}
