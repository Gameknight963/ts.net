export {};

type Link = { href: string };

function href(link: Link): string {
    console.log("reading href");
    return link.href;
}

function run(): void {
    const links: Record<string, Link> = Object.create(null);
    links["known"] = { href: "/known" };
    console.log(href(links["known"]));
    console.log(href(links["absent"]));
}

run();
