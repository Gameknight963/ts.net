export {};

const rows = [{ raw: "b" }, { raw: "a" }];
const rules = {
    get pattern(): RegExp {
        console.log("getter");
        rows.pop();
        return /a/;
    }
};

console.log(rows.some(row => rules.pattern.test(row.raw)), rows.length);
