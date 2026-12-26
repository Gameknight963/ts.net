interface Html {
    readonly text: string;
}

interface Attributes {
    id?: string;
}

declare namespace JSX {
    type Element = Html;
    interface IntrinsicElements {
        article: Attributes;
        h1: Attributes;
        p: Attributes;
    }
}

function escapeText(text: string): string {
    return text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
}

function h(tag: keyof JSX.IntrinsicElements, props: Attributes | null, ...children: (string | Html)[]): Html {
    const id: string = props?.id === undefined ? "" : ' id="' + escapeText(props.id).replaceAll('"', "&quot;") + '"';
    let body: string = "";
    for (const child of children) {
        body += typeof child === "string" ? escapeText(child) : child.text;
    }
    return { text: "<" + tag + id + ">" + body + "</" + tag + ">" };
}

const title: string = "Fish & Chips";
const page: Html = (
    <article>
        <h1>{title}</h1>
        <p>Ready in 10 minutes</p>
    </article>
);
console.log(page.text);
