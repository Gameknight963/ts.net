export function heading(tag: string, props: { title: string }, text: string): string {
    return tag + ": " + props.title + " " + text;
}

export const group: string = "group";

export function render(tag: string, props: unknown, ...children: string[]): string {
    return tag + " " + JSON.stringify(props) + " [" + children.join(",") + "]";
}
