export {};

type Link = { href: string; title: string };

function removeLink(key: string, href: string): void {
    const links: Record<string, Link> = Object.create(null);
    if (!links[key]) links[key] = { href, title: "removed" };
    const link = links[key];
    if (link) console.log(link.href);
    console.log(Object.hasOwn(links, key));
    Reflect.deleteProperty(links, key);
    console.log(Object.hasOwn(links, key));
}

removeLink("__proto__", "/removed");
