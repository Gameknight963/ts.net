import type { Ptr, int, byte, uint, float, char, long, ulong, nuint } from "dotnet";

/** @dotnet Config.IAdvance */
export interface IAdvance {
    Step(p: Ptr<int>): Ptr<int>;
}

/** @dotnet Config.Advance */
export class Advance implements IAdvance {
    Step(p: Ptr<int>): Ptr<int> {
        p[1] += 2;
        return p.add(1);
    }
}

/** @dotnet Config.Pointers */
export function next(buffer: Ptr<int>, offset: int): Ptr<int> {
    buffer[offset]++;
    return buffer.add(offset);
}

/** @dotnet Config.Pointers */
export function previous(buffer: Ptr<int>, offset: int): Ptr<int> {
    const item: Ptr<int> = buffer.sub(offset);
    item.value += 7;
    return item;
}

/** @dotnet Config.Pointers */
export function fill(buffer: Ptr<byte>, length: int, value: byte): void {
    for (let i: int = 0; i < length; i++) buffer[i] = value;
}

/** @dotnet Config.Pointers */
export function widths(bits: Ptr<uint>, units: Ptr<char>, numbers: Ptr<float>, flags: Ptr<boolean>, values: Ptr<number>): void {
    bits[1]++;
    units[1] = units[0] + 1;
    numbers[1] = numbers[0] + 0.25;
    flags[1] = !flags[0];
    values[1] = values[0] * 2;
}

/** @dotnet Config.Pointers */
export function native(bits: Ptr<nuint>): void {
    bits[1] = bits.value >> 1n;
}

/** @dotnet Config.Pointers */
export function wide(signed: Ptr<long>, bits: Ptr<ulong>): void {
    signed[1] = signed.value - 1n;
    bits[1] = bits.value >> 1n;
}
