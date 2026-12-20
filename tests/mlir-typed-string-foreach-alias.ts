export {};
function visit(): void {
    const values: string[] = ["a", "b"];
    const alias: string[] = values;
    alias[0] = "changed";
    values.forEach((value: string): void => console.log(value));
}
visit();
