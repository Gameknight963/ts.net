import { ObjectCalls, Box, Notes } from "dotnet:Example";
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
const empty: Vector<int> = ObjectCalls.Empty();
const selected: Vector<int> = ObjectCalls.Items(empty) ?? ObjectCalls.MakeItems();
console.log(selected === empty, selected.length, ObjectCalls.Calls);
const first: Vector<int> | null = ObjectCalls.Items();
const next: Vector<int> = first ?? ObjectCalls.MakeItems();
console.log(first === null, ObjectCalls.Items(next) === next, next[0], ObjectCalls.Calls);
console.log(ObjectCalls.Rows(null) === null, ObjectCalls.Matrix(null) === null, ObjectCalls.Items(null) !== undefined);
const texts: Vector<string | null> = ObjectCalls.TextItems();
console.log(texts[0] === null, texts[1] ?? "none", texts[0] ?? "fallback");
texts[1] = null;
const textBox: Box<string | null> = ObjectCalls.TextBox();
console.log(texts[1] === null, textBox.Value ?? "missing", textBox.Value === null);
const group: Box<Vector<string | null> | null> | null = ObjectCalls.TextGroup();
console.log(group!.Value![0] === null);
const note: Notes = new Notes();
console.log(ObjectCalls.Optional<Notes>() === null, ObjectCalls.Optional<Notes>(note) === note,
    ObjectCalls.Optional<string>(null) === null);
console.log(note.Label === null, note.Label ?? note.Name, note.Words[0] === null, Notes.Header === null);
note.Label = "changed";
Notes.Header = note.Label;
note.Label = null;
console.log(note.Label === null, Notes.Header);
const pair: Vector<ClrObject> = ObjectCalls.Pair(value, box<string>("hello"));
console.log(ObjectCalls.Same(value, ObjectCalls.Echo(pair[0])), ObjectCalls.Same(value, box<int>(42)),
    ObjectCalls.Kind(pair[0]), cast<int>(pair[0]), cast<string>(pair[1]));
