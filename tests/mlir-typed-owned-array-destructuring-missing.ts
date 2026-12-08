export {};

function make(present: boolean) {
    const values = new Uint16Array(1);
    return present ? { values } : undefined;
}

try {
    const { values } = make(false)!;
    console.log(values.length);
} catch {
    console.log("missing record");
}
