export {};

type Comment = "" | undefined | Uint8Array;
type Header = { comment: Comment };

function encode(text: string): Uint8Array {
    const bytes = new Uint8Array(text === "-" ? 0 : 1);
    if (bytes.length) bytes[0] = 65;
    return bytes;
}

function writeHeader(text?: "" | "-" | "a"): void {
    const comment = text && encode(text);
    const before = comment;
    const header: Header = { comment: before };
    const headers: Header[] = [];
    headers.push({ comment: before });
    const row = headers[0];
    const value = row.comment;
    const after = value;
    console.log(header.comment === "", after === undefined, after === "", after ? after.length : -1);
}

writeHeader();
writeHeader("");
writeHeader("-");
writeHeader("a");
