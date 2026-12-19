function repeat(s: string, count: number): string {
    let result = '';
    for (let i = 0; i < count; i++) result += s;
    return result;
}

const values: string[] = ['x'];
console.log(repeat(values[0], 3), repeat(values[9], 2));
