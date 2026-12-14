export {};

function inspect(text: string): string {
    const points = [...text];
    const length = points.length;
    const last = points.at(-1) ?? "";
    const separate = [...text];
    points.push("new");
    console.log(length, last.length, last.charCodeAt(0), points.length, separate.length);
    return last;
}

inspect("a🙂");
inspect("a\ud800");
inspect("\udc00");
inspect("");
try {
    inspect(undefined!);
} catch {
    console.log("not iterable");
}
