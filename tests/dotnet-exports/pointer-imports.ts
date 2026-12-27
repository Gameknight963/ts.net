import type { Ptr, Ref, In, int } from "dotnet";
import { Buffers, Small, Sample, Reordered, Storage } from "dotnet:Example";
import { Pointers, IAdvance, Advance, Geometry, Point, IPoint, Segment, Packet, Message, Cell, CellPair, Mutable, Stamp } from "dotnet:Config";

const buffer: Ptr<int> = Buffers.Allocate();
let index: int = 1;
Buffers.Observe(buffer)[index++] += 10;
const selected: Ptr<int> = Pointers.next(buffer, 1);
selected.value *= 2;
console.log(index, Buffers.Calls, buffer[1], selected.sub(1).value);
buffer.add(2).value = 30;
console.log(Pointers.previous(selected, -1).value, buffer[2]);
const advance: IAdvance = new Advance();
console.log(advance.Step(buffer).value, buffer[1]);
Buffers.Free(buffer);

const flags: Ptr<Small> = Buffers.AllocateFlags();
flags[1] = Small.Max;
console.log(flags.value === Small.Zero, flags.add(1).value === Small.Max);
Buffers.FreeFlags(flags);

/** @dotnet Config.Samples */
export function copy(p: Ptr<Sample>): Ptr<Sample> {
    p[1] = p.value;
    p.add(1).value.Code++;
    p[1].Reading.Meter.Increment();
    return p.add(2).sub(1);
}

/** @dotnet Config.Samples */
export function advanceStorage(p: Ptr<Storage<string, int>>): Ptr<Storage<string, int>> {
    const result: Ptr<Storage<string, int>> = Buffers.NextStorage<string>(p);
    result.value.Value++;
    return result;
}

/** @dotnet Config.Samples */
export function edit(p: Ptr<CellPair<int>>, output: Ptr<Reordered<int, string>>): int {
    const previous: int = Geometry.changeCellPair(p, 42);
    output.value.Item.Value = p[1].Right.Value;
    return previous;
}

const samples: Ptr<Sample> = Buffers.AllocateSamples();
const copied: Ptr<Sample> = copy(samples);
const sample: Sample = copied.value;
console.log(sample.Code, sample.Reading.Meter.Value);
Buffers.FreeSamples(samples);

const shared: Ref<Mutable> = { value: new Mutable(8) };
console.log(shared.value.OnCopy(), shared.value.Value, readSame(shared, shared), shared.value.Value);
console.log(new Stamp(4).Read(1));

/** @dotnet Config.Samples */
export function readSame(input: In<Mutable>, alias: Ref<Mutable>): int {
    return input.value.Read(alias.value.Increment());
}

const cell: Cell<int> = new Cell<int>(3);
console.log(Geometry.change(cell, 7).Value, cell.Value, cell.Change(9), cell.Value);
const message: Message = new Message("text", 42);
const messageCopy: Message = message;
message.Text = "changed";
console.log(message.Text, messageCopy.Text, messageCopy.Code);
const packet: Packet = new Packet(9);
packet.Alias = 21;
console.log(packet.Tag, packet.Code);
const original: Point = new Point(3, 4);
const translated: Point = Geometry.shifted(original, 10);
console.log(original.Sum, translated.Sum);
translated.First = 6;
const line: Segment = new Segment(original, translated);
line.Offset(2);
console.log(line.Start.Sum, line.End.Sum, translated.Sum);
const first: IPoint = original;
const second: IPoint = original;
const alias: IPoint = first;
alias.Add(5);
console.log(first.Sum, second.Sum, original.Sum, Geometry.separate(original));
