declare namespace JSX {
    type Element = string;
    interface IntrinsicElements {
        heading: { title: string };
        row: { id?: number; hidden?: boolean; title?: string; "aria-label"?: string };
        p: {};
    }
}
