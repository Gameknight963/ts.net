export {};

function collect(source: string) {
    const result = [];
    const fields = source.split(",");
    for (let index = 0; index < fields.length; index++) result.push(fields[index]);
    result[0] += "!";
    result[3] += "?";
    return result;
}

const fields = collect("one,two");
console.log(fields.length, fields[0], fields[1], fields[2], fields[3]);
