export {};

function select(flag: boolean): Uint16Array | undefined {
    let output: Uint16Array | undefined;
    if (flag) output = new Uint16Array(2);
    return output;
}

const selected = select(false);
console.log(selected === undefined);

function interrupted(): Uint16Array | undefined {
    let output: Uint16Array | undefined;
    function fail(): number { throw new Error("allocation interrupted"); }
    try { output = new Uint16Array(fail()), console.log("assigned"); } catch {}
    return output;
}
console.log(interrupted() === undefined);
