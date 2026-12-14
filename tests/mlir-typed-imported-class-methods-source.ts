function unusedDependency(): string {
    return Object.keys({ hidden: true }).join(",");
}

export class Renderer {
    private offset: number;

    constructor(offset: number) {
        console.log("constructor", offset);
        this.offset = offset;
    }

    render(value: number): number { return this.addOffset(value); }
    private addOffset(value: number): number { return this.offset + value; }
    hidden(): string { return unusedDependency(); }
}
