export {};

function choose(input: string): void {
    const record: Record<string, number> = { left: 1, right: 2 };
    const key = input === "left" ? "left" : "other";
    record[key] = 3;
    console.log(record.left, record.right, record.other);
}
choose("left");
choose("outside");
