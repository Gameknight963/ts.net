import { ObjectCalls } from "dotnet:Example";
import type { Object as ClrObject } from "dotnet:System";
import { box, cast, type int, type Vector } from "dotnet";

const value: ClrObject = box<int>(42);
const pair: Vector<ClrObject> = ObjectCalls.Pair(value, box<string>("hello"));
console.log(ObjectCalls.Same(value, ObjectCalls.Echo(pair[0])), ObjectCalls.Same(value, box<int>(42)),
    ObjectCalls.Kind(pair[0]), cast<int>(pair[0]), cast<string>(pair[1]));
