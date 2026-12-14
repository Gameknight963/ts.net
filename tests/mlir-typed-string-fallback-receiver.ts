export {};

type Options = { first?: string; second?: string };

function fallback(): string {
    console.log("fallback");
    return "  last choice  ";
}

class Renderer {
    trim({ first, second }: Options): string {
        return (first || second || fallback()).trim().match(/^[a-z]+/)?.[0] || "";
    }

    head({ first, second }: Options): string {
        return (first || second || "other")[0];
    }

    require({ first, second }: Options): string {
        return (first || second)!.trim();
    }
}

const renderer = new Renderer();
console.log(renderer.trim({ first: "  first  ", second: "unused" }));
console.log(renderer.trim({ first: "", second: "  second  " }));
console.log(renderer.trim({}));
console.log(renderer.head({ first: "x" }), renderer.head({ first: "", second: "y" }), renderer.head({}));
console.log(renderer.require({ first: "  present  " }), renderer.require({ second: "  backup  " }));
try {
    renderer.require({});
} catch {
    console.log("missing receiver");
}
