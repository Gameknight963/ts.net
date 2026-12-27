import { Packet as First, Extras as Left } from "dotnet:@first.Moving";
import { Packet as Second, Extras as Right } from "dotnet:@second.Moving";
import { Make } from "dotnet:@old.Moving.Api";

/** @dotnet Aliases.Api */
export function copy(packet: First): Second {
    return new Second(Left.Code(packet));
}

const input: First = Make(42);
const output: Second = copy(input);
console.log(input.Code(), output.Code(), Right.Code(output));
