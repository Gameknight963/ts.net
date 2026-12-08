export {};

type Create = (index: number) => RegExp;

function cache(create: Create): Create {
    const initialized = initialize(0);
    const entries: RegExp[] = [];
    return (index: number): RegExp => {
        let entry = entries[index];
        if (!entry) {
            entry = create(index);
            entries[index] = entry;
        }
        return entry;
    };
}

function initialize(label: number): number {
    console.log(label);
    return label;
}

function beforeInitialization(): number {
    console.log("argument");
    return 1;
}

function read(rules: { heading: Create; bullet: Create }, text: string): boolean {
    console.log(rules.heading(1).test(text));
    return rules.bullet(1).test(text);
}

try {
    readBeforeInitialization();
} catch {
    console.log("uninitialized");
}

function readBeforeInitialization(): RegExp {
    return table.rules.heading(beforeInitialization());
}

function firstOnly(prefix: string): Create {
    const entries: RegExp[] = [new RegExp(prefix)];
    return (index: number): RegExp => entries[index];
}

const heading = cache((index: number): RegExp => new RegExp(`^h${index}`, "g"));
const table = {
    prefix: initialize(1),
    rules: {
        heading,
        bullet: cache((index: number): RegExp => new RegExp(`^b${index}`, "y")),
    },
    unused: cache((index: number): RegExp => new RegExp(`^u${index}`)),
    suffix: initialize(2),
};
const alias = table.rules;
console.log(read(alias, "h1"));
console.log(table.rules.heading(1).lastIndex, alias.bullet(1).test("b1"));
const sparse = { heading: firstOnly("^h") };
console.log(sparse.heading(1) === undefined, sparse.heading(0) === undefined);
