export {};

function visit(): void {
    const values: string[] = ["a", "b"];
    values.forEach((): void => console.log("zero"));
    values.forEach((value: string): void => console.log("one", value));
    values.forEach((value: string, index: number): void => console.log("two", index, value));
    values.push("c");
    values.forEach((value: string): void => console.log("grown", value));
    try {
        values.forEach((value: string): void => {
            if (value === "b") throw new Error("stop");
            console.log("before throw", value);
        });
    } catch {
        console.log("caught");
    }
}

visit();
