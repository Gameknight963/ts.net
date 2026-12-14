export {};

type Link = { href: string; title: string };

function findLink(key: string, label: string, href: string): void {
    const links: Record<string, Link> = Object.create(null);
    links["__proto__"] = { href: "/literal-key", title: "prototype" };
    links["constructor"] = { title: "constructor", href: "" };
    if (!links[label]) links[label] = { href, title: "label" };
    const found = links[key];
    if (found) {
        console.log(found.href, found.title);
    } else {
        console.log("missing");
    }
    console.log(Object.hasOwn(links, key), Object.hasOwn(links, "toString"));
    console.log(links[label].title);
}

findLink("reference", "reference", "/path");
findLink("__proto__", "reference", "/path");
findLink("constructor", "reference", "/path");
findLink("Reference", "reference", "/path");
findLink("__proto__", "__proto__", "/ignored");
