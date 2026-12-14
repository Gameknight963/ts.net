export {};

type Entry = { text: string };

class Builder {
    add(items: Entry[] = [], count: number = 2, clipped: boolean = false): number {
        items.push({ text: "instance" });
        return items.length + count + (clipped ? 10 : 0);
    }

    static add(items: Entry[] = [], count: number = 3, clipped: boolean = true): number {
        items.push({ text: "static" });
        return items.length + count + (clipped ? 20 : 0);
    }
}

function logArgument(): void {
    console.log("undefined evaluated");
}

const builder = new Builder();
const instanceItems: Entry[] = [{ text: "one" }];
const staticItems: Entry[] = [{ text: "one" }];
console.log(builder.add(), builder.add(), builder.add(void logArgument(), undefined, true));
console.log(builder.add(instanceItems, 0, false), instanceItems.length);
console.log(Builder.add(), Builder.add(undefined), Builder.add(void logArgument(), 0, void logArgument()));
console.log(Builder.add(staticItems, 0, false), staticItems.length);
