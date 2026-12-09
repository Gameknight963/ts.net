function transition(key: string): string {
    switch(key) {
        case "one": return "two";
        case "two": return "three";
        default: return "one";
    }
}
console.log(transition("one")); console.log(transition("two")); console.log(transition("other"));
function select(value: any): string {
    switch(value) {
        case NaN: return "nan";
        case 0: return "zero";
        case undefined: return "undefined";
        case null: return "null";
        case true: return "true";
        case "0": return "string zero";
        default: return "other";
    }
}
console.log(select(NaN)); console.log(select(-0)); console.log(select(undefined));
console.log(select(null)); console.log(select(true)); console.log(select("0"));
function probe(label: string, value: number): number { console.log(label); return value; }
function effects(value: number): void {
    switch(probe("discriminant", value)) {
        case probe("case one", 1): console.log("one"); break;
        default: console.log("default");
        case probe("case two", 2): console.log("two");
        case probe("case three", 3): console.log("three"); break;
    }
    console.log("done");
}
effects(1); effects(2); effects(3); effects(4);
function mutation(): void {
    let value = 1;
    switch(value) {
        case (value = 2): console.log("wrong"); break;
        case 1: console.log(value); break;
    }
}
mutation();
function grouped(value: number): number {
    let result = 0;
    switch(value) {
        case 1:
        case 2: result += 3;
        case 3: result += 4; break;
    }
    return result;
}
console.log(grouped(1)); console.log(grouped(3)); console.log(grouped(4));
switch(probe("empty", 7)) {}
function nesting(): number {
    let total = 0;
    for(let i=0;i<4;i++) {
        switch(i) {
            case 0: total += 1; continue;
            case 1:
                for(let j=0;j<3;j++) { if(j===1) break; total += 10; }
                break;
            case 2:
                switch(i+1) { case 3: total += 100; break; default: total += 1000; }
                break;
            default: total += 1000;
        }
        total += 2;
    }
    return total;
}
console.log(nesting());
function local(value: number): number {
    switch(value) {
        case 0: { const result = 3; return result; }
        default: { let result = 4; result++; return result; }
    }
}
console.log(local(0)); console.log(local(1));
function nullable(value: number | undefined): string {
    switch(value) { case undefined: return "missing"; case 0: return "zero"; default: return "number"; }
}
console.log(nullable(undefined)); console.log(nullable(-0)); console.log(nullable(NaN));
function bool(value: boolean): boolean {
    switch(value) { case true: return false; default: return true; }
}
console.log(bool(true)); console.log(bool(false));
function shadow(): void {
    let value = 7;
    switch(value) { case 7: let value = 9; console.log(value); break; }
    console.log(value);
}
shadow();

function token(word: string): number {
    let score = 10;
    switch (word) {
        case "sun": score = 1;
        case "sun": score += 2; break;
        default: score = 9; break;
        case "sin": return 4;
        case "son": return 5;
        case "": return 6;
        case "\uD800x": return 7;
        case "\uD801x": return 8;
        case "\u{1F600}": return 10;
        case "long": return 11;
    }
    return score;
}

console.log(token("sun"), token("sin"), token("son"), token("sut"), token("foo"), token(""));
console.log(token("\uD800x"), token("\uD800z"), token("\uD801x"), token("\u{1F600}"), token("\u{1F601}"), token("long"));

function effectfulStringCase(): string {
    console.log("checked string case");
    return "sun";
}

function mixedStringCases(word: string): number {
    switch (word) {
        case "east": return 1;
        case effectfulStringCase(): return 2;
        case "sun": return 3;
        case "sin": return 4;
        case "son": return 5;
        case "west": return 6;
        default: return 7;
    }
}
console.log(mixedStringCases("sun"), mixedStringCases("west"), mixedStringCases("east"));
