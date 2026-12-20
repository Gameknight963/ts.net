export {};

function visit(text: string): void {
    const parts: string[] = text.match(/\w+/g) || [];
    let previous: string | null = null;
    parts.forEach((part: string): void => {
        if (previous != null && (/^a/).test(previous)) {
            console.log(previous, part);
        }
        previous = part;
    });
}

visit("alpha beta apple pear");
visit("no match");
visit("!!!");
