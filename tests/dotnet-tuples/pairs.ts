import { ValueTuple_2 as Pair, ValueTuple_8 as Long } from "dotnet:System";
import type { int, NamedTuple } from "dotnet";

type Result = NamedTuple<Pair<int, string>, ["code", "label"]>;

/** @dotnet Jobs.Pairs */
export function create(code: int, label: string): Result {
    return new Pair<int, string>(code, label);
}

/** @dotnet Jobs.Pairs */
export function shifted(pair: Result): NamedTuple<Pair<int, string>, ["number", "description"]> {
    pair.Item1++;
    return pair;
}

type Nested = NamedTuple<Pair<int, Pair<int, string>>, ["id", "data", "code", null]>;

/** @dotnet Jobs.Pairs */
export function nest(id: int, value: Result): Nested {
    return new Pair<int, Pair<int, string>>(id, value);
}

type Row = Long<int, int, int, int, int, int, int, Pair<int, Pair<int, string>>>;

/** @dotnet Jobs.Pairs */
export function row(value: Row): NamedTuple<Row, ["a", "b", "c", "d", "e", "f", "g", "h", "last", "id", "name"]> {
    return value;
}

/** @dotnet Jobs.IResult */
export interface IResult {
    Current: Result;
    Echo(value: Result): Result;
}

/** @dotnet Jobs.ResultBox */
export class ResultBox implements IResult {
    Other: NamedTuple<Pair<int, string>, ["index", "text"]>;
    constructor(public Current: Result) { this.Other = Current; }
    Echo(value: Result): Result { return value; }
    set Update(value: Result) { this.Current = value; }
}

/** @dotnet Jobs.DerivedBox */
export class DerivedBox extends ResultBox {}

/** @dotnet Jobs.Converter */
export class Converter {
    Rename(input: Result): NamedTuple<Pair<int, string>, [null, "text"]> {
        return input;
    }
}

const item: Pair<int, string> = create(41, "answer");
const result: Pair<int, string> = shifted(item);
console.log(item.Item1, result.Item1, result.Item2, nest(5, item).Item2.Item1);
