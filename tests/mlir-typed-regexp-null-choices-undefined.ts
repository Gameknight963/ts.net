export {};

function check(text: string, enabled: boolean): void {
    const match = enabled ? /a/.exec(text) : undefined;
    console.log(match === null, match === undefined, match?.[0] ?? "none");
}

check("ba", true);
check("bb", true);
check("ba", false);
