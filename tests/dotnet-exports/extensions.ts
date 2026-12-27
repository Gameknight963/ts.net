import { $switch as convert } from "dotnet:Example.return";
import { $class as Widget, Counter, Extras as Tools, Pair } from "dotnet:Example";
import { right } from "./extension-scope";
import type { int } from "dotnet";

const counter: Counter = new Counter(3);
const amount: int = 4;
console.log(counter.Increase(), counter.Increase(amount), Tools.Increase(counter, 2));
console.log(counter.Choose("ok", "bad"), "test".Wrap(), amount.Adjust());
console.log(counter.Self().Value, "yes".Self());
const pair: Pair = new Pair();
console.log(pair.Side(), right(pair));
const left: import("dotnet:Example").ILeft = pair;
console.log(pair.Package("items").Second, left.Package("base").Value);
const widget: Widget = Widget.$new(6);
console.log(widget.$switch(), convert(widget));
