import { Edit, IEdit } from "dotnet:Jobs";
import { DerivedEdit } from "dotnet:Example";
import type { Ref, In, Out, int } from "dotnet";

/** @dotnet Jobs.Child */
export class Child extends DerivedEdit {
    override Apply(input: In<int>, slot: Ref<int>, output: Out<int>): void {
        super.Apply(input, slot, output);
        output.value++;
    }
    override Read(input: In<int>): In<int> { return super.Read(input); }
}

const start: Ref<int> = { value: 2 };
const edit: Edit = new Child(start);
const api: IEdit = edit;
const slot: Ref<int> = { value: 4 };
const output: Ref<int> = { value: 0 };
api.Apply(start, slot, output);
const alias: In<int> = api.Read(slot);
edit.Select<int>(slot).value = 55;
console.log(start.value, alias.value, output.value, DerivedEdit.Check());
