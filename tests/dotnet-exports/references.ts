import type { In, Out, Ref, int, sbyte, byte, short, ushort, char, uint, float, Vector } from "dotnet";

/** @dotnet Config.References */
export function pick<T>(first: Ref<T>, second: Ref<T>, takeFirst: boolean): Ref<T> {
    if (takeFirst) return first;
    return second;
}

/** @dotnet Config.References */
export function view(input: In<int>): In<int> {
    return input;
}

/** @dotnet Config.References */
export function exchange<T>(slot: Ref<T>, next: T): T {
    const previous: T = slot.value;
    slot.value = next;
    return previous;
}

/** @dotnet Config.References */
export function replaceRow(slot: Ref<Vector<int>>, next: Vector<int>): Vector<int> {
    const previous: Vector<int> = slot.value;
    slot.value = next;
    return previous;
}

/** @dotnet Config.References */
export function step(a: Ref<byte>, b: Ref<sbyte>, c: Ref<short>, d: Ref<ushort>, e: Ref<char>, f: Ref<uint>, g: Ref<float>): void {
    a.value++;
    b.value--;
    c.value++;
    d.value--;
    e.value++;
    f.value++;
    g.value++;
}

/** @dotnet Config.References */
export function twice(input: In<int>, result: Out<int>): void {
    if (input.value < 0) {
        result.value = 0;
        return;
    }
    result.value = input.value * 2;
}

/** @dotnet Config.References */
export function relay(input: In<int>, result: Out<int>): void {
    twice(input, result);
}

/** @dotnet Config.References */
export function change(left: Ref<int>, right: Ref<int>): int {
    left.value++;
    right.value += left.value;
    return left.value;
}

/** @dotnet Config.References */
export function forward(value: Ref<int>): int {
    return change(value, value);
}

/** @dotnet Config.References */
export function update(amount: Ref<number>, flag: Ref<boolean>, text: Ref<string>): void {
    amount.value *= 2;
    flag.value = !flag.value;
    text.value += "!";
}

/** @dotnet Config.References */
export function beforeFailure(value: Ref<int>, divisor: int): int {
    value.value = 42;
    return value.value / divisor;
}
