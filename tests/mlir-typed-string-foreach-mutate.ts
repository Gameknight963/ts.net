export {};
function visit(): void {
    const values: string[] = ["a", "b"];
    values.forEach((value: string, index: number): void => {
        console.log(index, value);
        if (index === 0) values.push("c");
    });
}
visit();
