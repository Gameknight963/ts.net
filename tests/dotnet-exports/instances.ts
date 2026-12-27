import { Access, Counter, Holder, Library, Settings, Small } from "dotnet:Example";
import * as Example from "dotnet:Example";
import type { int, byte, sbyte, short, ushort } from "dotnet";
import { Offset as delta } from "dotnet:Example.Library+Nested";

/** @dotnet Example.Operations */
export function change(counter: Counter, reset: boolean): void {
    if (reset) return counter.Reset();
    if (counter.Value === 0) return;
    counter.Value++;
}

function create(start: int): Counter {
    return new Example.Counter(start);
}

function read(counter: Counter): int {
    return counter.Value;
}

const counter: Counter = create(3);
const alias: Counter = counter.Add(2).Add(4);
console.log(read(alias));
console.log(counter.Changed);
console.log(counter.Add(1).Value = Counter.Twice(counter.Value));
console.log(alias.Calls);
counter.Calls = 8;
console.log(alias.Calls);
console.log(counter.Start);
alias.Reset();
console.log(counter.Changed);
console.log(new Counter().Value);
console.log(counter.Add(2).Value += counter.Calls);
console.log(alias.Value++);
console.log(++alias.Calls);
console.log(counter.Value);
const holder: Holder = new Holder(counter);
holder.Current.Add(1);
console.log(counter.Value);
holder.Current = new Counter(23);
console.log(Holder.Create(holder.Current).Current.Start);
console.log(Library.Choose(true, holder.Current, counter).Value);
change(counter, true);
console.log(counter.Value);
console.log(Counter.Total += Counter.Default);
Library.Count = Counter.Total;
console.log(Example.Library.Current++);
console.log(Library.Count);
Library.Current = 20;
console.log(Example.Library.Nested.Read());
console.log(Counter.Limit + 1);
console.log(Example.Counter.Enabled);
console.log(Library.Label === 'a"b\\c\u03bb');
console.log(Library.Ratio);
const absent: null = Library.Absent;
console.log(absent === null, Counter.Empty ?? "none", Library.Nothing === null);
console.log(delta + Example.Library.Nested.Offset);
const options: Example.Options = new Example.Options();
console.log(options.Scale());
console.log(options.Scale(2));
console.log(options.Scale(2, true));
console.log(Library.Format("hello"));
console.log(Library.Exact(10));
console.log(Library.Exact(10, 4));
const table: Example.Table = new Example.Table();
let index: int = 0;
console.log(table.Visit()[index++] += table.Visits);
console.log(index);
console.log(table.Visits);
console.log(table[1]++);
console.log(table[2] = 10);
console.log(table.get_Item("x"));
console.log(table.get_Item(0, 2));
table.set_Item(1, 12);
console.log(table[1]);
console.log(new Example.ReadOnlyTable()[0]);

/** @dotnet Example.Operations */
export function allowRead(mode: Access): Access { return mode | Access.Read; }

const settings: Settings = new Settings();
settings.Mode = Access.Read;
console.log(settings.Mode === Access.Read);
const joined: Access = settings.Combine();
console.log(joined);
console.log(allowRead(Access.All));
console.log(Library.Choose<Access>(true, Access.Write, Access.None));
const batch: Example.Batch = new Example.Batch("a", "b", "c");
console.log(batch.Names);
let sequence: int = 1;
console.log(batch.Score(sequence++, sequence++, sequence++));
console.log(batch.Score(4));
console.log(Example.Batch.First(true, false));
console.log(Example.Batch.Last(1, 2.5));
console.log(Example.Batch.Select("a"));
console.log(Example.Batch.Select("a", "b"));
console.log(Example.Batch.Kind("a"));
console.log(Example.Batch.Kind(1));

/** @dotnet Example.Operations */
export function next(value: byte): byte { return value + 1; }
/** @dotnet Example.Operations */
export function signed(value: ushort): short { return value; }
let small: byte = 255;
console.log(small++);
console.log(small);
console.log(--small);
console.log(next(-1));
console.log(signed(Example.Narrow.Maximum));
const negative: sbyte = 128;
console.log(negative);
console.log(Library.Choose<byte>(true, -1, 0));
const narrow: Example.Narrow = new Example.Narrow();
console.log(narrow.Value = -1);
console.log(++narrow.Value);
console.log(Example.Narrow.Sum(255));

/** @dotnet Example.Operations */
export function advance(value: Small): Small { return value + 1; }
console.log(advance(Small.Max));
console.log(Settings.Minimum());
console.log(Settings.Number(Small.Max));

function setLater(): void { later = new Example.Meter(); }
function missing(): boolean { return later === undefined; }
try { setLater(); } catch { console.log("early write"); }
let later: Example.Meter;
console.log(missing());
later = new Example.Meter();
console.log(missing());
function chooseMeter(useShared: boolean): Example.Meter {
    let selected: Example.Meter;
    if (useShared) selected = later;
    else selected = new Example.Meter();
    selected.Value++;
    return selected;
}
console.log(chooseMeter(true) === later, chooseMeter(false) !== later, later.Value);

function setEarly(): void {
    hoisted = new Example.Meter();
    hoisted.Value = 31;
}
function isMissing(): boolean { return hoisted === undefined; }
function readEarly(): number { return hoisted.Value; }
console.log(isMissing());
setEarly();
var hoisted: Example.Meter;
console.log(isMissing(), readEarly());

function beforeInitializer(): boolean { return initialized === undefined; }
function makeMeter(): Example.Meter {
    console.log(beforeInitializer());
    return new Example.Meter();
}
var initialized: Example.Meter = makeMeter();
function localMeter(input: Example.Meter): number {
    var input: Example.Meter;
    var second: Example.Meter;
    second = input;
    return second.Value;
}
console.log(beforeInitializer(), localMeter(later));

function beforeSelection(): boolean { return selected === undefined; }
function selectEarly(): void { selected = new Example.Meter(); selected.Value = 12; }
function replacement(): Example.Meter {
    console.log(selected.Value);
    return new Example.Meter();
}
/** @dotnet Example.Operations */
export function selection(): Example.Meter { return selected; }
console.log(beforeSelection());
selectEarly();
var selected: Example.Meter;
const original: Example.Meter = selection();
if (beforeSelection()) { var selected: Example.Meter = new Example.Meter(); }
console.log(selection() === original, selection().Value);
var selected: Example.Meter = replacement();
selected.Value = 16;
var selected: Example.Meter;
console.log(selected !== original, selection().Value, original.Value);
