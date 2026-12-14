export {};

type Row = { kind: "full"; text: string; enabled: boolean; count: number; order: number }
         | { kind: "empty"; text?: undefined; enabled?: undefined; count?: undefined; order: number };

function stamp(label: string, value: number): number {
    console.log(label);
    return value;
}

function readText({ text }: { text?: string }): string {
    return text ?? "missing";
}

const rows: Row[] = [
    { order: stamp("empty order", 1), kind: "empty" },
    { count: stamp("zero count", 0), enabled: false, kind: "full", text: "", order: stamp("zero order", 2) },
    { order: stamp("last order", 3), kind: "full", text: "abc", enabled: true, count: stamp("last count", 7) },
];
for (const row of rows) {
    console.log(row.kind, readText(row), row.enabled ?? true, row.count ?? -1, row.order);
}
