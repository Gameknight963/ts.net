import type { int } from "dotnet";
import { Limit as Max, Flag, Name, Letter, DefaultMode } from "dotnet:MyLib.Numbers";
import { add as sum } from "dotnet:Lib.Math";
import { cube } from "dotnet:MyLib.Calc+Arithmetic+More";
import { identity, pick, second } from "dotnet:MyLib.Generic";
import { Choose, Describe, Print } from "dotnet:Example.Library";
import { Library as Console } from "dotnet:Example";
import * as Example from "dotnet:Example";
import * as Generic from "dotnet:MyLib.Generic";
import { Calc } from "dotnet:MyLib";
import * as MyLib from "dotnet:MyLib";

/** @dotnet Sample.Methods */
export function forward<T>(value: T): T { return identity(value); }

const result: int = sum(39, 3);
console.log(result);
console.log(cube(3));
console.log(forward(1.5));
console.log(identity<int>(2147483647) + 1);
console.log(pick(false, "left", "right"));
console.log(second(1, true));
Print(Describe(Choose(true, "one", "two")));
Print(Describe(result));
Console.Print(Example.Library.Describe(Generic.identity("three")));
Example.Library.Print(Console.Describe(Calc.Arithmetic.More.cube(2)));
console.log(MyLib.Tools.Calc.Arithmetic.negate(5));

function shadow(Console: number): number { return Console + 1; }
console.log(shadow(6));
const mode: MyLib.Mode = MyLib.Controls.echo(MyLib.Mode.Alias);
console.log(mode, MyLib.Controls.echo(), MyLib.Controls.warm(), MyLib.Controls.bit() === MyLib.Controls.Bits.Top);
console.log(Max, Name, Letter, DefaultMode, MyLib.Numbers.Enabled, MyLib.Numbers.Math.Pi);
console.log(Flag === 18446744073709551615n);
const counter: MyLib.ICounter = new Example.ManagedCounter();
counter.Value = 1;
console.log(counter.Add("abc"), MyLib.Counters.bump(counter, 6), MyLib.Counters.label(counter));
const named: MyLib.Labels.INamed = MyLib.Counters.asNamed(counter);
console.log(counter.Value, named.Name, counter.Self() === counter);
const store: MyLib.IStore<int> = new Example.ManagedStore<int>(27);
console.log(MyLib.Counters.update(store), store.Value, MyLib.Counters.project(store));
const counters: MyLib.INamedStore<MyLib.ICounter> = new Example.CounterStore(counter);
console.log(MyLib.Counters.readName(counters), counters.Value === counter);
const total: MyLib.Total = new MyLib.Total(3);
const adder: MyLib.IAdder = total;
console.log(adder.Add(5), total.Value, total.Twice(4));
total.Value++;
console.log(MyLib.Totals.change(adder, 2), total.Value, MyLib.Totals.create(7).Value);
const position: MyLib.Position = new MyLib.Position(7, "west");
console.log(position.Name, position.Initial, position.X, new MyLib.Defaults().Twice);
const gauge: MyLib.Gauge = new MyLib.Gauge();
const textCell: MyLib.Cell<string> = new MyLib.Cell<string>("before");
console.log(textCell.Replace("after"), textCell.Copy().Value, MyLib.Totals.cell(12).Value);
const measured: MyLib.Measured<MyLib.Gauge> = new MyLib.Measured<MyLib.Gauge>(new MyLib.Gauge());
console.log(measured.Set(5), measured.Item.Raw);
const wallet: MyLib.Wallet = MyLib.Wallet.Open(4);
console.log(wallet.Add(2), wallet.Value, MyLib.Wallet.Opened);
const key: MyLib.Choice = new MyLib.Choice(false);
console.log(key.Pick("a", "b"), MyLib.Choice.Read(gauge), MyLib.Totals.choose(key, gauge));
const reading: MyLib.IReading = gauge;
reading.Value += 3;
console.log(gauge.Value, reading.Changes, MyLib.Totals.adjustGauge(gauge), gauge.Changes);
gauge.Reset = 4;
console.log(reading.Value);
MyLib.Registry.Count += 6;
console.log(MyLib.Registry.Initial, MyLib.Registry.Advance(), new MyLib.Registry().Snapshot);
MyLib.Sequence.Current = 47;
const sequence: MyLib.Sequence = MyLib.Sequence.Create();
console.log(sequence.Value, sequence.Next().Value, MyLib.Sequence.Current, MyLib.Totals.resetSequence(2).Value);
