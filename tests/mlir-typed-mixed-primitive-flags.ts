export {};

type Flag = boolean | "" | undefined;

function writeFlag(target: Uint8Array, flag: Flag): void {
    console.log(typeof flag, flag === false, flag === "", flag === undefined);
    console.log(typeof flag === "boolean", typeof flag !== "string",
        "undefined" === typeof flag);
    // @ts-expect-error Typed array writes coerce the empty string and undefined.
    target[0] = flag && 8;
}

function inspect(wide: boolean, text?: "" | "-" | "abc"): void {
    const comment = text && new Uint8Array(text === "-" ? 0 : text.length);
    const flag = wide || (comment && (comment.length !== 3));
    const headers: { flag: Flag }[] = [];
    headers.push({ flag });
    const target = new Uint8Array(1);
    writeFlag(target, headers[0].flag);
    console.log(target[0]);
}

inspect(false);
inspect(false, "");
inspect(false, "-");
inspect(false, "abc");
inspect(true);
