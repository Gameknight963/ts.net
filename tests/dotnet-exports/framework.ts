import type { Ref, int, uint } from "dotnet";
import { TryParse } from "dotnet:System.Int32";
import { TryParse as parseUnsigned } from "dotnet:System.UInt32";
import { Increment, Exchange } from "dotnet:System.Threading.Interlocked";
import { IDisposable, String as Text, StringComparison } from "dotnet:System";
import { IEnumerable, IEnumerator } from "dotnet:System.Collections";
import { StringCollection, StringEnumerator } from "dotnet:System.Collections.Specialized";
import { MemoryStream } from "dotnet:System.IO";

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
const resource: IDisposable = stream;
resource.Dispose();
console.log(stream.CanRead);

const parsed: Ref<int> = { value: 0 };
const bits: Ref<uint> = { value: 0 };
console.log(TryParse("41", parsed), Increment(parsed), parsed.value);
console.log(TryParse("invalid", parsed), parsed.value);
console.log(parseUnsigned("4294967295", bits), bits.value, Increment(bits), bits.value);
console.log(Exchange(parsed, 10), parsed.value);
