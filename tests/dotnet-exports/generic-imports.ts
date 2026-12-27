import type { int, Ref, Vector } from "dotnet";
import type { Container, Shape } from "dotnet:Contracts";
import { BookShelf, Shelf, Folder, IFolder, IReader_1 as IReader, TwoReaders, Box, IBox, Inventory, Stock, Pair_2 as Pair } from "dotnet:Example";
import { IProducer, ISink, Producer, Sink, Shapes, Unit, ValueBox } from "dotnet:Example";
import { Boxes } from "dotnet:Config";

const shelf: BookShelf = new BookShelf();
const parent: Container<Box<string>> = shelf;
console.log(shelf.Read(), shelf.Get(0).Value, shelf.Get(">"), parent.Get().Value);
shelf.Item = new Box<string>("next");
const other: Shelf<int> = new Shelf<int>(8);
console.log(parent.Item.Value, other.Get().Value, other.Read());

const unit: Unit = new Unit();
const source: IProducer<Shape> = new Producer<Unit>(unit);
const target: Sink<Shape> = new Sink<Shape>();
const narrow: ISink<Unit> = target;
narrow.Accept(unit);
const nestedSink: Sink<ISink<Unit>> = new Sink<ISink<Unit>>();
const acceptShapeSink: ISink<ISink<Shape>> = nestedSink;
acceptShapeSink.Accept(target);
nestedSink.Last.Accept(unit);
const shapes: Shapes = new Shapes();
const units: IProducer<Unit> = shapes;
const exact: IProducer<Shape> = shapes;
console.log(source.Produce().Area(), target.Last.Area(), units.Produce().Area(), exact.Produce().Area());

const copy: ValueBox = new ValueBox(19);
const word: Box<string> = new Box<string>("ok");
console.log(Boxes.increment<ValueBox>(copy), copy.Value, Boxes.read<Box<string>, string>(word), Inventory.ValueOf<Box<string>, string>(word), Boxes.first<BookShelf>(shelf));
const stock: Stock = new Stock();
console.log(stock.Count, stock.View().Count.Value);

const items: Vector<Box<int>> = Inventory.Items();
const view: IBox<int> = Inventory.AsInterface(items[0]);
view.Value++;
const direct: IBox<int> = items[0];
direct.Value++;
const folder: IFolder<string> = new Folder<string>("nested");
const reader: IReader<Box<string>> = folder;
console.log(folder.Load().Value, reader.Load().Value, direct.Value);
const two: TwoReaders = new TwoReaders();
const textReader: IReader<string> = two;
const intReader: IReader<int> = two;
console.log(textReader.Load(), intReader.Load());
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
