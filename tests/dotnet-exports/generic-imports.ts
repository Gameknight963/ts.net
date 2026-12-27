import type { int, Ref, Vector } from "dotnet";
import type { Container } from "dotnet:Contracts";
import { BookShelf, Shelf, Box, IBox, Inventory, Stock, Pair_2 as Pair } from "dotnet:Example";
import { Boxes } from "dotnet:Config";

const shelf: BookShelf = new BookShelf();
const parent: Container<Box<string>> = shelf;
console.log(shelf.Read(), shelf.Get(0).Value, shelf.Get(">"), parent.Get().Value);
shelf.Item = new Box<string>("next");
const other: Shelf<int> = new Shelf<int>(8);
console.log(parent.Item.Value, other.Get().Value, other.Read());

const stock: Stock = new Stock();
console.log(stock.Count, stock.View().Count.Value);

const items: Vector<Box<int>> = Inventory.Items();
const view: IBox<int> = Inventory.AsInterface(items[0]);
view.Value++;
const address: Ref<Box<int>> = { value: items[0] };
Inventory.Replace(address);
console.log(items[0].Value, address.value.Value);

const first: Box<int> = Boxes.wrap(4);
const pair: Pair<int, string> = first.Wrap<string>("paired");
const reversed: Vector<Pair<string, int>> = first.Reverse("left");
const value: Ref<int> = { value: 0 };
first.Read(value);
console.log(first.Unwrap(pair), reversed[0].First, reversed[0].Second, value.value);
const nested: Box<Box<int>> = Boxes.nested(first);
const fractional: Box<number> = new Box<number>(0);
const item: Pair<int, string> = Boxes.pair(8);
console.log(first.Value, nested.Value.Field, Boxes.replace(fractional), fractional.Value, item.First, item.Second);
