export {};

function inspect(wide: boolean, text?: "" | "-" | "abc"): void {
    const comment = text && new Uint8Array(text === "-" ? 0 : text.length);
    const flag = wide || (comment && (comment.length !== 3));
    // @ts-expect-error Addition observes the original primitive type.
    console.log(flag + 1);
}

inspect(false);
inspect(false, "");
inspect(false, "-");
inspect(false, "abc");
inspect(true);
