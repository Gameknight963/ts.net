export {};

type Comment = Uint8Array | "" | undefined;

function encode(text: string): Uint8Array {
    return new Uint8Array(text === "-" ? 0 : text.length);
}

function inspect(value?: Comment): void {
    const length = value && value.length;
    console.log(typeof value, value === undefined, value === "", typeof length, length || 0);
}

const inspectArrow = (value?: Comment): void => {
    console.log(typeof value, value === undefined, value === "", value ? value.length : -1);
};

function send(text?: "" | "-" | "abc"): void {
    const value = text && encode(text);
    const headers: { comment: Comment }[] = [];
    headers.push({ comment: value });
    const header = headers[0];
    inspect(header.comment);
    inspect();
    inspect(undefined);
    inspectArrow(header.comment);
    inspectArrow();
}

send();
send("");
send("-");
send("abc");
