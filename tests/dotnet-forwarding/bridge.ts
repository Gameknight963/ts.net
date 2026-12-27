import { Packet } from "dotnet:Moving";
import { Make, Tag, Wrap } from "dotnet:Moving.Api";

/** @dotnet Bridge.Transfer */
export function roundtrip(packet: Packet): Packet {
    return Wrap(packet).Item;
}

const value: Packet = Make(41);
console.log(roundtrip(value).Value, Tag(value).Code);
