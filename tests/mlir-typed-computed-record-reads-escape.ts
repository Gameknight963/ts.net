export {};

function read(key: "left" | "right"): number {
    const row = { left: 1, right: 2 };
    return row[key];
}

console.log(read("left"), read("right"), read("outside" as "left"));
