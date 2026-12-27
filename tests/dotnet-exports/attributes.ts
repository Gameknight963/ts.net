import { typeOf, type int, type Ref, attribute as apply, target as destination, type Vector } from "dotnet";
import { Attribute, ValueTuple_2 as Pair, STAThreadAttribute, CLSCompliantAttribute, ObsoleteAttribute as Old } from "dotnet:System";
import { GetCustomAttribute } from "dotnet:System.Reflection.CustomAttributeExtensions";
import { MaybeNullAttribute } from "dotnet:System.Diagnostics.CodeAnalysis";
import { DetailsAttribute, Level, LabelAttribute, Label, DeferredAttribute, ArgumentAttribute, RelatedAttribute } from "dotnet:Example";

apply(destination.entryPoint, STAThreadAttribute());
apply(destination.assembly, CLSCompliantAttribute(true));
apply(destination.module, CLSCompliantAttribute(false));

export interface IPlayer {
    Name: string;
    Find(id: string): string;
}

apply(destination.member<IPlayer>("Name"), Old("name"));
apply(destination.member<IPlayer>("Find"), Old("lookup"));
apply(destination.parameter(destination.member<IPlayer>("Find"), "id"), ArgumentAttribute("key"));
apply(destination.returnValue(destination.member<IPlayer>("Find")), MaybeNullAttribute());

export class Player {
    constructor() {}

    @DetailsAttribute(0.25, [1, 2], {
        Category: "inherited", Level: Level.High, Levels: [Level.Low, Level.High],
        Owner: typeOf<Player>(), Mask: 18446744073709551615n, Labels: ["a", null]
    })
    @RelatedAttribute(typeOf<string>(), typeOf<Player>(), typeOf<int>(),
        typeOf<Vector<string>>(), typeOf<Pair<int, string>>(), { Category: "related" })
    @LabelAttribute("decorated", -1, true)
    Find(id: string): string { return id; }
    static Read(): string { return "static"; }
    private text: string = "value";
    set Name(value: string) { this.text = value; }
    @LabelAttribute("getter", 3, true)
    get Name(): string { return this.text; }
    @Old("write only")
    set Other(value: string) { this.text = value; }
    static get Title(): string { return "player"; }
}

export function main(): string { return new Player().Find(new Label().Render<string>("separate class")); }

apply(main, Old("main", { DiagnosticId: "EX001" }));
apply(typeOf<IPlayer>(), Old("interface"));
apply(Player, DeferredAttribute());
apply(destination.constructor(Player), LabelAttribute("new", 0, true));
apply(Player.prototype.Find, LabelAttribute("direct", 1, false));
apply(Player.Read, Old("static"));
apply(Player.prototype.Name, Old("property"));
apply(Player.Title, Old("title"));
apply(destination.parameter(Player.prototype.Find, "id"), ArgumentAttribute("identifier"));
apply(destination.returnValue(Player.prototype.Find), MaybeNullAttribute());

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
