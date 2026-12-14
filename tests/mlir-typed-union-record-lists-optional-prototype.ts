export {};

type Row = { kind: "empty"; text?: undefined } | { kind: "full"; text: string };
Object.defineProperty(Object.prototype, "text", { configurable: true, writable: true, value: "inherited" });
try {
    const rows: Row[] = [{ kind: "empty" }, { kind: "full", text: "own" }];
    for (const row of rows) console.log(row.kind, row.text ?? "missing");
} finally {
    Reflect.deleteProperty(Object.prototype, "text");
}
