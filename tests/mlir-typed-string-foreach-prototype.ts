export {};
Object.defineProperty(Array.prototype, "forEach", {
    value: (): void => { console.log("override"); }
});
function visit(): void {
    const values: string[] = ["a", "b"];
    values.forEach((value: string): void => console.log(value));
}
visit();
