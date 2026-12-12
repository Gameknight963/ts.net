export {};

type Comment = Uint8Array | "" | undefined | number;

function encode(text: string): Uint8Array {
    return new Uint8Array(text.length);
}

function inspect(value?: Comment): void {
    console.log(typeof value, value === undefined, value === "", value === 7);
}

function send(text?: "" | "abc"): void {
    const value = text && encode(text);
    const header: { comment: Comment } = { comment: value };
    inspect(header.comment);
    inspect(7);
}

send();
send("");
send("abc");
