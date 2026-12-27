import "./tasks";
import "./type-tokens";
import "./objects";
import "./sequences";
import { Abs } from "dotnet:System.Math";
import { TrimStart } from "dotnet:System.MemoryExtensions";
import { ArgumentException, Action_1 as Action, Func_2 as Func, Memory, Int64, UInt64, Console, Decimal, Half, Nullable_1 as Nullable } from "dotnet:System";
import type { long, ulong, nint, Ref, int, uint } from "dotnet";
import { TryParse } from "dotnet:System.Int32";
import { TryParse as parseUnsigned } from "dotnet:System.UInt32";
import { Increment, Exchange } from "dotnet:System.Threading.Interlocked";
import { Dictionary, ICollection, IEnumerable as Sequence, IEnumerator as Cursor, IList, List } from "dotnet:System.Collections.Generic";
import { IDisposable, String as Text, StringComparison } from "dotnet:System";
import { IEnumerable, IEnumerator } from "dotnet:System.Collections";
import { StringCollection, StringEnumerator } from "dotnet:System.Collections.Specialized";
import { MemoryStream } from "dotnet:System.IO";

/** @dotnet Config.Scalars */
export function doubleValue(value: int): int { return value * 2; }

/** @dotnet Config.Scalars */
export function absolute(): Func<int, int> {
    return new Func<int, int>(Abs);
}

/** @dotnet Config.Scalars */
export function doubling(): Func<int, int> {
    return new Func<int, int>(doubleValue);
}

/** @dotnet Config.Scalars */
export function format(value: int, render: Func<int, string>, report: Action<string>): string {
    const text: string = render.Invoke(value);
    report.Invoke(text);
    return text;
}

/** @dotnet Config.Scalars */
export function numbers(value: int): List<int> {
    const items: List<int> = new List<int>();
    items.Add(value);
    items[0]++;
    return items;
}

/** @dotnet Config.Scalars */
export function maybe(value: int, present: boolean): Nullable<int> {
    if (present) return new Nullable<int>(value);
    return new Nullable<int>();
}

/** @dotnet Config.Scalars */
export function fallback(value: Nullable<int>): int {
    return value.GetValueOrDefault(27);
}

const absent: Nullable<int> = maybe(4, false);
const zero: Nullable<int> = maybe(0, true);
console.log(absent.HasValue, fallback(absent), zero.HasValue, zero.Value, fallback(zero));
const list: IList<int> = numbers(4);
const collection: ICollection<int> = list;
collection.Add(9);
console.log(collection.Count, list[0], list[1], collection.Contains(9));
const memory: Memory<int> = new Memory<int>(numbers(4).ToArray());
const letters: List<string> = new List<string>();
letters.Add("a");
letters.Add("b");
const text: Memory<string> = new Memory<string>(letters.ToArray());
console.log(TrimStart<int>(memory, 5).Length, TrimStart<string>(text, "a").ToArray()[0]);
const lookup: Dictionary<string, int> = new Dictionary<string, int>();
lookup.Add("key", numbers(6).ToArray()[0]);
const result: Ref<int> = { value: -1 };
console.log(lookup.TryGetValue("key", result), result.value, lookup.TryGetValue("none", result), result.value);

const names: StringCollection = new StringCollection();
names.Add("one");
names.Add("two");
names[1] = "three";
console.log(Text.Join("/", names[0], names[1]));
console.log(Text.Compare(names[0], "ONE", StringComparison.OrdinalIgnoreCase));

const source: IEnumerable = names;
const specialized: StringEnumerator = names.GetEnumerator();
const general: IEnumerator = source.GetEnumerator();
console.log(specialized.MoveNext());
console.log(specialized.Current);
console.log(general.MoveNext());

const stream: MemoryStream = new MemoryStream();
const resources: List<MemoryStream> = new List<MemoryStream>();
resources.Add(stream);
const sequence: Sequence<IDisposable> = resources;
const cursor: Cursor<IDisposable> = sequence.GetEnumerator();
console.log(cursor.MoveNext());
const resource: IDisposable = cursor.Current;
cursor.Dispose();
resource.Dispose();
console.log(stream.CanRead);

const parsed: Ref<int> = { value: 0 };
const bits: Ref<uint> = { value: 0 };
console.log(TryParse("41", parsed), Increment(parsed), parsed.value);
console.log(TryParse("invalid", parsed), parsed.value);
console.log(parseUnsigned("4294967295", bits), bits.value, Increment(bits), bits.value);
console.log(Exchange(parsed, 10), parsed.value);

const count: Ref<long> = { value: 0n };
console.log(Int64.TryParse("-9007199254740993", count), count.value === -9007199254740993n);
const wideBits: Ref<ulong> = { value: 0n };
console.log(UInt64.TryParse("18446744073709551615", wideBits), wideBits.value === UInt64.MaxValue);
Console.WriteLine(count.value);
Console.WriteLine(wideBits.value);

const address: Ref<nint> = { value: -5n };
const replacement: nint = 9007199254740993n;
console.log(Exchange(address, replacement) === -5n, address.value === replacement);

/** @dotnet Config.Scalars */
export function plusOne(price: Decimal): Decimal {
    return Decimal.op_Addition(price, 1 as int);
}

/** @dotnet Config.Scalars */
export function positive(value: Half): Half {
    return Half.Abs(value);
}

const price: Decimal = new Decimal(2 as int);
const half: Half = Half.Parse("-1");
console.log(Decimal.op_ExplicitToInt32(plusOne(price)), Half.IsFinite(half), Half.Sign(positive(half)));

/** @dotnet Config.Scalars */
export function rejected(): string {
    try { throw new ArgumentException("bad argument"); }
    catch (error: unknown) {
        if (!(error instanceof ArgumentException)) throw error;
        return error.Message;
    }
}
console.log(rejected());

/** @dotnet Resources.Owned */
export class Owned implements IDisposable {
    readonly [Symbol.dispose]: () => void = this.Dispose;
    Closed: boolean = false;
    Dispose(): void { this.Closed = true; }
}

/** @dotnet Config.Scalars */
export function writable(stream: MemoryStream): boolean {
    using resource: MemoryStream = stream;
    return resource.CanWrite;
}

/** @dotnet Config.Scalars */
export function release(value: Owned): boolean {
    using resource: Owned = value;
    return resource.Closed;
}

const opened: MemoryStream = new MemoryStream();
const owned: Owned = new Owned();
console.log(writable(opened), opened.CanWrite, release(owned), owned.Closed);
