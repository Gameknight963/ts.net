export {};

class Reader {
    static get rules(): { prefix: RegExp } {
        console.log("rules getter ran");
        return { prefix: /#/ };
    }
}

console.log(Reader.rules.prefix.test("#"));
