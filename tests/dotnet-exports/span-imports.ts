import { type int, type byte, type Vector } from "dotnet";
import { Span, ReadOnlySpan } from "dotnet:System";
import { MixedApi, Vectors } from "dotnet:Example";
import { Windows } from "dotnet:Config";

const values: Vector<int> = Vectors.Numbers();
const tail: Span<int> = Windows.bump(new Span<int>(values));
tail[1].value = 8;
console.log(values[1], values[2], Windows.sum(new ReadOnlySpan<int>(values)));
const bytes: Vector<byte> = Vectors.Bytes();
MixedApi.Write(new Span<byte>(bytes));
console.log(bytes[0], new MixedApi().Items().Length);
