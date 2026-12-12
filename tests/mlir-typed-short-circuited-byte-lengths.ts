export {};

function fallback(): number {
    console.log("fallback");
    return -7;
}

function encode(text: string): Uint8Array {
    const length = text === "-" ? 0 : text.length;
    const bytes = new Uint8Array(length);
    return bytes;
}

function inspect(text?: "" | "-" | "abc"): void {
    const comment = text && encode(text);
    const length = comment && comment.length;
    const normalized = length || fallback();
    console.log(comment === "", typeof length, length === undefined, length === "",
        length == 0, 0 != length, normalized + 10);
}

inspect();
inspect("");
inspect("-");
inspect("abc");
