import { typeOf, type int, type Ref, attribute as apply, target as destination } from "dotnet";
import { STAThreadAttribute, CLSCompliantAttribute, ObsoleteAttribute as Old } from "dotnet:System";

apply(destination.entryPoint, STAThreadAttribute());
apply(destination.assembly, CLSCompliantAttribute(true));
apply(destination.module, CLSCompliantAttribute(false));
import { Attribute } from "dotnet:System";
import { GetCustomAttribute } from "dotnet:System.Reflection.CustomAttributeExtensions";
import type { DetailsAttribute, LabelAttribute } from "dotnet:Example";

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
    /** @dotnetAttribute Example.ChoiceAttribute(1) */
    Number: int = 4;
    /** @dotnetAttribute Example.ChoiceAttribute(1.5) */
    static Ratio: number = 0.5;

    /** @dotnetAttribute Example.LabelAttribute("create", 0, true) */
    constructor() {}

    /**
     * @dotnetAttribute Example.LabelAttribute("a, \"quoted\" label", -42, false)
     * @dotnetAttribute Example.LabelAttribute("second", 2, true)
     * @dotnetAttribute Example.ChoiceAttribute(7)
     * @dotnetAttribute Example.DetailsAttribute(0.5, [0, 255], {"Category":"named","Level":"High","Levels":["Low",255],"Owner":{"$type":"Jobs.Service"},"Extra":17,"Prefix":"#","Mask":18446744073709551615,"Labels":["a",null,"b"]})
     */
    Run(): void {}

    /**
     * @dotnetAttribute Example.LabelAttribute("direct", 1, true)
     * @dotnetAttribute Example.DetailsAttribute(2, null, {"Extra":"boxed","Labels":[],"Owner":{"$type":"System.Int32"}})
     */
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
    const marker: Old = new Old("constructed");
    if (marker.Message !== "constructed") return "wrong attribute constructor";
    const tag: TagAttribute | null = GetCustomAttribute<TagAttribute>(typeOf<Service>());
    const label: LabelAttribute | null = GetCustomAttribute<LabelAttribute>(typeOf<Service>().GetMethod("Read")!);
    const details: DetailsAttribute | null = GetCustomAttribute<DetailsAttribute>(typeOf<Service>().GetMethod("Run")!);
    if (tag === null || label === null || details === null) return "missing attribute";
    return tag.Name + ":" + label.Name + ":" + details.Category;
}
