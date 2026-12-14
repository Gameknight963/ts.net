export {};

type Row = { kind: "empty" } | { kind: "full"; text: string };
const rows: Row[] = [{ kind: "empty" }, { kind: "full", text: "" }];
for (const row of rows) {
    console.log(row.kind, "text" in row, Object.keys({ ...row }).join(","));
}
