import type { In, Out, Ref, int } from "dotnet";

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
