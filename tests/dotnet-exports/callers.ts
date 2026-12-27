import { Callers, Library } from "dotnet:Example";
import type { int } from "dotnet";

function inspect(value: int): string {
    return (/* skip the comment
    */ Callers.Describe(value + 2));
}

console.log(inspect(5));
console.log(Callers.Describe());
console.log(Callers.Describe(8, "custom", "member", "other.ts", 99));
console.log(("hi" + "there").DescribeText());
console.log(Library.Caller(), Library.Caller(123));
