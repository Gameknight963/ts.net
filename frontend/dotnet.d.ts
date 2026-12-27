declare module "dotnet" {
    // Separate optional keys keep the aliases assignable to one another and
    // to ordinary numbers while preserving annotations for overload selection.
    interface Keys {
        readonly int: unique symbol;
        readonly double: unique symbol;
        readonly byte: unique symbol;
        readonly sbyte: unique symbol;
        readonly short: unique symbol;
        readonly ushort: unique symbol;
    }
    type Numeric<K extends keyof Keys> = number & { readonly [P in Keys[K]]?: true };
    export type int = Numeric<"int">;
    export type double = Numeric<"double">;
    export type byte = Numeric<"byte">;
    export type sbyte = Numeric<"sbyte">;
    export type short = Numeric<"short">;
    export type ushort = Numeric<"ushort">;

    const vectorKind: unique symbol;
    type ElementKind<T> = Keys["int"] extends keyof T ? "int" : T extends number ? "double" : T;
    export interface Vector<T, K extends ElementKind<T> = ElementKind<T>> {
        readonly [vectorKind]: K;
        readonly length: int;
        [index: number]: T;
    }

    const signature: unique symbol;
    export type Overload<K extends keyof Keys, Excluded extends keyof Keys> =
        number & { readonly [signature]?: K } & { readonly [P in Keys[Excluded]]?: never };
}
