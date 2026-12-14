export {};

class Reader {
    static get rules(): { prefix: string } {
        console.log("rules getter ran");
        return { prefix: "#" };
    }
}

console.log(Reflect.get(Reader, "rules").prefix);
