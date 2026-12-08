export {};

const result = /(?<word>a)/.exec("ba");
if (result) {
    result[0] = "changed";
    console.log(JSON.stringify(result));
    console.log(result.groups?.word);
}
