export {};

function combine(left: string, right: string): string {
    let result = left;
    result += right;
    return result;
}

const values = new Array<string>(2);
console.log(combine(values[0], values[1]));
