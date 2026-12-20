export {};

function visit(values: string[]): void {
    let previous: string | null = null;
    values.forEach((value: string): void => {
        previous = value;
    });
    console.log(previous);
}

visit(["a", "b"]);
visit([]);
