import type { Ref, In, Out, int } from "dotnet";

/** @dotnet Jobs.IEdit */
export interface IEdit {
    Apply(input: In<int>, slot: Ref<int>, output: Out<int>): void;
    Read(input: In<int>): In<int>;
}

/** @dotnet Jobs.Edit */
export class Edit implements IEdit {
    constructor(start: Ref<int>) { start.value++; }

    Apply(input: In<int>, slot: Ref<int>, output: Out<int>): void {
        slot.value += input.value;
        output.value = slot.value + 1;
    }

    Read(input: In<int>): In<int> { return input; }

    Select<T>(input: Ref<T>): Ref<T> { return input; }
}

/** @dotnet Jobs.Use */
export function apply(editor: IEdit, input: In<int>, slot: Ref<int>, output: Out<int>): void {
    editor.Apply(input, slot, output);
}

/** @dotnet Jobs.Use */
export function read(editor: IEdit, input: In<int>): In<int> {
    return editor.Read(input);
}
