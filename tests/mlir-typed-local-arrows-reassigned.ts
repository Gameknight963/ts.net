export {};

function run(data: Uint8Array): number {
    const read = (index: number): number => data[index] | 0;
    let result = read(0);
    data = new Uint8Array([29]);
    result += read(0);
    return result;
}

console.log(run(new Uint8Array([11])));
