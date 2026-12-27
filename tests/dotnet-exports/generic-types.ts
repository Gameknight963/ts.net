import type { int } from "dotnet";
import { Container, type Shape } from "dotnet:Contracts";
import { Mixed, Host, Values, Series, NamedItem, Item, BaseBox, Parent, Source, Intermediate, BookShelf, Box, IBox, IProducer, ISink, Drawing, Projection, Unit, Pair_2 as Pair, MeterValue } from "dotnet:Example";

/** @dotnet Config.Boxes */
export function widen(source: IProducer<Unit>): IProducer<Shape> {
    return source;
}

/** @dotnet Config.Boxes */
export function narrow(sink: ISink<Shape>): ISink<Unit> {
    return sink;
}

/** @dotnet Config.Boxes */
export function asView(box: Box<int>): IBox<int> {
    const view: IBox<int> = box;
    view.Value++;
    return view;
}

/** @dotnet Config.Boxes */
export function increment<T extends IBox<int>>(box: T): int {
    box.Value++;
    return box.Value;
}

/** @dotnet Config.Boxes */
export function read<T extends IBox<U>, U>(box: T): U {
    return box.Value;
}

/** @dotnet Config.Boxes */
export function first<T extends Container<Box<string>>>(shelf: T): string {
    return shelf.Get().Value;
}

/** @dotnet Config.Boxes */
export function project<T extends IBox<int>>(item: T): int {
    const projection: Projection<T, int> = new Projection<T, int>();
    return projection.Get(item);
}

/** @dotnet Config.Boxes */
export function draw<T extends Shape>(shape: T): int {
    const drawing: Drawing<T> = new Drawing<T>();
    return drawing.Size(shape);
}

/** @dotnet Config.Boxes */
export function asBase(shelf: BookShelf): Container<Box<string>> {
    shelf.Item = new Box<string>("updated");
    return shelf;
}

/** @dotnet Config.Boxes */
export function wrap(value: int): Box<int> {
    const box: Box<int> = new Box<int>(value);
    box.Value++;
    box.Field = box.Value;
    return box;
}

/** @dotnet Config.Boxes */
export function replace(value: Box<number>): string {
    return value.Replace<string>(1.25, "updated");
}

/** @dotnet Config.Boxes */
export function nested(input: Box<int>): Box<Box<int>> {
    const result: Box<Box<int>> = new Box<Box<int>>(input);
    result.Value.Value++;
    return result;
}

/** @dotnet Config.Boxes */
export function pair(value: int): Pair<int, string> {
    const item: Pair<int, string> = new Pair<int, string>(value, "two");
    item.First++;
    return item;
}

/** @dotnet Config.Boxes */
export function change(input: Box<MeterValue>): void {
    input.Field.Increment();
}

/** @dotnet Config.IntBox */
export class IntBox implements IBox<int> {
    Value: int;
    constructor(initial: int) {
        this.Value = initial;
    }
    Increase(): void { this.Value++; }
}

/** @dotnet Config.Boxes */
export function makeView(initial: int): IBox<int> {
    const box: IntBox = new IntBox(initial);
    box.Increase();
    return box;
}

/** @dotnet Config.Priority */
export enum Priority { Low = -3, Normal = 0, High = 9 }

/** @dotnet Config.Boxes */
export function priority(value: Priority): Box<Priority> {
    return new Box<Priority>(value);
}

/** @dotnet Config.Child */
export class Child extends Parent {
    constructor(text: string) { super(text); }
    override Value(): int { return super.Value() + 2; }
}

/** @dotnet Config.Boxes */
export function makeChild(text: string): Parent { return new Child(text); }

/** @dotnet Config.Data */
export class Data extends Intermediate {
    private amount: int = this.Count;
    constructor(count: int) { super(count); }
    override get Value(): int { return this.amount * 2; }
    override set Value(value: int) { this.amount = value; }
}

/** @dotnet Config.Boxes */
export function makeSource(count: int): Source { return new Data(count); }

/** @dotnet Config.Copy */
export class Copy extends Parent {
    private seen: int = this.Count;
    override Value(): int { return this.seen + 1; }
}

/** @dotnet Config.Forwarded */
export class Forwarded extends Copy {}

/** @dotnet Config.Explicit */
export class Explicit extends Forwarded {
    constructor(count: int) { super(count); }
}

/** @dotnet Config.Boxes */
export function forward(count: int, value: number, text: string): int {
    return new Forwarded(count).Value() + new Forwarded(value).Value()
        + new Forwarded(text).Value() + new Explicit(count).Value();
}

/** @dotnet Config.Reading */
export class Reading<T> extends Container<T> {
    constructor(item: T) { super(item); }
    override Get(): T { return super.Get(); }
}

/** @dotnet Config.Counted */
export class Counted extends Reading<int> {
    override Get(): int { return super.Get() + 1; }
}

/** @dotnet Config.Boxes */
export function counted(value: int): Container<int> { return new Counted(value); }

/** @dotnet Config.Two */
export class Two<X, Y> {
    constructor(public Left: X, public Right: Y) {}
    Read(): X { return this.Left; }
}

/** @dotnet Config.Flipped */
export class Flipped<A, B> extends Two<B, A> {
    override Read(): B { return super.Read(); }
}

/** @dotnet Config.Fixed */
export class Fixed extends Flipped<string, int> {}

/** @dotnet Config.Result */
export class Result extends BaseBox<int> {
    constructor(item: int) { super(item, { Code: item - 1 }); }
    override Read(): int { return this.Value + 1; }
}

/** @dotnet Config.Unnamed */
export class Unnamed extends NamedItem {}

/** @dotnet Config.Inherited */
export class Inherited extends Unnamed {}

/** @dotnet Config.Named */
export class Named extends Inherited {
    public readonly Original: string = this.Name;
    constructor(name: string) { super({ Name: name }); }
}

/** @dotnet Config.NamedChild */
export class NamedChild extends Named {}

/** @dotnet Config.Boxes */
export function initialized(): string {
    NamedItem.Trace = 0;
    const first: Inherited = new Inherited({ Name: Item.Caption() });
    const second: NamedChild = new NamedChild("next");
    return first.Name + second.Original;
}

/** @dotnet Config.ListBase */
export class ListBase extends Values {}

/** @dotnet Config.ListChild */
export class ListChild extends ListBase {}

/** @dotnet Config.ExplicitList */
export class ExplicitList extends ListChild {
    constructor(first: int) { super("pair", first, 2, { Tag: 8 }); }
}

/** @dotnet Config.Sequence */
export class Sequence extends Series {}

/** @dotnet Config.Boxes */
export function list(first: int): ListChild {
    return new ListChild("data", first, 7, { Tag: 9 });
}

/** @dotnet Config.Boxes */
export function series(first: int, second: number): string {
    return new Sequence(first).Kind + new Sequence(second).Kind;
}

/** @dotnet Config.Worker */
export class Worker extends Host {
    constructor() { super(); }
    protected override Transform(input: int): int {
        this.count += input;
        this.Score = super.count;
        return super.Offset(this.Select(this.Score));
    }
    Copy(other: Worker): void { this.count = other.count; }
    OwnIdentity(): int { return this.Identify(); }
}

/** @dotnet Config.Boxes */
export function run(input: int): int {
    const first: Worker = new Worker();
    first.Run(4);
    const second: Worker = new Worker();
    second.Copy(first);
    return second.Run(input) + second.Select(input);
}

/** @dotnet Config.Alias */
export class Alias extends Mixed {}

/** @dotnet Config.UseCode */
export class UseCode extends Alias {
    constructor(code: int) { super(code); }
}

/** @dotnet Config.Boxes */
export function createWithCode(value: int): Mixed { return new UseCode(value); }
