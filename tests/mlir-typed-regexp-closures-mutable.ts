export {};

function changing(count: number): (indent: number) => RegExp {
    return (indent: number): RegExp => new RegExp(`^ {${count++ + indent}}#`);
}

const callback = changing(1);
console.log(callback(0).test(" #"), callback(0).test("  #"));
