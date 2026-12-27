import { ObjectCalls } from "dotnet:Example";
import type { Object as ClrObject } from "dotnet:System";
import { box, cast, type int, type Vector } from "dotnet";

const value: ClrObject = box<int>(42);
const missing: ClrObject | null = ObjectCalls.Maybe(value, false);
const chosen: ClrObject = ObjectCalls.Fallback(ObjectCalls.Pass(missing), value);
console.log(chosen === value, ObjectCalls.Pass(null) === null, ObjectCalls.Maybe(value, true)! === value);
const absent: string | null = ObjectCalls.MissingText();
console.log(ObjectCalls.Text(null) === null, absent == null, absent === undefined, typeof absent, absent ?? "none");
console.log(absent == undefined, undefined !== absent, absent !== null, missing == undefined, missing !== undefined);
console.log(ObjectCalls.Text(absent) === null, ObjectCalls.Text("") ?? "missing", ObjectCalls.Text("null") === null);
const pair: Vector<ClrObject> = ObjectCalls.Pair(value, box<string>("hello"));
console.log(ObjectCalls.Same(value, ObjectCalls.Echo(pair[0])), ObjectCalls.Same(value, box<int>(42)),
    ObjectCalls.Kind(pair[0]), cast<int>(pair[0]), cast<string>(pair[1]));
