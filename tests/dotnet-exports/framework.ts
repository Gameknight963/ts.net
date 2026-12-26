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
