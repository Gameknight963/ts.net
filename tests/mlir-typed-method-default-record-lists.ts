export {};

type Entry = { text: string };

class Builder {
    add(items: Entry[] = []): number {
        items.push({ text: "instance" });
        return items.length;
    }

    static add(items: Entry[] = []): number {
        items.push({ text: "static" });
        return items.length;
    }
}

function logArgument(): void {
    console.log("undefined evaluated");
}

const builder = new Builder();
const instanceItems: Entry[] = [{ text: "one" }];
const staticItems: Entry[] = [{ text: "one" }];
console.log(builder.add(), builder.add(), builder.add(void logArgument()));
console.log(builder.add(instanceItems), instanceItems.length);
console.log(Builder.add(), Builder.add(undefined), Builder.add(void logArgument()));
console.log(Builder.add(staticItems), staticItems.length);
