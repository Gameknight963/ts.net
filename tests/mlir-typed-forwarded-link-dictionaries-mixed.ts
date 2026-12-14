export {};

type Links = Record<string, { href: string }>;

function href(links: Links, label: string): string {
    return links[label].href;
}

function run(label: string, firstPath: string, secondPath: string): void {
    const first: Links = Object.create(null);
    const second: Links = Object.create(null);
    first[label] = { href: firstPath };
    second[label] = { href: secondPath };
    console.log(href(first, label), href(second, label));
}

run("reference", "/one", "/two");
