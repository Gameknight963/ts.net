import type { Ptr, int } from "dotnet";
import { Buffers, Small } from "dotnet:Example";
import { Pointers } from "dotnet:Config";

const buffer: Ptr<int> = Buffers.Allocate();
let index: int = 1;
Buffers.Observe(buffer)[index++] += 10;
const selected: Ptr<int> = Pointers.next(buffer, 1);
selected.value *= 2;
console.log(index, Buffers.Calls, buffer[1], selected.sub(1).value);
buffer.add(2).value = 30;
console.log(Pointers.previous(selected, -1).value, buffer[2]);
Buffers.Free(buffer);

const flags: Ptr<Small> = Buffers.AllocateFlags();
flags[1] = Small.Max;
console.log(flags.value === Small.Zero, flags.add(1).value === Small.Max);
Buffers.FreeFlags(flags);
