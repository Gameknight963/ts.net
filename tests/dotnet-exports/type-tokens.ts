import { attribute, target, typeOf, type int, type byte, type Vector } from "dotnet";
import { SerializableAttribute } from "dotnet:System";
import { JsonConstructorAttribute, JsonPropertyNameAttribute } from "dotnet:System.Text.Json.Serialization";
import { Type, ValueTuple_2 as Pair } from "dotnet:System";

/** @dotnet Jobs.Tokens */
export function token<T>(): Type {
    return typeOf<T>();
}

/** @dotnet Jobs.Tokens */
export function small(): Type {
    return typeOf<byte>();
}

/** @dotnet Jobs.Tokens */
export function vector(): Type {
    return typeOf<Vector<string>>();
}

/** @dotnet Jobs.Tokens */
export function pair(): Type {
    return typeOf<Pair<int, string>>();
}

/** @dotnet Jobs.Lookup */
export class Lookup<T> {
    inspect<U>(): Type {
        return typeOf<Pair<T, U>>();
    }
}

@SerializableAttribute()
export class Player {
    @JsonPropertyNameAttribute("username")
    name: string = "user";
    @JsonPropertyNameAttribute("display")
    get DisplayName(): string { return this.name; }
}
attribute(target.constructor(Player), JsonConstructorAttribute());

/** @dotnet Jobs.Tokens */
export function local(): Type {
    return typeOf<Lookup<int>>();
}

/** @dotnet Jobs.Tokens */
export function reflect(value: Type): string {
    return value.GetMethod("inspect")!.Name;
}

/** @dotnet Jobs.Tokens */
export function array(): Type {
    return typeOf<Vector<number>>();
}

/** @dotnet Jobs.Tokens */
export function method(): string {
    return reflect(local());
}

/** @dotnet Jobs.Tokens */
export function field(): Type {
    return pair().GetField("Item1")!.FieldType;
}

/** @dotnet Jobs.Tokens */
export function element(): Type {
    return typeOf<Vector<int>>().GetElementType()!;
}
