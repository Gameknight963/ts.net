const input: string = "a";
const output = input.replace(/(a)/g, (match, capture, offset, source) => {
    return source[offset] === capture ? match : "";
});
console.log(output);
