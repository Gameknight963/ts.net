interface LabelProps {
    value: string;
    format?: (value: string) => string;
}

type Component = (props: LabelProps) => string;
function Label(props: LabelProps): string {
    if (props.format === undefined) return props.value;
    return props.format.name + ":" + props.format(props.value);
}

const UI: { Label: Component } = { Label };
interface Factory {
    prefix: string;
    Fragment: string;
    createElement(tag: string | Component, props: LabelProps | null, ...children: string[]): string;
}

const React: Factory = {
    prefix: "tag:",
    Fragment: "group",
    createElement(tag: string | Component, props: LabelProps | null, ...children: string[]): string {
        if (typeof tag === "function" && props !== null) return tag(props);
        return this.prefix + tag + "(" + children.join(",") + ")";
    }
};

console.log(<><Label value="A" /><p>Hi</p><UI.Label value="B" format={(s: string): string => s + "!"} /></>);
