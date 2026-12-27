import { typeOf, type int, type Ref } from "dotnet";
import { Attribute } from "dotnet:System";
import { GetCustomAttribute } from "dotnet:System.Reflection.CustomAttributeExtensions";
import type { LabelAttribute } from "dotnet:Example";

/** @dotnet Jobs.TagAttribute */
export class TagAttribute extends Attribute {
    constructor(public readonly Name: string) { super(); }
}

/**
 * @dotnet Jobs.Service
 * @dotnetAttribute Example.DeferredAttribute
 * @dotnetAttribute Jobs.TagAttribute("local")
 */
export class Service {
    /** @dotnetAttribute Example.LabelAttribute("create", 0, true) */
    constructor() {}

    /**
     * @dotnetAttribute Example.LabelAttribute("a, \"quoted\" label", -42, false)
     * @dotnetAttribute Example.LabelAttribute("second", 2, true)
     */
    Run(): void {}

    /** @dotnetAttribute Example.LabelAttribute("direct", 1, true) */
    Read(): void {}

    Copy(value: int, /** @dotnetAttribute Example.ArgumentAttribute("factor") */ factor: int): int {
        return value * factor;
    }
}

/** @dotnet Jobs.Attributes */
export function copy(value: int, /** @dotnetAttribute Example.ArgumentAttribute("destination") */ destination: Ref<int>): void {
    destination.value = value;
}

/** @dotnet Jobs.Attributes */
export function optional(/** @dotnetAttribute Example.ArgumentAttribute("count") */ value: int = 42): int {
    return value;
}

/**
 * @dotnet Jobs.Attributes
 * @dotnetAttribute Example.LabelAttribute("read", 10, true)
 */
export function reflect(): string {
    const tag: TagAttribute = GetCustomAttribute<TagAttribute>(typeOf<Service>());
    const label: LabelAttribute = GetCustomAttribute<LabelAttribute>(typeOf<Service>().GetMethod("Read")!);
    return tag.Name + ":" + label.Name;
}
