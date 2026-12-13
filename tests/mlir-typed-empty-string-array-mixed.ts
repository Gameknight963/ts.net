export {};

function collect() {
    const result = [];
    result.push("one");
    result.push(2);
    return result;
}

const fields = collect();
console.log(fields.length, fields[0], fields[1], typeof fields[1]);
