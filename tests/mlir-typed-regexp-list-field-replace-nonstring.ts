export {};

function run(enable: boolean): void {
    const holder: { text: any } = {
        text: {
            replace(pattern: RegExp, replacement: string): string {
                return (pattern.test("a") && enable) ? "custom:" + replacement : "unmatched";
            },
        },
    };
    console.log(holder.text.replace(/a/, "fallback"));
}
run(true);
