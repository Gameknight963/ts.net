export {};

type Header = { comment: "" | undefined | Uint8Array | number };

function encode(text: string): Uint8Array {
    const bytes = new Uint8Array(text.length);
    return bytes;
}

function writeHeader(text?: "" | "a"): void {
    const comment = text && encode(text);
    const headers: Header[] = [];
    headers.push({ comment });
    const row = headers[0];
    const alias = row;
    alias.comment = 17;
    console.log(row.comment);
}

writeHeader();
writeHeader("");
writeHeader("a");
