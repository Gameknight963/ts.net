/// <reference lib="esnext.disposable" />
declare module "dotnet" {
    const attributeBrand: unique symbol;
    export interface ClrAttribute {
        readonly [attributeBrand]: never;
        (value: unknown, context: unknown): void;
    }
    export function attribute(declaration: unknown, annotation: ClrAttribute): void;
    interface MemberTarget { readonly [attributeBrand]: "member"; }
    export const target: {
        member<T>(name: keyof T): MemberTarget;
        readonly entryPoint: unique symbol;
        readonly assembly: unique symbol;
        readonly module: unique symbol;
        readonly constructor: (type: abstract new (...args: never[]) => unknown) => unknown;
        parameter(method: Function | MemberTarget, name: string): unknown;
        returnValue(method: Function | MemberTarget): unknown;
    };

    const tupleNames: unique symbol;
    interface TupleNames<Names extends readonly (string | null)[]> {
        readonly [tupleNames]?: never;
    }
    export type NamedTuple<T, Names extends readonly (string | null)[]> = T & TupleNames<Names>;

    // Separate optional keys keep the aliases assignable to one another and
    // to ordinary numbers while preserving annotations for overload selection.
    interface Keys {
        readonly int: unique symbol;
        readonly double: unique symbol;
        readonly byte: unique symbol;
        readonly sbyte: unique symbol;
        readonly short: unique symbol;
        readonly ushort: unique symbol;
        readonly char: unique symbol;
        readonly float: unique symbol;
        readonly uint: unique symbol;
    }
    type Numeric<K extends keyof Keys> = number & { readonly [P in Keys[K]]?: true };
    export type int = Numeric<"int">;
    export type double = Numeric<"double">;
    export type byte = Numeric<"byte">;
    export type sbyte = Numeric<"sbyte">;
    export type short = Numeric<"short">;
    export type ushort = Numeric<"ushort">;
    /** One UTF-16 code unit. */
    export type char = Numeric<"char">;
    export type float = Numeric<"float">;
    export type uint = Numeric<"uint">;

    const longKind: unique symbol;
    const ulongKind: unique symbol;
    const nintKind: unique symbol;
    const nuintKind: unique symbol;
    export type long = bigint & { readonly [longKind]?: true };
    export type ulong = bigint & { readonly [ulongKind]?: true };
    export type nint = bigint & { readonly [nintKind]?: true };
    export type nuint = bigint & { readonly [nuintKind]?: true };

    const pointerKind: unique symbol;
    export interface Ptr<T, K extends ElementKind<T> = ElementKind<T>> {
        readonly [pointerKind]: K;
        value: T;
        [index: number]: T;
        add(offset: int): Ptr<T, K>;
        sub(offset: int): Ptr<T, K>;
    }

    const refKind: unique symbol;
    export interface Ref<T, K extends ElementKind<T> = ElementKind<T>> {
        readonly [refKind]?: K;
        value: T;
    }

    export interface In<T, K extends ElementKind<T> = ElementKind<T>> {
        readonly [refKind]?: K;
        readonly value: T;
    }
    export interface Out<T, K extends ElementKind<T> = ElementKind<T>> extends Ref<T, K> {}

    const vectorKind: unique symbol;
    type ElementKind<T> =
        typeof nintKind extends keyof T ? "nint" : typeof nuintKind extends keyof T ? "nuint" :
        typeof longKind extends keyof T ? "long" : typeof ulongKind extends keyof T ? "ulong" :
        Keys["byte"] extends keyof T ? "byte" : Keys["sbyte"] extends keyof T ? "sbyte" :
        Keys["short"] extends keyof T ? "short" : Keys["ushort"] extends keyof T ? "ushort" :
        Keys["char"] extends keyof T ? "char" : Keys["float"] extends keyof T ? "float" :
        Keys["uint"] extends keyof T ? "uint" : Keys["int"] extends keyof T ? "int" : Keys["double"] extends keyof T ? "double" :
        T extends number ? {} extends Record<T, unknown> ? "double" : ["enum", T] : T;
    export interface Vector<T, K extends ElementKind<T> = ElementKind<T>> {
        readonly [vectorKind]: K;
        [Symbol.iterator](): IterableIterator<T>;
        readonly length: int;
        [index: number]: T;
    }
    type Indices<Rank extends number, I extends int[] = []> =
        I["length"] extends Rank ? I : I["length"] extends 32 ? never : Indices<Rank, [...I, int]>;
    export interface RectangularArray<T, Rank extends number, K extends ElementKind<T> = ElementKind<T>> {
        readonly [vectorKind]: [K, Rank];
        Get(...indices: Indices<Rank>): T;
        Set(...arguments_: [...Indices<Rank>, T]): void;
        GetLength(dimension: int): int;
    }

    const signature: unique symbol;
    export type Overload<K extends keyof Keys, Excluded extends keyof Keys> =
        number & { readonly [signature]?: K } & { readonly [P in Keys[Excluded]]?: never };
}
